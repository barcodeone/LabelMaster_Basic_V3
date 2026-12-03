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
        }

        private const string DefaultPrinterOptionLabel = "(상단 기본 프린터 사용)";

        public TouchCardItem Card { get; private set; }
        public bool IsDeleteRequested { get; private set; }
        private readonly Dictionary<string, TouchPrinterProfile> _printerProfiles;
        private readonly string _fallbackPrinterName;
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
            string fallbackPrinterName = null)
        {
            InitializeComponent();
            _printerProfiles = printerProfiles ?? new Dictionary<string, TouchPrinterProfile>(StringComparer.OrdinalIgnoreCase);
            _fallbackPrinterName = fallbackPrinterName ?? "";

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
                        catList.Add(c.Trim());
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(Card.Category) && !catList.Contains(Card.Category))
            {
                catList.Add(Card.Category);
            }
            if (catList.Count == 0)
            {
                catList.AddRange(new[] { "카페·식품", "물류·포장", "매장·안내", "일반" });
            }

            CboCategory.ItemsSource = catList;
            CboCategory.Text = Card.Category;

            if (existing != null)
            {
                BtnDeleteCard.Visibility = Visibility.Visible;
            }

            TxtCardTitle.Text = Card.CardTitle;
            TxtPaperW.Text = Card.PaperWidthMm.ToString("0.#");
            TxtPaperH.Text = Card.PaperHeightMm.ToString("0.#");
            TxtCopies.Text = Card.DefaultCopies.ToString();
            TxtPrintHeader.Text = Card.PrintHeader;
            TxtPrintBody.Text = Card.PrintBody;
            TxtPrintFooter.Text = Card.PrintFooter;
            TxtBarcodeValue.Text = Card.BarcodeValue;
            _linkedLbmPath = Card.LinkedLbmPath ?? "";
            _selectedColorHex = string.IsNullOrWhiteSpace(Card.CardColorHex) ? Palette[0] : Card.CardColorHex;

            BuildColorSwatches();
            LoadCardPrinters();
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

        private void LoadCardPrinters()
        {
            var list = new List<string> { DefaultPrinterOptionLabel };
            try
            {
                var available = BarcodePrint.Model.Addons.AddonPrintHelper.GetAvailablePrinters();
                foreach (var p in available)
                {
                    if (!string.IsNullOrWhiteSpace(p) && !list.Contains(p)) list.Add(p);
                }
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(Card.TargetPrinterName) && !list.Contains(Card.TargetPrinterName))
            {
                list.Add(Card.TargetPrinterName);
            }

            CboCardPrinter.ItemsSource = list;
            if (!string.IsNullOrWhiteSpace(Card.TargetPrinterName) && list.Contains(Card.TargetPrinterName))
            {
                CboCardPrinter.SelectedItem = Card.TargetPrinterName;
            }
            else
            {
                CboCardPrinter.SelectedIndex = 0;
            }
        }

        private void OnEditCardPrinterProfileClick(object sender, RoutedEventArgs e)
        {
            string selected = CboCardPrinter.SelectedItem as string;
            string printerName = (!string.IsNullOrWhiteSpace(selected) && selected != DefaultPrinterOptionLabel)
                ? selected
                : _fallbackPrinterName;

            if (string.IsNullOrWhiteSpace(printerName))
            {
                MessageBox.Show("설정할 프린터를 먼저 선택해 주세요.", "프린터 필요", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            ShowPrinterProfileDialog(printerName, _printerProfiles, this);
        }

        public static bool ShowPrinterProfileDialog(string printerName, Dictionary<string, TouchPrinterProfile> profiles, Window owner)
        {
            if (string.IsNullOrWhiteSpace(printerName) || profiles == null) return false;
            if (!profiles.TryGetValue(printerName, out var profile) || profile == null)
            {
                profile = new TouchPrinterProfile { PrinterName = printerName };
            }

            var dlg = new Window
            {
                Title = $"⚙️ 프린터별 인쇄 설정 - {printerName}",
                Width = 420,
                Height = 365,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                FontFamily = owner?.FontFamily ?? new FontFamily("맑은 고딕")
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
                dp.Children.Add(new TextBlock { Text = label, Width = 110, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), VerticalAlignment = VerticalAlignment.Center });
                var cb = new ComboBox { Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
                foreach (var it in items) cb.Items.Add(it);
                cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selectedIdx));
                dp.Children.Add(cb);
                form.Children.Add(dp);
                return cb;
            }

            var cbDpi = AddComboRow("해상도 (DPI)", new[] { "자동 감지 (Auto)", "203 DPI (8 dots/mm)", "300 DPI (12 dots/mm)" },
                profile.Dpi == 203 ? 1 : (profile.Dpi == 300 ? 2 : 0));
            var cbSensor = AddComboRow("용지 유형", new[] { "간격 용지 (라벨 스티커)", "연속 용지 (영수증/리본)" },
                profile.IsContinuous ? 1 : 0);
            var cbMethod = AddComboRow("인쇄 방식", new[] { "프린터 기본값 사용", "감열식 (Direct Thermal)", "열전사 (Thermal Transfer / 먹지)" },
                profile.UseThermalRibbon == null ? 0 : (profile.UseThermalRibbon == false ? 1 : 2));
            var cbCutter = AddComboRow("자동 커팅", new[] { "프린터 기본값 사용", "커팅 사용", "커팅 미사용" },
                profile.UseCutter == null ? 0 : (profile.UseCutter == true ? 1 : 2));

            var offGrid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            offGrid.Children.Add(new TextBlock { Text = "위치 보정(mm)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), VerticalAlignment = VerticalAlignment.Center });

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
            var cancelBtn = new Button { Content = "취소", Width = 76, Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            cancelBtn.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };
            var saveBtn = new Button { Content = "설정 저장", Width = 96, Height = 32, IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(5, 150, 105)), Foreground = Brushes.White, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0) };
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
                    new SavedTemplateOption { DisplayName = "(저장된 라벨 서식 선택...)", FilePath = "" }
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
                    MessageBox.Show("와이파이 이름(SSID)을 입력해 주세요.", "입력 확인", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                TxtLinkedLbmTitle.Text = "연결된 라벨 서식이 없습니다.";
                TxtLinkedLbmPathSummary.Text = "위에서 저장된 서식을 선택하거나 아래 버튼으로 기본 편집화면에서 디자인하세요.";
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
                MessageBox.Show($"편집화면을 여는 중 오류가 발생했습니다: {ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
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
                BarcodeValue = isTemplateMode ? "" : TxtBarcodeValue.Text,
                LinkedLbmPath = isTemplateMode ? _linkedLbmPath : ""
            };

            if (TxtPreviewSpec != null)
            {
                TxtPreviewSpec.Text = $"{previewItem.PaperWidthMm:0.#} × {previewItem.PaperHeightMm:0.#} mm";
            }

            try
            {
                using (var bmp = TouchCardRenderEngine.RenderCardToBitmap(previewItem, 1, 203))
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
            if (sender is Button btn && btn.Tag is string macro)
            {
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
                MessageBox.Show("메뉴(버튼) 이름을 입력해 주세요.", "확인", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool isTemplateMode = RbModeTemplate.IsChecked == true;
            if (isTemplateMode && (string.IsNullOrWhiteSpace(_linkedLbmPath) || !File.Exists(_linkedLbmPath)))
            {
                MessageBox.Show("연결할 라벨 서식(.lbm)을 선택하거나 [편집화면에서 새로 디자인]을 눌러 서식을 먼저 만들어 주세요.", "서식 선택 필요", MessageBoxButton.OK, MessageBoxImage.Information);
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
            string selPrinter = CboCardPrinter.SelectedItem as string;
            Card.TargetPrinterName = (!string.IsNullOrWhiteSpace(selPrinter) && selPrinter != DefaultPrinterOptionLabel)
                ? selPrinter
                : "";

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
                Card.BarcodeValue = TxtBarcodeValue.Text;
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
