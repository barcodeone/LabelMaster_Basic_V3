using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BarcodePrint.Model;
using BarcodePrint.Model.Addons.TouchPad;
using BarcodePrint.Services;
using Microsoft.Win32;

namespace BarcodePrint.WpfView.Addons
{
    public partial class TouchCardEditDialog : Window
    {
        private sealed class SavedTemplateOption
        {
            public string DisplayName { get; set; }
            public string FilePath { get; set; }
            public override string ToString() => DisplayName ?? "";
        }

        private const string DefaultPrinterOptionLabel = "(상단 기본 프린터 사용)";

        public TouchCardItem Card { get; private set; }
        public bool IsDeleteRequested { get; private set; }
        private readonly Dictionary<string, TouchPrinterProfile> _printerProfiles;
        private readonly string _fallbackPrinterName;
        private readonly TouchPadData _boardOptions;
        private string _selectedColorHex;
        private string _linkedLbmPath = "";
        private readonly DispatcherTimer _previewDebounceTimer;
        private TextBox _lastFocusedTextBox;
        private bool _isReady = false;
        private bool _isSyncingCombo = false;

        private static readonly string[] Palette =
        {
            "#2563EB", "#059669", "#DC2626", "#D97706", "#7C3AED",
            "#DB2777", "#0284C7", "#0D9488", "#4F46E5", "#334155"
        };

        public static string TouchPadTemplatesDirectory
        {
            get
            {
                string dir = Path.Combine(AppDataPathHelper.WritableInfoDirectory, "TouchPadTemplates");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public TouchCardEditDialog(
            TouchCardItem existing = null,
            IEnumerable<string> categories = null,
            string defaultCategory = null,
            Dictionary<string, TouchPrinterProfile> printerProfiles = null,
            string fallbackPrinterName = null,
            TouchPadData boardOptions = null)
        {
            InitializeComponent();
            _printerProfiles = printerProfiles ?? new Dictionary<string, TouchPrinterProfile>(StringComparer.OrdinalIgnoreCase);
            _fallbackPrinterName = fallbackPrinterName ?? "";
            _boardOptions = boardOptions;

            _previewDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _previewDebounceTimer.Tick += (s, e) =>
            {
                _previewDebounceTimer.Stop();
                UpdateLivePreview();
            };

            string initialCat = !string.IsNullOrWhiteSpace(defaultCategory) && defaultCategory != "전체"
                ? defaultCategory.Trim()
                : "일반";

            Card = existing != null
                ? new TouchCardItem
                {
                    Id = existing.Id,
                    Category = existing.Category,
                    CardTitle = existing.CardTitle,
                    CardColorHex = existing.CardColorHex,
                    PaperWidthMm = existing.PaperWidthMm,
                    PaperHeightMm = existing.PaperHeightMm,
                    DefaultCopies = existing.DefaultCopies,
                    PrintHeader = existing.PrintHeader,
                    PrintBody = existing.PrintBody,
                    PrintFooter = existing.PrintFooter,
                    BarcodeValue = existing.BarcodeValue,
                    BarcodeFormatType = existing.BarcodeFormatType,
                    LinkedLbmPath = existing.LinkedLbmPath,
                    TargetPrinterName = existing.TargetPrinterName
                }
                : new TouchCardItem
                {
                    Category = initialCat
                };

            var catList = new List<string>();
            if (categories != null)
            {
                foreach (var c in categories)
                {
                    if (!string.IsNullOrWhiteSpace(c) && c != "전체" && !catList.Contains(c.Trim()))
                    {
                        string dispCat = TouchPadBoardStore.TranslateDefaultText(c.Trim());
                        if (!catList.Contains(dispCat))
                        {
                            catList.Add(dispCat);
                        }
                    }
                }
            }
            string currentCat = TouchPadBoardStore.TranslateDefaultText(Card.Category);
            if (!string.IsNullOrWhiteSpace(currentCat) && !catList.Contains(currentCat))
            {
                catList.Add(currentCat);
            }
            if (catList.Count == 0)
            {
                var locCat = BarcodePrint.Services.LocalizationService.Instance;
                catList.AddRange(new[] { locCat["TouchCatCafe"], locCat["TouchCatLogistics"], locCat["TouchCatStore"], locCat["TouchCatGeneral"] });
            }

            CboCategory.ItemsSource = catList;
            CboCategory.Text = currentCat;

            if (existing != null)
            {
                BtnDeleteCard.Visibility = Visibility.Visible;
            }

            TxtCardTitle.Text = TouchPadBoardStore.TranslateDefaultText(Card.CardTitle);
            TxtPaperW.Text = Card.PaperWidthMm.ToString("0.#");
            TxtPaperH.Text = Card.PaperHeightMm.ToString("0.#");
            TxtCopies.Text = Card.DefaultCopies.ToString();
            TxtPrintHeader.Text = TouchPadBoardStore.TranslateDefaultText(Card.PrintHeader);
            TxtPrintBody.Text = TouchPadBoardStore.TranslateDefaultText(Card.PrintBody);
            TxtPrintFooter.Text = TouchPadBoardStore.TranslateDefaultText(Card.PrintFooter);
            TxtBarcodeValue.Text = Card.BarcodeValue;
            InitCodeTypeUi();
            if (ExpBarcodeSection != null)
            {
                ExpBarcodeSection.IsExpanded = !string.IsNullOrWhiteSpace(Card.BarcodeValue);
            }
            _linkedLbmPath = Card.LinkedLbmPath ?? "";
            _selectedColorHex = string.IsNullOrWhiteSpace(Card.CardColorHex) ? Palette[0] : Card.CardColorHex;

            BuildColorSwatches();
            RefreshSavedTemplatesCombo();
            UpdateLinkedLbmUi();

            bool hasLinked = !string.IsNullOrWhiteSpace(_linkedLbmPath) && File.Exists(_linkedLbmPath);
            bool hasQuickText = !string.IsNullOrWhiteSpace(Card.PrintHeader) || !string.IsNullOrWhiteSpace(Card.PrintBody) || !string.IsNullOrWhiteSpace(Card.BarcodeValue);

            // 새 카드이거나 .lbm이 연결된 카드는 '라벨 서식 연결(권장)' 탭 기본 선택, 기존 텍스트 전용 카드는 '간편 텍스트' 탭 선택
            if (hasLinked || (existing == null && !hasQuickText))
            {
                RbModeTemplate.IsChecked = true;
            }
            else
            {
                RbModeQuickText.IsChecked = true;
            }
            ApplyModeVisibility();

            _lastFocusedTextBox = TxtPrintBody;
            TxtPrintHeader.GotFocus += (s, e) => _lastFocusedTextBox = TxtPrintHeader;
            TxtPrintBody.GotFocus += (s, e) => _lastFocusedTextBox = TxtPrintBody;
            TxtPrintFooter.GotFocus += (s, e) => _lastFocusedTextBox = TxtPrintFooter;
            TxtBarcodeValue.GotFocus += (s, e) => _lastFocusedTextBox = TxtBarcodeValue;
            _isReady = true;
            UpdateLivePreview();
        }

        private void OnEditCardPrinterProfileClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_fallbackPrinterName))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_81cc3343"], BarcodePrint.Services.LocalizationService.Instance["TouchMsgSelectPrinterTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            ShowPrinterProfileDialog(_fallbackPrinterName, _printerProfiles, this);
        }

