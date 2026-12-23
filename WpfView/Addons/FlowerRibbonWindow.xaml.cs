using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarcodePrint.Model.Addons;
using BarcodePrint.Model.Addons.Ribbon;
using BarcodePrint.Services;
using Color = System.Windows.Media.Color;

namespace BarcodePrint.WpfView.Addons
{
    public partial class FlowerRibbonWindow : Window
    {
        public event Action BackToDashboardRequested;

        private void OnBackToDashboardClick(object sender, RoutedEventArgs e)
        {
            SaveCurrentState();
            if (BackToDashboardRequested != null) BackToDashboardRequested.Invoke();
            else Close();
        }

        private void OnResetCurrentRibbonClick(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                "현재 화면의 리본 규격, 여백, 문구 및 좌·우 크기/장평/자간 설정을 기본값(60×1200mm, 100%)으로 초기화하시겠습니까?\n\n※ 저장해 둔 리본 템플릿과 단골 문구는 유지됩니다.",
                "현재 설정 초기화",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);

            if (confirm != MessageBoxResult.Yes) return;

            var defaults = new RibbonProjectModel();
            ApplyProjectToUi(defaults);
            BuildPhraseChips();
            TxtRibbonPrintStatus.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_cf819f98"];
            TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105));
        }

        private void OnResetAllRibbonStudioClick(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                "화환 리본 스튜디오의 현재 설정뿐만 아니라 저장된 모든 리본 템플릿, 사용자 경조사어, 단골 보내는 분 목록을 완전히 초기화하시겠습니까?\n\n※ 이 작업은 되돌릴 수 없습니다.",
                "리본 스튜디오 전체 초기화",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (confirm != MessageBoxResult.Yes) return;

            _customPhrases.Clear();
            _customSenders.Clear();
            _savedTemplates.Clear();
            _editingPhraseId = null;
            _editingSenderId = null;

            RibbonPresetStore.SaveCustomPhrases(_customPhrases);
            RibbonPresetStore.SaveCustomSenders(_customSenders);
            RibbonPresetStore.SaveTemplates(_savedTemplates);

            var defaults = new RibbonProjectModel();
            RibbonPresetStore.SaveLastProject(defaults);

            RefreshRibbonTemplatesCombo();
            BuildSenderChips();
            ApplyProjectToUi(defaults);
            BuildPhraseChips();

            TxtRibbonPrintStatus.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_af575c93"];
            TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
        }
        private readonly IStoreLicenseService _licenseService = StoreLicenseService.Instance;
        private readonly RibbonProjectModel _model = new RibbonProjectModel();
        private readonly System.Windows.Threading.DispatcherTimer _renderDebounceTimer;
        private List<RibbonPhrasePreset> _customPhrases = new List<RibbonPhrasePreset>();
        private List<RibbonSenderPreset> _customSenders = new List<RibbonSenderPreset>();
        private List<RibbonTemplatePreset> _savedTemplates = new List<RibbonTemplatePreset>();
        private string _editingPhraseId = null;
        private string _editingSenderId = null;
        private bool _isReady = false;
        private bool _isSyncingTemplateCombo = false;
        private bool _isSyncingPhraseCombo = false;
        private bool _isSyncingFontScale = false;
        private bool _isSyncingStyleControls = false;

        public FlowerRibbonWindow()
        {
            InitializeComponent();
            _licenseService.LicenseChanged += OnLicenseChanged;

            _renderDebounceTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(120)
            };
            _renderDebounceTimer.Tick += (s, e) =>
            {
                _renderDebounceTimer.Stop();
                SyncModelAndRender();
            };

            _customPhrases = RibbonPresetStore.LoadCustomPhrases();
            _customSenders = RibbonPresetStore.LoadCustomSenders();
            _savedTemplates = RibbonPresetStore.LoadTemplates();

            LoadPrinters();
            LoadFonts();
            BuildPhraseChips();
            BuildSenderChips();
            RefreshRibbonTemplatesCombo();
            RestoreLastProject();

            _isReady = true;
            RefreshLicenseBanner();
            SyncModelAndRender();
        }

        private void ApplyProjectToUi(RibbonProjectModel m)
        {
            if (m == null) return;
            bool prevReady = _isReady;
            _isReady = false;
            try
            {
                TxtWidthMm.Text = m.RibbonWidthMm.ToString("0.#");
                TxtLengthMm.Text = Math.Min(1700, m.RibbonLengthMm).ToString("0.#");
                TxtLeftTopMarginMm.Text = m.GetEffectiveTopMargin(false).ToString("0.#");
                TxtRightTopMarginMm.Text = m.GetEffectiveTopMargin(true).ToString("0.#");
                TxtBottomMarginMm.Text = m.BottomMarginMm.ToString("0.#");
                TxtRightPhrase.Text = m.RightPhrase ?? "祝發展";
                TxtLeftMain.Text = m.LeftSenderMain ?? "";
                TxtLeftSub.Text = m.LeftSenderSub ?? "";
                ChkTwoColumnSender.IsChecked = m.UseTwoColumnSender;
                if (!string.IsNullOrEmpty(m.FontFamilyName)) CboFontFamily.SelectedItem = m.FontFamilyName;
                ChkBold.IsChecked = m.IsBold;

                // 좌·우 개별 스타일 복원 (기존 공용 설정과 100% 호환)
                _model.FontScaleRatio = m.FontScaleRatio > 0 ? m.FontScaleRatio : 1.0;
                _model.VerticalStretchRatio = m.VerticalStretchRatio > 0 ? m.VerticalStretchRatio : 1.0;
                _model.LetterSpacingRatio = m.LetterSpacingRatio > 0 ? m.LetterSpacingRatio : 1.0;

                _model.LeftFontScaleRatio = m.GetEffectiveFontScale(false);
                _model.LeftVerticalStretchRatio = m.GetEffectiveStretch(false);
                _model.LeftLetterSpacingRatio = m.GetEffectiveSpacing(false);

                _model.RightFontScaleRatio = m.GetEffectiveFontScale(true);
                _model.RightVerticalStretchRatio = m.GetEffectiveStretch(true);
                _model.RightLetterSpacingRatio = m.GetEffectiveSpacing(true);

                LoadStyleControlsFromModel();
                UpdateLeftSubColumnVisibility(m.UseTwoColumnSender);

                ChkThermalRibbon.IsChecked = m.UseThermalRibbon;
                ChkUseCutter.IsChecked = m.UseCutter;
                if (TxtPairCopies != null) TxtPairCopies.Text = Math.Max(1, m.PairCopies).ToString();
            }
            finally
            {
                _isReady = prevReady;
            }
            if (_isReady) SyncModelAndRender();
        }

        private void RefreshRibbonTemplatesCombo(string selectId = null)
        {
            if (CboRibbonTemplates == null) return;
            _isSyncingTemplateCombo = true;
            try
            {
                var items = new List<RibbonTemplatePreset>
                {
                    new RibbonTemplatePreset { Id = "", Name = BarcodePrint.Services.LocalizationService.Instance["RibbonSelectTemplate"] }
                };
                items.AddRange(_savedTemplates);
                CboRibbonTemplates.ItemsSource = items;
                var match = !string.IsNullOrEmpty(selectId) ? items.FirstOrDefault(x => x.Id == selectId) : null;
                CboRibbonTemplates.SelectedItem = match ?? items[0];
            }
            finally
            {
                _isSyncingTemplateCombo = false;
            }
        }

        private void OnRibbonTemplateSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingTemplateCombo || !_isReady) return;
            if (CboRibbonTemplates.SelectedItem is RibbonTemplatePreset tpl && !string.IsNullOrEmpty(tpl.Id) && tpl.Project != null)
            {
                ApplyProjectToUi(tpl.Project);
                TxtRibbonPrintStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2dd627d5"], tpl.Name);
                TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(219, 39, 119));
            }
        }

        private void OnSaveRibbonTemplateClick(object sender, RoutedEventArgs e)
        {
            SyncModelAndRender();
            string defaultName = $"{_model.LeftSenderMain} ({_model.RightPhrase})".Trim();
            if (defaultName.Length > 26) defaultName = defaultName.Substring(0, 26);

            var prompt = new Window
            {
                Title = "리본 템플릿 저장",
                Width = 360,
                Height = 165,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = ResolveOwnerWindow(),
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                FontFamily = this.FontFamily
            };
            var grid = new Grid { Margin = new Thickness(16) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            grid.Children.Add(new TextBlock { Text = "저장할 리본 템플릿 이름을 입력하세요:", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)), Margin = new Thickness(0, 0, 0, 8) });
            var tb = new TextBox { Text = defaultName, Height = 30, Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center };
            Grid.SetRow(tb, 1);
            grid.Children.Add(tb);

            string enteredName = null;
            var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            var cancelB = new Button { Content = "취소", Width = 70, Height = 30, Margin = new Thickness(0, 0, 6, 0) };
            cancelB.Click += (s2, e2) => { prompt.DialogResult = false; prompt.Close(); };
            var okB = new Button { Content = "저장", Width = 76, Height = 30, IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(219, 39, 119)), Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0) };
            okB.Click += (s2, e2) =>
            {
                if (string.IsNullOrWhiteSpace(tb.Text)) return;
                enteredName = tb.Text.Trim();
                prompt.DialogResult = true;
                prompt.Close();
            };
            btnPanel.Children.Add(cancelB);
            btnPanel.Children.Add(okB);
            Grid.SetRow(btnPanel, 2);
            grid.Children.Add(btnPanel);

            prompt.Content = grid;
            prompt.Loaded += (s2, e2) => { tb.Focus(); tb.SelectAll(); };

            if (prompt.ShowDialog() != true || string.IsNullOrWhiteSpace(enteredName)) return;

            var snapshot = new RibbonProjectModel
            {
                RibbonWidthMm = _model.RibbonWidthMm,
                RibbonLengthMm = _model.RibbonLengthMm,
                TopMarginMm = _model.TopMarginMm,
                LeftTopMarginMm = _model.GetEffectiveTopMargin(false),
                RightTopMarginMm = _model.GetEffectiveTopMargin(true),
                BottomMarginMm = _model.BottomMarginMm,
                SideMarginMm = _model.SideMarginMm,
                RightPhrase = _model.RightPhrase,
                LeftSenderMain = _model.LeftSenderMain,
                LeftSenderSub = _model.LeftSenderSub,
                UseTwoColumnSender = _model.UseTwoColumnSender,
                FontFamilyName = _model.FontFamilyName,
                IsBold = _model.IsBold,
                FontScaleRatio = _model.FontScaleRatio,
                VerticalStretchRatio = _model.VerticalStretchRatio,
                LetterSpacingRatio = _model.LetterSpacingRatio,
                LeftFontScaleRatio = _model.GetEffectiveFontScale(false),
                LeftVerticalStretchRatio = _model.GetEffectiveStretch(false),
                LeftLetterSpacingRatio = _model.GetEffectiveSpacing(false),
                RightFontScaleRatio = _model.GetEffectiveFontScale(true),
                RightVerticalStretchRatio = _model.GetEffectiveStretch(true),
                RightLetterSpacingRatio = _model.GetEffectiveSpacing(true),
                UseThermalRibbon = _model.UseThermalRibbon,
                UseCutter = _model.UseCutter,
                PairCopies = _model.PairCopies
            };

            var existing = _savedTemplates.FirstOrDefault(x => string.Equals(x.Name, enteredName, StringComparison.OrdinalIgnoreCase));
            string targetId;
            if (existing != null)
            {
                existing.Project = snapshot;
                targetId = existing.Id;
            }
            else
            {
                var created = new RibbonTemplatePreset { Name = enteredName, Project = snapshot };
                _savedTemplates.Insert(0, created);
                targetId = created.Id;
            }

            RibbonPresetStore.SaveTemplates(_savedTemplates);
            RefreshRibbonTemplatesCombo(targetId);
            TxtRibbonPrintStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_53cfb820"], enteredName);
            TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105));
        }

        private void OnDeleteRibbonTemplateClick(object sender, RoutedEventArgs e)
        {
            if (CboRibbonTemplates.SelectedItem is RibbonTemplatePreset tpl && !string.IsNullOrEmpty(tpl.Id))
            {
                if (MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_164daa1e"], tpl.Name), BarcodePrint.Services.LocalizationService.Instance["Loc_cd437a9d"], MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                _savedTemplates.RemoveAll(x => x.Id == tpl.Id);
                RibbonPresetStore.SaveTemplates(_savedTemplates);
                RefreshRibbonTemplatesCombo();
                TxtRibbonPrintStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_995b5be0"], tpl.Name);
                TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
            }
            else
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_e9fe4e0a"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void RestoreLastProject()
        {
            var last = RibbonPresetStore.LoadLastProject();
            if (last == null) return;
            ApplyProjectToUi(last);
        }

        protected override void OnClosed(EventArgs e)
        {
            _licenseService.LicenseChanged -= OnLicenseChanged;
            RibbonPresetStore.SaveLastProject(_model);
            base.OnClosed(e);
        }

        private void OnLicenseChanged(object sender, AddonModuleType module)
        {
            if (module == AddonModuleType.FlowerRibbon)
            {
                Dispatcher.BeginInvoke(new Action(RefreshLicenseBanner));
            }
        }

        private void RefreshLicenseBanner()
        {
            var state = _licenseService.GetModuleState(AddonModuleType.FlowerRibbon);
            TxtLicenseBanner.Text = state.HeaderBannerText;
            BtnUpgradeNow.Visibility = state.IsPurchased ? Visibility.Collapsed : Visibility.Visible;

            if (state.IsPurchased)
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(6, 78, 59));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                TxtLicenseBanner.Foreground = new SolidColorBrush(Color.FromRgb(167, 243, 208));
            }
            else if (state.Status == AddonLicenseStatus.DailyTicketExhausted)
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(120, 53, 15));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                TxtLicenseBanner.Foreground = new SolidColorBrush(Color.FromRgb(253, 230, 138));
            }
            else
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(150, 131, 24, 67));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(244, 114, 182));
                TxtLicenseBanner.Foreground = new SolidColorBrush(Color.FromRgb(252, 231, 243));
            }
        }

        public void SaveCurrentState()
        {
            RibbonPresetStore.SaveLastProject(_model);
        }

        private Window ResolveOwnerWindow()
        {
            return this.IsLoaded && this.IsVisible ? this : Application.Current?.MainWindow;
        }

        private void OnUpgradeClick(object sender, RoutedEventArgs e)
        {
            var dlg = new AddonPurchaseDialog(AddonModuleType.FlowerRibbon) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
        }

        private bool EnsureCanExecuteOrShowPurchase()
        {
            if (_licenseService.GetModuleState(AddonModuleType.FlowerRibbon).CanExecuteAction)
            {
                return true;
            }
            var dlg = new AddonPurchaseDialog(AddonModuleType.FlowerRibbon) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
            return _licenseService.GetModuleState(AddonModuleType.FlowerRibbon).CanExecuteAction;
        }

        private bool _isLoadingPrinters = false;

        private async void LoadPrinters()
        {
            _isLoadingPrinters = true;
            try
            {
                var printers = await Task.Run(() => AddonPrintHelper.GetAvailablePrinters());
                CboPrinters.ItemsSource = printers;
                string pref = AddonPrintHelper.ResolvePreferredPrinter(printers);
                if (!string.IsNullOrEmpty(pref)) CboPrinters.SelectedItem = pref;
            }
            catch { }
            finally
            {
                _isLoadingPrinters = false;
            }
        }

        private void OnPrinterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady || _isLoadingPrinters) return;
            AddonPrintHelper.SavePreferredPrinter(CboPrinters.SelectedItem?.ToString());
        }

        private void OnOpenPrinterSettingsClick(object sender, RoutedEventArgs e)
        {
            string updated = AddonPrintHelper.OpenPrinterSettingsDialog(CboPrinters, CboPrinters.SelectedItem?.ToString());
            if (!string.IsNullOrWhiteSpace(updated))
            {
                AddonPrintHelper.SavePreferredPrinter(updated);
            }
            LoadPrinters();
        }

        private List<string> GetFavoriteFontsList()
        {
            string raw = BarcodePrint.Model.AppSettings.Default.RibbonFavoriteFonts;
            var list = string.IsNullOrWhiteSpace(raw)
                ? new List<string>()
                : raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                     .Select(f => f.Trim())
                     .Where(f => !string.IsNullOrEmpty(f))
                     .Distinct()
                     .ToList();

            if (list.Count == 0)
            {
                list.AddRange(RibbonFontManagerDialog.DefaultRibbonFonts);
            }
            return list;
        }

        private void LoadFonts()
        {
            var fonts = GetFavoriteFontsList();
            CboFontFamily.ItemsSource = fonts;
            CboFontFamily.SelectedIndex = 0;
        }

        private void OnManageFontsClick(object sender, RoutedEventArgs e)
        {
            string prevFont = CboFontFamily.SelectedItem?.ToString();
            var dlg = new RibbonFontManagerDialog(GetFavoriteFontsList());
            var ownerWin = Window.GetWindow(CboFontFamily) ?? Application.Current?.MainWindow;
            if (ownerWin != null && ownerWin.IsLoaded)
            {
                dlg.Owner = ownerWin;
            }
            if (dlg.ShowDialog() == true && dlg.ResultFonts != null && dlg.ResultFonts.Count > 0)
            {
                BarcodePrint.Model.AppSettings.Default.RibbonFavoriteFonts = string.Join(";", dlg.ResultFonts);
                BarcodePrint.Model.AppSettings.Default.Save();

                CboFontFamily.ItemsSource = dlg.ResultFonts;
                if (!string.IsNullOrEmpty(prevFont) && dlg.ResultFonts.Contains(prevFont))
                    CboFontFamily.SelectedItem = prevFont;
                else
                    CboFontFamily.SelectedIndex = 0;
            }
        }

        private void BuildPhraseChips()
        {
            if (CboPhrasePresets == null) return;
            _isSyncingPhraseCombo = true;
            try
            {
                var items = new List<RibbonPhrasePreset>
                {
                    new RibbonPhrasePreset { Id = "", DisplayLabel = BarcodePrint.Services.LocalizationService.Instance["RibbonSelectPhrase"], PhraseText = "", MeaningHint = "" }
                };
                items.AddRange(_customPhrases);
                items.AddRange(RibbonPhrasePreset.BuiltInPhrases);

                CboPhrasePresets.ItemsSource = items;

                RibbonPhrasePreset match = null;
                if (!string.IsNullOrEmpty(_editingPhraseId))
                {
                    match = items.FirstOrDefault(x => x.Id == _editingPhraseId);
                }
                else
                {
                    string curText = TxtRightPhrase?.Text?.Trim();
                    if (!string.IsNullOrEmpty(curText))
                    {
                        match = items.FirstOrDefault(x => !string.IsNullOrEmpty(x.PhraseText) && string.Equals(x.PhraseText, curText, StringComparison.Ordinal));
                    }
                }
                CboPhrasePresets.SelectedItem = match ?? items[0];

                bool isCustomSelected = match != null && match.IsCustom;
                if (BtnUpdatePhrase != null) BtnUpdatePhrase.Visibility = isCustomSelected ? Visibility.Visible : Visibility.Collapsed;
                if (BtnDeletePhrase != null) BtnDeletePhrase.Visibility = isCustomSelected ? Visibility.Visible : Visibility.Collapsed;
            }
            finally
            {
                _isSyncingPhraseCombo = false;
            }
        }

        private void OnPhrasePresetSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingPhraseCombo || !_isReady) return;
            if (CboPhrasePresets?.SelectedItem is RibbonPhrasePreset p && !string.IsNullOrEmpty(p.PhraseText))
            {
                TxtRightPhrase.Text = p.PhraseText;
                if (p.IsCustom)
                {
                    _editingPhraseId = p.Id;
                    if (BtnUpdatePhrase != null) BtnUpdatePhrase.Visibility = Visibility.Visible;
                    if (BtnDeletePhrase != null) BtnDeletePhrase.Visibility = Visibility.Visible;
                }
                else
                {
                    _editingPhraseId = null;
                    if (BtnUpdatePhrase != null) BtnUpdatePhrase.Visibility = Visibility.Collapsed;
                    if (BtnDeletePhrase != null) BtnDeletePhrase.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void OnSaveCustomPhraseClick(object sender, RoutedEventArgs e)
        {
            string text = TxtRightPhrase.Text?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_2cea9fe9"], BarcodePrint.Services.LocalizationService.Instance["Loc_d6c530f0"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var item = new RibbonPhrasePreset
            {
                Category = "사용자 저장",
                DisplayLabel = text,
                PhraseText = text,
                IsCustom = true
            };
            _customPhrases.Insert(0, item);
            _editingPhraseId = item.Id;
            RibbonPresetStore.SaveCustomPhrases(_customPhrases);
            BuildPhraseChips();
        }

        private void OnUpdateCustomPhraseClick(object sender, RoutedEventArgs e)
        {
            string text = TxtRightPhrase.Text?.Trim();
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(_editingPhraseId)) return;

            var target = _customPhrases.FirstOrDefault(x => x.Id == _editingPhraseId);
            if (target != null)
            {
                target.DisplayLabel = text;
                target.PhraseText = text;
                RibbonPresetStore.SaveCustomPhrases(_customPhrases);
                BuildPhraseChips();
            }
        }

        private void OnDeleteCustomPhraseClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_editingPhraseId)) return;
            var target = _customPhrases.FirstOrDefault(x => x.Id == _editingPhraseId);
            if (target == null) return;

            if (MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c15eda1c"], target.PhraseText), BarcodePrint.Services.LocalizationService.Instance["Loc_73768d45"], MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _customPhrases.RemoveAll(x => x.Id == target.Id);
            _editingPhraseId = null;
            RibbonPresetStore.SaveCustomPhrases(_customPhrases);
            BuildPhraseChips();
        }

        private void BuildSenderChips()
        {
            if (SenderChipPanel == null) return;
            SenderChipPanel.Children.Clear();

            foreach (var sp in _customSenders)
            {
                bool isEditing = sp.Id == _editingSenderId;
                var chipBorder = new Border
                {
                    Background = isEditing ? new SolidColorBrush(Color.FromRgb(224, 242, 254)) : new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                    BorderBrush = new SolidColorBrush(isEditing ? Color.FromRgb(37, 99, 235) : Color.FromRgb(203, 213, 225)),
                    BorderThickness = new Thickness(isEditing ? 1.5 : 1),
                    CornerRadius = new CornerRadius(6),
                    Margin = new Thickness(0, 0, 5, 5),
                    Padding = new Thickness(6, 2, 4, 2)
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                string label = string.IsNullOrWhiteSpace(sp.SubText) ? sp.MainText : $"{sp.MainText} ({sp.SubText})";
                var selectBtn = new Button
                {
                    Content = label,
                    Background = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 11.5,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Padding = new Thickness(2, 2, 4, 2),
                    ToolTip = "클릭: 보내는 분 적용 및 수정 모드"
                };
                selectBtn.Click += (s, e) =>
                {
                    _editingSenderId = sp.Id;
                    TxtLeftMain.Text = sp.MainText;
                    TxtLeftSub.Text = sp.SubText;
                    ChkTwoColumnSender.IsChecked = sp.UseTwoColumn;
                    BtnUpdateSender.Visibility = Visibility.Visible;
                    BuildSenderChips();
                };
                var delBtn = new Button
                {
                    Content = "✕",
                    Background = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    FontWeight = FontWeights.Bold,
                    FontSize = 10.5,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Padding = new Thickness(3, 0, 3, 0),
                    ToolTip = "저장된 보내는 분 삭제"
                };
                delBtn.Click += (s, e) =>
                {
                    if (MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_24414eb1"], sp.MainText), BarcodePrint.Services.LocalizationService.Instance["Loc_73768d45"], MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return;
                    _customSenders.RemoveAll(x => x.Id == sp.Id);
                    if (_editingSenderId == sp.Id)
                    {
                        _editingSenderId = null;
                        BtnUpdateSender.Visibility = Visibility.Collapsed;
                    }
                    RibbonPresetStore.SaveCustomSenders(_customSenders);
                    BuildSenderChips();
                };
                row.Children.Add(selectBtn);
                row.Children.Add(delBtn);
                chipBorder.Child = row;
                SenderChipPanel.Children.Add(chipBorder);
            }
        }

        private void OnSaveCustomSenderClick(object sender, RoutedEventArgs e)
        {
            string main = TxtLeftMain.Text?.Trim();
            if (string.IsNullOrEmpty(main))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_1076fc0f"], BarcodePrint.Services.LocalizationService.Instance["Loc_d6c530f0"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var item = new RibbonSenderPreset
            {
                MainText = main,
                SubText = TxtLeftSub.Text?.Trim() ?? "",
                UseTwoColumn = ChkTwoColumnSender.IsChecked == true
            };
            _customSenders.Insert(0, item);
            _editingSenderId = item.Id;
            BtnUpdateSender.Visibility = Visibility.Visible;
            RibbonPresetStore.SaveCustomSenders(_customSenders);
            BuildSenderChips();
        }

        private void OnUpdateCustomSenderClick(object sender, RoutedEventArgs e)
        {
            string main = TxtLeftMain.Text?.Trim();
            if (string.IsNullOrEmpty(main) || string.IsNullOrEmpty(_editingSenderId)) return;

            var target = _customSenders.FirstOrDefault(x => x.Id == _editingSenderId);
            if (target != null)
            {
                target.MainText = main;
                target.SubText = TxtLeftSub.Text?.Trim() ?? "";
                target.UseTwoColumn = ChkTwoColumnSender.IsChecked == true;
                RibbonPresetStore.SaveCustomSenders(_customSenders);
                BuildSenderChips();
            }
        }

        private void OnSizePresetClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tag)
            {
                var parts = tag.Split(',');
                if (parts.Length == 2)
                {
                    TxtWidthMm.Text = parts[0];
                    TxtLengthMm.Text = parts[1];
                }
            }
        }

        private void OnFontChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady) return;
            SyncModelAndRender();
        }

        private void UpdateLeftSubColumnVisibility(bool showTwoCol)
        {
            if (TxtLeftSub != null)
            {
                TxtLeftSub.Visibility = showTwoCol ? Visibility.Visible : Visibility.Collapsed;
            }
            if (ColLeftSubSpacer != null)
            {
                ColLeftSubSpacer.Width = showTwoCol ? new GridLength(6) : new GridLength(0);
            }
            if (ColLeftSubInput != null)
            {
                ColLeftSubInput.Width = showTwoCol ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            }
        }

        private void LoadStyleControlsFromModel()
        {
            _isSyncingStyleControls = true;
            _isSyncingFontScale = true;
            try
            {
                double lFontPct = Math.Max(10, Math.Round(_model.GetEffectiveFontScale(false) * 100));
                double lStretchPct = Math.Max(50, Math.Min(200, Math.Round(_model.GetEffectiveStretch(false) * 100)));
                double lSpacingPct = Math.Max(20, Math.Min(130, Math.Round(_model.GetEffectiveSpacing(false) * 100)));

                if (TxtLeftFontScalePct != null) TxtLeftFontScalePct.Text = lFontPct.ToString("0");
                if (SldLeftFontScale != null) SldLeftFontScale.Value = Math.Max(SldLeftFontScale.Minimum, Math.Min(SldLeftFontScale.Maximum, lFontPct));
                if (SldLeftStretch != null) SldLeftStretch.Value = lStretchPct;
                if (TxtLeftStretchPct != null) TxtLeftStretchPct.Text = $"{(int)lStretchPct}%";
                if (SldLeftSpacing != null) SldLeftSpacing.Value = lSpacingPct;
                if (TxtLeftSpacingPct != null) TxtLeftSpacingPct.Text = $"{(int)lSpacingPct}%";

                double rFontPct = Math.Max(10, Math.Round(_model.GetEffectiveFontScale(true) * 100));
                double rStretchPct = Math.Max(50, Math.Min(200, Math.Round(_model.GetEffectiveStretch(true) * 100)));
                double rSpacingPct = Math.Max(20, Math.Min(130, Math.Round(_model.GetEffectiveSpacing(true) * 100)));

                if (TxtRightFontScalePct != null) TxtRightFontScalePct.Text = rFontPct.ToString("0");
                if (SldRightFontScale != null) SldRightFontScale.Value = Math.Max(SldRightFontScale.Minimum, Math.Min(SldRightFontScale.Maximum, rFontPct));
                if (SldRightStretch != null) SldRightStretch.Value = rStretchPct;
                if (TxtRightStretchPct != null) TxtRightStretchPct.Text = $"{(int)rStretchPct}%";
                if (SldRightSpacing != null) SldRightSpacing.Value = rSpacingPct;
                if (TxtRightSpacingPct != null) TxtRightSpacingPct.Text = $"{(int)rSpacingPct}%";
            }
            finally
            {
                _isSyncingFontScale = false;
                _isSyncingStyleControls = false;
            }
        }

        private void ApplyStyleControlsToModel()
        {
            double lFontPct = (TxtLeftFontScalePct != null && double.TryParse(TxtLeftFontScalePct.Text, out double lfp) && lfp >= 10)
                ? lfp
                : (SldLeftFontScale != null ? SldLeftFontScale.Value : 100.0);
            double lStretchPct = SldLeftStretch != null ? SldLeftStretch.Value : 100.0;
            double lSpacingPct = SldLeftSpacing != null ? SldLeftSpacing.Value : 100.0;

            double rFontPct = (TxtRightFontScalePct != null && double.TryParse(TxtRightFontScalePct.Text, out double rfp) && rfp >= 10)
                ? rfp
                : (SldRightFontScale != null ? SldRightFontScale.Value : 100.0);
            double rStretchPct = SldRightStretch != null ? SldRightStretch.Value : 100.0;
            double rSpacingPct = SldRightSpacing != null ? SldRightSpacing.Value : 100.0;

            _model.LeftFontScaleRatio = Math.Max(0.1, lFontPct / 100.0);
            _model.LeftVerticalStretchRatio = lStretchPct / 100.0;
            _model.LeftLetterSpacingRatio = lSpacingPct / 100.0;

            _model.RightFontScaleRatio = Math.Max(0.1, rFontPct / 100.0);
            _model.RightVerticalStretchRatio = rStretchPct / 100.0;
            _model.RightLetterSpacingRatio = rSpacingPct / 100.0;

            _model.FontScaleRatio = _model.LeftFontScaleRatio.Value;
            _model.VerticalStretchRatio = _model.LeftVerticalStretchRatio.Value;
            _model.LetterSpacingRatio = _model.LeftLetterSpacingRatio.Value;

            if (TxtLeftStretchPct != null) TxtLeftStretchPct.Text = $"{(int)Math.Round(lStretchPct)}%";
            if (TxtLeftSpacingPct != null) TxtLeftSpacingPct.Text = $"{(int)Math.Round(lSpacingPct)}%";
            if (TxtRightStretchPct != null) TxtRightStretchPct.Text = $"{(int)Math.Round(rStretchPct)}%";
            if (TxtRightSpacingPct != null) TxtRightSpacingPct.Text = $"{(int)Math.Round(rSpacingPct)}%";
        }

        private void OnLeftFontScaleChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _isSyncingFontScale || _isSyncingStyleControls) return;
            _isSyncingFontScale = true;
            try
            {
                if (TxtLeftFontScalePct != null) TxtLeftFontScalePct.Text = $"{(int)Math.Round(e.NewValue)}";
            }
            finally { _isSyncingFontScale = false; }
            _renderDebounceTimer.Stop();
            _renderDebounceTimer.Start();
        }

        private void OnLeftFontScaleTextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady || _isSyncingFontScale || _isSyncingStyleControls) return;
            if (double.TryParse(TxtLeftFontScalePct?.Text, out double pct) && pct >= 10)
            {
                _isSyncingFontScale = true;
                try
                {
                    if (SldLeftFontScale != null) SldLeftFontScale.Value = Math.Max(SldLeftFontScale.Minimum, Math.Min(SldLeftFontScale.Maximum, pct));
                }
                finally { _isSyncingFontScale = false; }
                _renderDebounceTimer.Stop();
                _renderDebounceTimer.Start();
            }
        }

        private void OnLeftStretchChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _isSyncingStyleControls) return;
            if (TxtLeftStretchPct != null) TxtLeftStretchPct.Text = $"{(int)Math.Round(e.NewValue)}%";
            _renderDebounceTimer.Stop();
            _renderDebounceTimer.Start();
        }

        private void OnLeftSpacingChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _isSyncingStyleControls) return;
            if (TxtLeftSpacingPct != null) TxtLeftSpacingPct.Text = $"{(int)Math.Round(e.NewValue)}%";
            _renderDebounceTimer.Stop();
            _renderDebounceTimer.Start();
        }

        private void OnRightFontScaleChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _isSyncingFontScale || _isSyncingStyleControls) return;
            _isSyncingFontScale = true;
            try
            {
                if (TxtRightFontScalePct != null) TxtRightFontScalePct.Text = $"{(int)Math.Round(e.NewValue)}";
            }
            finally { _isSyncingFontScale = false; }
            _renderDebounceTimer.Stop();
            _renderDebounceTimer.Start();
        }

        private void OnRightFontScaleTextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady || _isSyncingFontScale || _isSyncingStyleControls) return;
            if (double.TryParse(TxtRightFontScalePct?.Text, out double pct) && pct >= 10)
            {
                _isSyncingFontScale = true;
                try
                {
                    if (SldRightFontScale != null) SldRightFontScale.Value = Math.Max(SldRightFontScale.Minimum, Math.Min(SldRightFontScale.Maximum, pct));
                }
                finally { _isSyncingFontScale = false; }
                _renderDebounceTimer.Stop();
                _renderDebounceTimer.Start();
            }
        }

        private void OnRightStretchChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _isSyncingStyleControls) return;
            if (TxtRightStretchPct != null) TxtRightStretchPct.Text = $"{(int)Math.Round(e.NewValue)}%";
            _renderDebounceTimer.Stop();
            _renderDebounceTimer.Start();
        }

        private void OnRightSpacingChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _isSyncingStyleControls) return;
            if (TxtRightSpacingPct != null) TxtRightSpacingPct.Text = $"{(int)Math.Round(e.NewValue)}%";
            _renderDebounceTimer.Stop();
            _renderDebounceTimer.Start();
        }

        private void OnInputChanged(object sender, RoutedEventArgs e)
        {
            if (!_isReady) return;
            _renderDebounceTimer.Stop();
            _renderDebounceTimer.Start();
        }

        private void SyncModelAndRender()
        {
            if (double.TryParse(TxtWidthMm.Text, out double w)) _model.RibbonWidthMm = Math.Max(20, Math.Min(120, w));
            if (double.TryParse(TxtLengthMm.Text, out double l)) _model.RibbonLengthMm = Math.Max(200, Math.Min(1700, l));
            double leftTop = _model.GetEffectiveTopMargin(false);
            double rightTop = _model.GetEffectiveTopMargin(true);
            if (double.TryParse(TxtLeftTopMarginMm.Text, out double lt))
            {
                leftTop = Math.Max(0, lt);
                rightTop = leftTop;
                if (TxtRightTopMarginMm != null && TxtRightTopMarginMm.Text != TxtLeftTopMarginMm.Text)
                {
                    TxtRightTopMarginMm.Text = TxtLeftTopMarginMm.Text;
                }
            }
            if (double.TryParse(TxtBottomMarginMm.Text, out double b)) _model.BottomMarginMm = Math.Max(0, b);

            double maxMarginSum = _model.RibbonLengthMm * 0.75;
            double maxTop = Math.Max(leftTop, rightTop);
            if (maxTop + _model.BottomMarginMm > maxMarginSum && (maxTop + _model.BottomMarginMm) > 0)
            {
                double ratio = maxMarginSum / (maxTop + _model.BottomMarginMm);
                leftTop = Math.Round(leftTop * ratio, 1);
                rightTop = Math.Round(rightTop * ratio, 1);
                _model.BottomMarginMm = Math.Round(_model.BottomMarginMm * ratio, 1);
            }
            _model.LeftTopMarginMm = leftTop;
            _model.RightTopMarginMm = rightTop;
            _model.TopMarginMm = leftTop;

            _model.RightPhrase = TxtRightPhrase.Text;
            _model.LeftSenderMain = TxtLeftMain.Text;
            _model.LeftSenderSub = TxtLeftSub.Text;
            _model.UseTwoColumnSender = ChkTwoColumnSender.IsChecked == true;
            UpdateLeftSubColumnVisibility(_model.UseTwoColumnSender);

            _model.FontFamilyName = CboFontFamily.SelectedItem?.ToString() ?? BarcodePrint.Services.LocalizationService.Instance.DefaultRibbonFontName;
            _model.IsBold = ChkBold.IsChecked == true;
            ApplyStyleControlsToModel();
            _model.UseThermalRibbon = ChkThermalRibbon.IsChecked == true;
            _model.UseCutter = ChkUseCutter.IsChecked == true;
            _model.PairCopies = (TxtPairCopies != null && int.TryParse(TxtPairCopies.Text, out int pc)) ? Math.Max(1, Math.Min(999, pc)) : 1;

            TxtSpecSummary.Text = $"{_model.RibbonWidthMm:0} × {_model.RibbonLengthMm:0} mm";
            RenderPreviews();
            // 마지막 설정값 실시간 자동 저장
            RibbonPresetStore.SaveLastProject(_model);
        }

        private void RenderPreviews()
        {
            // 짧은 리본(예: 200mm)도 흐릿하지 않도록 길이에 맞춰 고해상도 미리보기 배율 동적 계산
            double previewScale = Math.Max(2.2, Math.Min(6.0, 1400.0 / Math.Max(100.0, _model.RibbonLengthMm)));
            using (var leftBmp = RibbonRenderEngine.RenderSingleRibbon(_model, false, previewScale, true))
            using (var rightBmp = RibbonRenderEngine.RenderSingleRibbon(_model, true, previewScale, true))
            {
                ImgLeftPreview.Source = ToBitmapSource(leftBmp);
                ImgRightPreview.Source = ToBitmapSource(rightBmp);
            }
        }

        private async void OnPrintPairClick(object sender, RoutedEventArgs e) => await PrintRibbonsAsync(printLeft: true, printRight: true);
        private async void OnPrintLeftOnlyClick(object sender, RoutedEventArgs e) => await PrintRibbonsAsync(printLeft: true, printRight: false);
        private async void OnPrintRightOnlyClick(object sender, RoutedEventArgs e) => await PrintRibbonsAsync(printLeft: false, printRight: true);

        private async Task PrintRibbonsAsync(bool printLeft, bool printRight)
        {
            string printer = CboPrinters.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(printer))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_e7138cfd"], BarcodePrint.Services.LocalizationService.Instance["TouchMsgSelectPrinterTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!EnsureCanExecuteOrShowPurchase()) return;

            _renderDebounceTimer.Stop();
            SyncModelAndRender();
            int dpi = AddonPrintHelper.GetTargetPrinterDpi(printer);
            double dpmm = dpi / 25.4;

            IsEnabled = false;
            TxtRibbonPrintStatus.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_cbc77b13"];
            TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(217, 119, 6));
            try
            {
                string err = "";
                bool ok = await Task.Run(() =>
                {
                    int pairCopies = Math.Max(1, _model.PairCopies);
                    RibbonPresetStore.SaveLastProject(_model);
                    if (printRight)
                    {
                        using (var bmpR = RibbonRenderEngine.RenderSingleRibbon(_model, true, dpmm, false))
                        {
                            if (!AddonPrintHelper.PrintLabelBitmap(
                                printer, bmpR, _model.RibbonWidthMm, _model.RibbonLengthMm,
                                pairCopies, isContinuous: true, useRibbon: _model.UseThermalRibbon, useCutter: _model.UseCutter,
                                preferTsplDirect: true, out err))
                            {
                                return false;
                            }
                        }
                    }

                    if (printLeft)
                    {
                        using (var bmpL = RibbonRenderEngine.RenderSingleRibbon(_model, false, dpmm, false))
                        {
                            if (!AddonPrintHelper.PrintLabelBitmap(
                                printer, bmpL, _model.RibbonWidthMm, _model.RibbonLengthMm,
                                pairCopies, isContinuous: true, useRibbon: _model.UseThermalRibbon, useCutter: _model.UseCutter,
                                preferTsplDirect: true, out err))
                            {
                                return false;
                            }
                        }
                    }
                    return true;
                });

                if (ok)
                {
                    _licenseService.TryConsumeTicket(AddonModuleType.FlowerRibbon, out _);
                    RefreshLicenseBanner();
                    TxtRibbonPrintStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_32f1dac6"], DateTime.Now);
                    TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105));
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_cf8a979e"], BarcodePrint.Services.LocalizationService.Instance["Loc_d9868d85"], MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    TxtRibbonPrintStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_91f7aedd"], err);
                    TxtRibbonPrintStatus.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                    MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_97edc4d7"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_e876303f"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                IsEnabled = true;
            }
        }

        private static BitmapSource ToBitmapSource(Bitmap bmp)
        {
            if (bmp == null) return null;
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
                return bi;
            }
        }
    }
}