        public static bool ShowPrinterProfileDialog(string printerName, Dictionary<string, TouchPrinterProfile> profiles, Window owner)
        {
            if (string.IsNullOrWhiteSpace(printerName) || profiles == null) return false;
            if (!profiles.TryGetValue(printerName, out var profile) || profile == null)
            {
                profile = new TouchPrinterProfile { PrinterName = printerName };
            }

            var loc = BarcodePrint.Services.LocalizationService.Instance;
            var dlg = new Window
            {
                Title = string.Format(loc["TouchPrinterProfileTitleFmt"], printerName),
                Width = 460,
                Height = 375,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                FontFamily = owner?.FontFamily ?? BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontFamily
            };

            var root = new Grid { Margin = new Thickness(18, 16, 18, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            root.Children.Add(new TextBlock
            {
                Text = $"🖨️ {printerName}",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                Margin = new Thickness(0, 0, 0, 12),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var form = new StackPanel();
            Grid.SetRow(form, 1);

            ComboBox AddComboRow(string label, string[] items, int selectedIdx)
            {
                var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                dp.Children.Add(new TextBlock { Text = label, Width = 132, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 6, 0) });
                var cb = new ComboBox { Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
                foreach (var it in items) cb.Items.Add(it);
                cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selectedIdx));
                dp.Children.Add(cb);
                form.Children.Add(dp);
                return cb;
            }

            var cbDpi = AddComboRow(loc["TouchPrinterDpiLabel"], new[] { loc["TouchPrinterDpiAuto"], "203 DPI (8 dots/mm)", "300 DPI (12 dots/mm)" },
                profile.Dpi == 203 ? 1 : (profile.Dpi == 300 ? 2 : 0));
            var cbSensor = AddComboRow(loc["TouchPrinterPaperTypeLabel"], new[] { loc["TouchPrinterPaperGap"], loc["TouchPrinterPaperContinuous"] },
                profile.IsContinuous ? 1 : 0);
            var cbMethod = AddComboRow(loc["TouchPrinterMethodLabel"], new[] { loc["TouchPrinterUseDefault"], loc["TouchPrinterMethodDirect"], loc["TouchPrinterMethodTransfer"] },
                profile.UseThermalRibbon == null ? 0 : (profile.UseThermalRibbon == false ? 1 : 2));
            var cbCutter = AddComboRow(loc["TouchPrinterCutterLabel"], new[] { loc["TouchPrinterUseDefault"], loc["TouchPrinterCutterOn"], loc["TouchPrinterCutterOff"] },
                profile.UseCutter == null ? 0 : (profile.UseCutter == true ? 1 : 2));

            var offGrid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            offGrid.Children.Add(new TextBlock { Text = loc["TouchPrinterOffsetLabel"], FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });

            var xPanel = new DockPanel();
            Grid.SetColumn(xPanel, 1);
            xPanel.Children.Add(new TextBlock { Text = "X: ", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), VerticalAlignment = VerticalAlignment.Center });
            var tbOffX = new TextBox { Text = profile.OffsetXMm.ToString("0.#"), Height = 28, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
            xPanel.Children.Add(tbOffX);
            offGrid.Children.Add(xPanel);

            var yPanel = new DockPanel();
            Grid.SetColumn(yPanel, 3);
            yPanel.Children.Add(new TextBlock { Text = "Y: ", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), VerticalAlignment = VerticalAlignment.Center });
            var tbOffY = new TextBox { Text = profile.OffsetYMm.ToString("0.#"), Height = 28, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
            yPanel.Children.Add(tbOffY);
            offGrid.Children.Add(yPanel);

            form.Children.Add(offGrid);
            root.Children.Add(form);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            Grid.SetRow(btnRow, 2);
            var cancelBtn = new Button { Content = loc["BtnCancel"], MinWidth = 84, Padding = new Thickness(12, 0, 12, 0), Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            cancelBtn.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };
            var saveBtn = new Button { Content = loc["TouchPrinterSaveBtn"], MinWidth = 104, Padding = new Thickness(14, 0, 14, 0), Height = 32, IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(5, 150, 105)), Foreground = Brushes.White, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0) };
            saveBtn.Click += (s, e) =>
            {
                profile.PrinterName = printerName;
                profile.Dpi = cbDpi.SelectedIndex == 1 ? 203 : (cbDpi.SelectedIndex == 2 ? 300 : 0);
                profile.IsContinuous = cbSensor.SelectedIndex == 1;
                profile.UseThermalRibbon = cbMethod.SelectedIndex == 0 ? (bool?)null : (cbMethod.SelectedIndex == 2);
                profile.UseCutter = cbCutter.SelectedIndex == 0 ? (bool?)null : (cbCutter.SelectedIndex == 1);
                profile.OffsetXMm = double.TryParse(tbOffX.Text, out double ox) ? Math.Max(-30, Math.Min(30, ox)) : 0;
                profile.OffsetYMm = double.TryParse(tbOffY.Text, out double oy) ? Math.Max(-30, Math.Min(30, oy)) : 0;
                profiles[printerName] = profile;
                dlg.DialogResult = true;
                dlg.Close();
            };
            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(saveBtn);
            root.Children.Add(btnRow);

            dlg.Content = root;
            return dlg.ShowDialog() == true;
        }

        private void ApplyModeVisibility()
        {
            if (PanelTemplateMode == null || PanelQuickTextMode == null) return;
            bool isTemplateMode = RbModeTemplate.IsChecked == true;
            PanelTemplateMode.Visibility = isTemplateMode ? Visibility.Visible : Visibility.Collapsed;
            PanelQuickTextMode.Visibility = isTemplateMode ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OnModeChanged(object sender, RoutedEventArgs e)
        {
            ApplyModeVisibility();
            if (_isReady) UpdateLivePreview();
        }

        private void RefreshSavedTemplatesCombo()
        {
            _isSyncingCombo = true;
            try
            {
                var files = new List<FileInfo>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                void CollectFromDir(string dir)
                {
                    if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
                    try
                    {
                        foreach (var f in new DirectoryInfo(dir).GetFiles("*.lbm"))
                        {
                            if (seen.Add(f.FullName)) files.Add(f);
                        }
                    }
                    catch { }
                }

                CollectFromDir(TouchPadTemplatesDirectory);
                CollectFromDir(AppDataPathHelper.RecentWorksDirectory);
                CollectFromDir(AppDataPathHelper.WritableInfoDirectory);

                var options = new List<SavedTemplateOption>
                {
                    new SavedTemplateOption { DisplayName = BarcodePrint.Services.LocalizationService.Instance["TouchSelectSavedLbm"], FilePath = "" }
                };

                foreach (var fi in files.OrderByDescending(x => x.LastWriteTimeUtc).Take(40))
                {
                    string folderTag = fi.DirectoryName.Equals(TouchPadTemplatesDirectory, StringComparison.OrdinalIgnoreCase)
                        ? "[터치서식] "
                        : "";
                    options.Add(new SavedTemplateOption
                    {
                        DisplayName = $"{folderTag}{Path.GetFileNameWithoutExtension(fi.Name)}",
                        FilePath = fi.FullName
                    });
                }

                if (!string.IsNullOrWhiteSpace(_linkedLbmPath) && File.Exists(_linkedLbmPath) &&
                    !options.Any(o => string.Equals(o.FilePath, _linkedLbmPath, StringComparison.OrdinalIgnoreCase)))
                {
                    options.Insert(1, new SavedTemplateOption
                    {
                        DisplayName = $"[연결됨] {Path.GetFileNameWithoutExtension(_linkedLbmPath)}",
                        FilePath = _linkedLbmPath
                    });
                }

                CboSavedTemplates.ItemsSource = options;
                var match = options.FirstOrDefault(o => string.Equals(o.FilePath, _linkedLbmPath, StringComparison.OrdinalIgnoreCase));
                CboSavedTemplates.SelectedItem = match ?? options[0];
            }
            finally
            {
                _isSyncingCombo = false;
            }
        }

        private void OnSavedTemplateSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingCombo) return;
            if (CboSavedTemplates.SelectedItem is SavedTemplateOption opt)
            {
                ApplyLinkedLbmPath(opt.FilePath);
            }
        }

        private void OnBuildWifiQrClick(object sender, RoutedEventArgs e)
        {
            // 기존 값이 WIFI:T:...;S:...;P:...;; 형식이면 자동 파싱해 초기값으로 표시
            string initSsid = "";
            string initPwd = "";
            string initAuth = "WPA";
            string cur = TxtBarcodeValue?.Text?.Trim() ?? "";
            if (cur.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase))
            {
                var mS = System.Text.RegularExpressions.Regex.Match(cur, @"S:([^;]*)");
                var mP = System.Text.RegularExpressions.Regex.Match(cur, @"P:([^;]*)");
                var mT = System.Text.RegularExpressions.Regex.Match(cur, @"T:([^;]*)");
                if (mS.Success) initSsid = mS.Groups[1].Value;
                if (mP.Success) initPwd = mP.Groups[1].Value;
                if (mT.Success && !string.IsNullOrWhiteSpace(mT.Groups[1].Value)) initAuth = mT.Groups[1].Value;
            }

            var dlg = new Window
            {
                Title = "📶 Wi-Fi 접속용 QR 코드 생성",
                Width = 370,
                Height = 250,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                FontFamily = this.FontFamily
            };

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var p1 = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            p1.Children.Add(new TextBlock { Text = "와이파이 이름 (SSID) *", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)), Margin = new Thickness(0, 0, 0, 3) });
            var tbSsid = new TextBox { Text = initSsid, Height = 29, Padding = new Thickness(6, 2, 6, 2), VerticalContentAlignment = VerticalAlignment.Center };
            p1.Children.Add(tbSsid);
            Grid.SetRow(p1, 0);
            root.Children.Add(p1);

            var p2 = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            p2.Children.Add(new TextBlock { Text = "비밀번호 (공개 와이파이는 비워두세요)", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)), Margin = new Thickness(0, 0, 0, 3) });
            var tbPwd = new TextBox { Text = initPwd, Height = 29, Padding = new Thickness(6, 2, 6, 2), VerticalContentAlignment = VerticalAlignment.Center };
            p2.Children.Add(tbPwd);
            Grid.SetRow(p2, 1);
            root.Children.Add(p2);

            var p3 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            p3.Children.Add(new TextBlock { Text = "보안 방식:", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var cboAuth = new ComboBox { Width = 140, Height = 26, VerticalContentAlignment = VerticalAlignment.Center };
            cboAuth.Items.Add("WPA (일반/WPA2)");
            cboAuth.Items.Add("WEP");
            cboAuth.Items.Add("nopass (비밀번호 없음)");
            cboAuth.SelectedIndex = initAuth.Equals("nopass", StringComparison.OrdinalIgnoreCase) ? 2 : (initAuth.Equals("WEP", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            p3.Children.Add(cboAuth);
            Grid.SetRow(p3, 2);
            root.Children.Add(p3);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            var btnCancel = new Button { Content = "취소", Width = 72, Height = 30, Margin = new Thickness(0, 0, 6, 0) };
            btnCancel.Click += (s2, e2) => { dlg.DialogResult = false; dlg.Close(); };
            var btnOk = new Button { Content = "QR 적용", Width = 86, Height = 30, IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)), Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0) };
            btnOk.Click += (s2, e2) =>
            {
                if (string.IsNullOrWhiteSpace(tbSsid.Text))
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_84aa9624"], BarcodePrint.Services.LocalizationService.Instance["Loc_d6c530f0"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                dlg.DialogResult = true;
                dlg.Close();
            };
            btns.Children.Add(btnCancel);
            btns.Children.Add(btnOk);
            Grid.SetRow(btns, 3);
            root.Children.Add(btns);

            dlg.Content = root;
            dlg.Loaded += (s2, e2) => { tbSsid.Focus(); tbSsid.SelectAll(); };

            if (dlg.ShowDialog() == true)
            {
                string ssid = tbSsid.Text.Trim().Replace(";", "\\;");
                string pwd = (tbPwd.Text ?? "").Replace(";", "\\;");
                string auth = cboAuth.SelectedIndex == 2 || string.IsNullOrEmpty(pwd) ? "nopass" : (cboAuth.SelectedIndex == 1 ? "WEP" : "WPA");
                TxtBarcodeValue.Text = $"WIFI:T:{auth};S:{ssid};P:{pwd};;";
            }
        }

        private void ApplyLinkedLbmPath(string filePath)
        {
            _linkedLbmPath = filePath ?? "";
            if (!string.IsNullOrWhiteSpace(_linkedLbmPath) && File.Exists(_linkedLbmPath))
            {
                try
                {
                    var svc = new TemplateService();
                    var model = svc.ImportTemplateModel(_linkedLbmPath, out _);
                    if (model != null)
                    {
                        if (model.WidthMm > 0) TxtPaperW.Text = model.WidthMm.ToString("0.#");
                        if (model.HeightMm > 0) TxtPaperH.Text = model.HeightMm.ToString("0.#");
                        if (string.IsNullOrWhiteSpace(TxtCardTitle.Text) || TxtCardTitle.Text == "새 터치 카드")
                        {
                            TxtCardTitle.Text = Path.GetFileNameWithoutExtension(_linkedLbmPath);
                        }
                    }
                }
                catch { }
            }

            UpdateLinkedLbmUi();
            if (_isReady) UpdateLivePreview();
        }

        private void UpdateLinkedLbmUi()
        {
            bool hasFile = !string.IsNullOrWhiteSpace(_linkedLbmPath) && File.Exists(_linkedLbmPath);
            BtnEditLinkedInEditor.Visibility = hasFile ? Visibility.Visible : Visibility.Collapsed;
            BtnDesignNewSecondary.Visibility = hasFile ? Visibility.Visible : Visibility.Collapsed;
            BtnDesignNewInEditor.Visibility = hasFile ? Visibility.Collapsed : Visibility.Visible;
            BtnClearLbm.Visibility = hasFile ? Visibility.Visible : Visibility.Collapsed;

            if (hasFile)
            {
                string sizeInfo = "";
                try
                {
                    var svc = new TemplateService();
                    var model = svc.ImportTemplateModel(_linkedLbmPath, out _);
                    if (model != null)
                    {
                        int count = model.Elements?.Count ?? 0;
                        sizeInfo = $" ({model.WidthMm:0.#}×{model.HeightMm:0.#}mm · 요소 {count}개)";
                    }
                }
                catch { }

                TxtLinkedLbmTitle.Text = $"✅ {Path.GetFileNameWithoutExtension(_linkedLbmPath)}{sizeInfo}";
                TxtLinkedLbmPathSummary.Text = _linkedLbmPath;
            }
            else
            {
                TxtLinkedLbmTitle.Text = BarcodePrint.Services.LocalizationService.Instance["TouchNoLinkedLbmTitle"];
                TxtLinkedLbmPathSummary.Text = BarcodePrint.Services.LocalizationService.Instance["TouchNoLinkedLbmDesc"];
            }
        }

        private void OnClearLbmClick(object sender, RoutedEventArgs e)
        {
            _linkedLbmPath = "";
            RefreshSavedTemplatesCombo();
            UpdateLinkedLbmUi();
            UpdateLivePreview();
        }

        private void OnDesignNewInEditorClick(object sender, RoutedEventArgs e)
        {
            string safeName = SanitizeFileName(string.IsNullOrWhiteSpace(TxtCardTitle.Text) ? "터치메뉴" : TxtCardTitle.Text.Trim());
            string targetPath = Path.Combine(TouchPadTemplatesDirectory, $"{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.lbm");
            LaunchEditorForTouchCard(targetPath, isNew: true);
        }

        private void OnEditLinkedInEditorClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_linkedLbmPath) || !File.Exists(_linkedLbmPath)) return;
            LaunchEditorForTouchCard(_linkedLbmPath, isNew: false);
        }

        private void LaunchEditorForTouchCard(string lbmPath, bool isNew)
        {
            try
            {
                double w = double.TryParse(TxtPaperW.Text, out double pw) && pw >= 15 ? pw : 50;
                double h = double.TryParse(TxtPaperH.Text, out double ph) && ph >= 10 ? ph : 30;

                WpfMainWindow editor = isNew
                    ? new WpfMainWindow(w, h, "GAP", 0)
                    : new WpfMainWindow();

                editor.Owner = this;
                editor.TouchPadEditTargetLbmPath = lbmPath;
                editor.Loaded += (s, ev) =>
                {
                    editor.LoadTemplateFileForTouchPad(!isNew && File.Exists(lbmPath) ? lbmPath : null);
                };

                editor.ShowDialog();

                if (File.Exists(lbmPath))
                {
                    RbModeTemplate.IsChecked = true;
                    ApplyModeVisibility();
                    ApplyLinkedLbmPath(lbmPath);
                    RefreshSavedTemplatesCombo();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_e70904e6"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return string.IsNullOrWhiteSpace(name) ? "touch_label" : name;
        }

        private void OnFieldChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;
            _previewDebounceTimer.Stop();
            _previewDebounceTimer.Start();
        }

        private void OnPaperPresetClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tag)
            {
                var parts = tag.Split(',');
                if (parts.Length == 2)
                {
                    TxtPaperW.Text = parts[0];
                    TxtPaperH.Text = parts[1];
                }
            }
        }

        private void InitCodeTypeUi()
        {
            string val = Card.BarcodeValue ?? "";
            if (val.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase))
            {
                ParseWifiQrString(val, out string ssid, out string password, out bool hasPassword);
                if (TxtWifiSsid != null) TxtWifiSsid.Text = ssid;
                if (TxtWifiPassword != null) TxtWifiPassword.Text = password;
                if (ChkWifiHasPassword != null) ChkWifiHasPassword.IsChecked = hasPassword;
                if (RbCodeTypeWifi != null) RbCodeTypeWifi.IsChecked = true;
            }
            else if (string.Equals(Card.BarcodeFormatType, "QR", StringComparison.OrdinalIgnoreCase) ||
                     (string.IsNullOrWhiteSpace(Card.BarcodeFormatType) && (val.Length > 24 || val.Contains(":") || val.Contains("http"))))
            {
                if (RbCodeTypeQr != null) RbCodeTypeQr.IsChecked = true;
            }
            else
            {
                if (RbCodeTypeBarcode != null) RbCodeTypeBarcode.IsChecked = true;
            }
            UpdateCodeTypePanelVisibility();
        }

        private static void ParseWifiQrString(string raw, out string ssid, out string password, out bool hasPassword)
        {
            ssid = "";
            password = "";
            hasPassword = false;
            if (string.IsNullOrWhiteSpace(raw)) return;

            string body = raw.Length >= 5 ? raw.Substring(5) : "";
            var parts = body.Split(';');
            string authType = "";
            foreach (var part in parts)
            {
                if (part.StartsWith("S:", StringComparison.OrdinalIgnoreCase))
                    ssid = part.Substring(2);
                else if (part.StartsWith("P:", StringComparison.OrdinalIgnoreCase))
                    password = part.Substring(2);
                else if (part.StartsWith("T:", StringComparison.OrdinalIgnoreCase))
                    authType = part.Substring(2);
            }
            hasPassword = !string.Equals(authType, "nopass", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(password);
        }

        private void UpdateCodeTypePanelVisibility()
        {
            bool isWifi = RbCodeTypeWifi != null && RbCodeTypeWifi.IsChecked == true;
            bool isQr = RbCodeTypeQr != null && RbCodeTypeQr.IsChecked == true;

            if (PanelStandardCode != null) PanelStandardCode.Visibility = isWifi ? Visibility.Collapsed : Visibility.Visible;
            if (PanelWifiCode != null) PanelWifiCode.Visibility = isWifi ? Visibility.Visible : Visibility.Collapsed;
            if (PanelWifiPassword != null) PanelWifiPassword.Visibility = (ChkWifiHasPassword != null && ChkWifiHasPassword.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
            if (TxtStandardCodeHint != null)
            {
                var locHint = BarcodePrint.Services.LocalizationService.Instance;
                TxtStandardCodeHint.Text = isQr
                    ? locHint["TouchQrHint"]
                    : locHint["TouchBarcodeHint"];
            }
        }

        private void OnCodeTypeChanged(object sender, RoutedEventArgs e)
        {
            UpdateCodeTypePanelVisibility();
            if (_isReady) OnFieldChanged(sender, null);
        }

        private void OnWifiPasswordCheckChanged(object sender, RoutedEventArgs e)
        {
            UpdateCodeTypePanelVisibility();
            if (_isReady) OnFieldChanged(sender, null);
        }

        private string GetEffectiveBarcodeValue()
        {
            if (RbCodeTypeWifi != null && RbCodeTypeWifi.IsChecked == true)
            {
                string ssid = (TxtWifiSsid?.Text ?? "").Trim();
                if (string.IsNullOrEmpty(ssid)) return "";
                bool needPw = ChkWifiHasPassword != null && ChkWifiHasPassword.IsChecked == true;
                string pw = needPw ? (TxtWifiPassword?.Text ?? "") : "";
                return (!needPw || string.IsNullOrEmpty(pw))
                    ? $"WIFI:T:nopass;S:{ssid};;"
                    : $"WIFI:T:WPA;S:{ssid};P:{pw};;";
            }
            return TxtBarcodeValue?.Text ?? "";
        }

        private string GetEffectiveBarcodeFormatType()
        {
            if (RbCodeTypeWifi != null && RbCodeTypeWifi.IsChecked == true) return "QR";
            if (RbCodeTypeQr != null && RbCodeTypeQr.IsChecked == true) return "QR";
            return "BARCODE";
        }

        private void UpdateLivePreview()
        {
            bool isTemplateMode = RbModeTemplate.IsChecked == true;
            var previewItem = new TouchCardItem
            {
                CardTitle = TxtCardTitle.Text,
                PaperWidthMm = double.TryParse(TxtPaperW.Text, out double w) && w >= 15 ? w : 50,
                PaperHeightMm = double.TryParse(TxtPaperH.Text, out double h) && h >= 10 ? h : 30,
                PrintHeader = isTemplateMode ? "" : TxtPrintHeader.Text,
                PrintBody = isTemplateMode ? "" : TxtPrintBody.Text,
                PrintFooter = isTemplateMode ? "" : TxtPrintFooter.Text,
                BarcodeValue = isTemplateMode ? "" : GetEffectiveBarcodeValue(),
                BarcodeFormatType = isTemplateMode ? "" : GetEffectiveBarcodeFormatType(),
                LinkedLbmPath = isTemplateMode ? _linkedLbmPath : ""
            };

            if (TxtPreviewSpec != null)
            {
                TxtPreviewSpec.Text = $"{previewItem.PaperWidthMm:0.#} × {previewItem.PaperHeightMm:0.#} mm";
            }

            try
            {
                using (var bmp = TouchCardRenderEngine.RenderCardToBitmap(previewItem, 1, 203, _boardOptions))
                {
                    if (bmp == null) return;
                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        ms.Position = 0;
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.StreamSource = ms;
                        bi.EndInit();
                        bi.Freeze();
                        ImgCardPreview.Source = bi;
                    }
                }
            }
            catch { }
        }

        private void BuildColorSwatches()
        {
            ColorSwatchPanel.Children.Clear();
            foreach (string hex in Palette)
            {
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
                bool selected = string.Equals(hex, _selectedColorHex, StringComparison.OrdinalIgnoreCase);

                var swatchBorder = new Border
                {
                    Width = 32,
                    Height = 28,
                    Margin = new Thickness(0, 0, 6, 4),
                    Background = brush,
                    CornerRadius = new CornerRadius(6),
                    BorderBrush = selected ? new SolidColorBrush(Color.FromRgb(15, 23, 42)) : Brushes.Transparent,
                    BorderThickness = new Thickness(selected ? 2.5 : 0),
                    Cursor = Cursors.Hand,
                    Tag = hex
                };

                if (selected)
                {
                    swatchBorder.Child = new TextBlock
                    {
                        Text = "✓",
                        Foreground = Brushes.White,
                        FontWeight = FontWeights.Bold,
                        FontSize = 14,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }

                swatchBorder.MouseLeftButtonUp += (s, e) =>
                {
                    _selectedColorHex = hex;
                    BuildColorSwatches();
                };

                ColorSwatchPanel.Children.Add(swatchBorder);
            }
        }

        private void OnInsertMacroClick(object sender, RoutedEventArgs e)
        {
            if (BtnExpiryMacroPopup != null) BtnExpiryMacroPopup.IsChecked = false;
            if (sender is FrameworkElement fe && fe.Tag is string macro)
            {
                string lang = (BarcodePrint.Services.LocalizationService.Instance.CurrentLanguageCode ?? "ko").ToLowerInvariant();
                if (!lang.StartsWith("ko"))
                {
                    switch (macro)
                    {
                        case "{{오늘}}": macro = "{{TODAY}}"; break;
                        case "{{현재시간}}": macro = "{{TIME}}"; break;
                        case "{{일련번호}}": macro = "{{COUNT}}"; break;
                        case "{{요일}}": macro = "{{WEEKDAY}}"; break;
                        case "{{+1일}}": macro = "{{+1D}}"; break;
                        case "{{+3일}}": macro = "{{+3D}}"; break;
                        case "{{+7일}}": macro = "{{+7D}}"; break;
                        case "{{+1개월}}": macro = "{{+1M}}"; break;
                    }
                }
                var target = _lastFocusedTextBox ?? TxtPrintBody;
                int idx = target.CaretIndex;
                target.Text = (target.Text ?? "").Insert(idx, macro);
                target.CaretIndex = idx + macro.Length;
                target.Focus();
            }
        }

        private void OnBrowseLbmClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "라벨 서식 파일 (*.lbm)|*.lbm" };
            if (dlg.ShowDialog() == true)
            {
                ApplyLinkedLbmPath(dlg.FileName);
                RefreshSavedTemplatesCombo();
            }
        }

        private void OnDeleteCardClick(object sender, RoutedEventArgs e)
        {
            var res = MessageBox.Show(
                $"'{Card.CardTitle}' 메뉴 카드를 삭제하시겠습니까?",
                "메뉴 삭제 확인",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (res == MessageBoxResult.Yes)
            {
                IsDeleteRequested = true;
                DialogResult = true;
                Close();
            }
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtCardTitle.Text))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_8baec352"], BarcodePrint.Services.LocalizationService.Instance["BtnOk"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool isTemplateMode = RbModeTemplate.IsChecked == true;
            if (isTemplateMode && (string.IsNullOrWhiteSpace(_linkedLbmPath) || !File.Exists(_linkedLbmPath)))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_d72cc21b"], BarcodePrint.Services.LocalizationService.Instance["Loc_7655d5e1"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string catText = CboCategory.Text?.Trim();
            if (string.IsNullOrWhiteSpace(catText) || catText == "전체")
            {
                catText = "일반";
            }

            Card.CardTitle = TxtCardTitle.Text.Trim();
            Card.Category = catText;
            Card.CardColorHex = _selectedColorHex;
            Card.PaperWidthMm = double.TryParse(TxtPaperW.Text, out double w) && w >= 15 ? w : 50;
            Card.PaperHeightMm = double.TryParse(TxtPaperH.Text, out double h) && h >= 10 ? h : 30;
            Card.DefaultCopies = int.TryParse(TxtCopies.Text, out int c) && c >= 1 ? c : 1;
            Card.TargetPrinterName = "";

            if (isTemplateMode)
            {
                Card.LinkedLbmPath = _linkedLbmPath;
            }
            else
            {
                Card.LinkedLbmPath = "";
                Card.PrintHeader = TxtPrintHeader.Text;
                Card.PrintBody = TxtPrintBody.Text;
                Card.PrintFooter = TxtPrintFooter.Text;
                Card.BarcodeValue = GetEffectiveBarcodeValue();
                Card.BarcodeFormatType = GetEffectiveBarcodeFormatType();
            }

            IsDeleteRequested = false;
            DialogResult = true;
            Close();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
