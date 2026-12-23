using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarcodePrint.Model;
using BarcodePrint.Model.Addons;
using BarcodePrint.Model.Addons.ScanPrint;
using BarcodePrint.Services;
using Microsoft.Win32;

namespace BarcodePrint.WpfView.Addons
{
    public sealed class ScanTemplateOption
    {
        public string DisplayName { get; set; } = "";
        public bool IsCustomLbm { get; set; }
        public string PresetKey { get; set; } = "";
        public string FilePath { get; set; } = "";
        public override string ToString() => DisplayName ?? "";
    }

    internal sealed class ScanPaperPresetOption
    {
        public string DisplayText { get; set; } = "";
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public override string ToString() => DisplayText ?? "";
    }

    public partial class ScanToPrintWindow : Window
    {
        public event Action BackToDashboardRequested;

        private readonly IStoreLicenseService _licenseService = StoreLicenseService.Instance;
        private readonly ScanLookupEngine _lookupEngine = new ScanLookupEngine();
        private readonly ObservableCollection<ScanHistoryItem> _history = new ObservableCollection<ScanHistoryItem>();
        private readonly ScanPrintConfig _config;
        private bool _isInitializing = true;
        private bool _isPrinting = false;
        private string _lastPreviewCode = "";
        private Dictionary<string, string> _lastPreviewRow = null;

        public ScanToPrintWindow()
        {
            InitializeComponent();
            _licenseService.LicenseChanged += OnLicenseChanged;

            _config = ScanPrintConfig.Load();
            GridScanHistory.ItemsSource = _history;

            ApplyConfigToUi();
            LoadPrinters();
            RefreshLicenseBanner();
            LoadSavedExcelIfExists();
            UpdateTodayCounterUi();
            UpdatePreview();

            _isInitializing = false;
            Loaded += (s, e) => FocusScanInputIfLocked();
            TxtScanInput.Loaded += (s, e) => FocusScanInputIfLocked();
        }

        private void OnBackToDashboardClick(object sender, RoutedEventArgs e)
        {
            if (BackToDashboardRequested != null) BackToDashboardRequested.Invoke();
            else Close();
        }

        private Window ResolveOwnerWindow()
        {
            if (this.IsLoaded && this.IsVisible) return this;
            var hostWin = TxtScanInput != null ? Window.GetWindow(TxtScanInput) : null;
            if (hostWin != null && hostWin.IsVisible) return hostWin;
            return Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.IsActive)
                ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible)
                ?? Application.Current?.MainWindow;
        }

        #region License & Header

        private void OnLicenseChanged(object sender, AddonModuleType module)
        {
            if (module == AddonModuleType.ScanToPrint)
            {
                Dispatcher.BeginInvoke(new Action(RefreshLicenseBanner));
            }
        }

        private void RefreshLicenseBanner()
        {
            var state = _licenseService.GetModuleState(AddonModuleType.ScanToPrint);
            TxtLicenseBanner.Text = state.HeaderBannerText;
            BtnUpgradeNow.Visibility = state.IsPurchased ? Visibility.Collapsed : Visibility.Visible;

            if (state.IsPurchased)
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(6, 78, 59));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
                TxtLicenseBanner.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(167, 243, 208));
            }
            else if (state.Status == AddonLicenseStatus.DailyTicketExhausted)
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(120, 53, 15));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11));
                TxtLicenseBanner.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 230, 138));
            }
            else
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(49, 46, 129));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(124, 58, 237));
                TxtLicenseBanner.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(221, 214, 254));
            }
        }

        private void OnUpgradeClick(object sender, RoutedEventArgs e)
        {
            var dlg = new AddonPurchaseDialog(AddonModuleType.ScanToPrint) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
        }

        private bool EnsureCanExecuteOrShowPurchase()
        {
            if (_licenseService.GetModuleState(AddonModuleType.ScanToPrint).CanExecuteAction)
            {
                return true;
            }
            var dlg = new AddonPurchaseDialog(AddonModuleType.ScanToPrint) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
            return _licenseService.GetModuleState(AddonModuleType.ScanToPrint).CanExecuteAction;
        }

        private async void LoadPrinters()
        {
            try
            {
                var printers = await Task.Run(() => AddonPrintHelper.GetAvailablePrinters());
                CboPrinters.ItemsSource = printers;
                string preferred = !string.IsNullOrWhiteSpace(_config.SelectedPrinterName) && printers.Contains(_config.SelectedPrinterName)
                    ? _config.SelectedPrinterName
                    : AddonPrintHelper.ResolvePreferredPrinter(printers);
                if (!string.IsNullOrEmpty(preferred))
                {
                    CboPrinters.SelectedItem = preferred;
                }
            }
            catch { }
        }

        private void OnRefreshPrintersClick(object sender, RoutedEventArgs e)
        {
            LoadPrinters();
            FocusScanInputIfLocked();
        }

        private void OnOpenPrinterSettingsClick(object sender, RoutedEventArgs e)
        {
            string updated = AddonPrintHelper.OpenPrinterSettingsDialog(CboPrinters, CboPrinters.SelectedItem?.ToString());
            if (!string.IsNullOrWhiteSpace(updated))
            {
                _config.SelectedPrinterName = updated;
                _config.Save();
                AddonPrintHelper.SavePreferredPrinter(updated);
            }
            LoadPrinters();
            FocusScanInputIfLocked();
        }

        private void OnPrinterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (CboPrinters.SelectedItem is string p && !string.IsNullOrWhiteSpace(p))
            {
                _config.SelectedPrinterName = p;
                _config.Save();
            }
            FocusScanInputIfLocked();
        }

        private void UpdateTodayCounterUi()
        {
            var loc = LocalizationService.Instance;
            TxtTodayCount.Text = string.Format(loc["ScanPrintStatsTodayFmt"], _config.TodayPrintCount);
        }

        #endregion

        #region Config & Mode UI

        private void ApplyConfigToUi()
        {
            TxtCopies.Text = _config.Copies.ToString();
            TxtHeaderText.Text = _config.HeaderText ?? "";

            foreach (ComboBoxItem item in CboBarcodeType.Items)
            {
                if (string.Equals(item.Tag?.ToString(), _config.BarcodeType, StringComparison.OrdinalIgnoreCase))
                {
                    CboBarcodeType.SelectedItem = item;
                    break;
                }
            }

            PopulatePreviewPaperPresetCombo();
            UpdatePaperAndDetailBadges();
            UpdateModeVisuals();
            PopulateOutputTemplateCombo();
            UpdateAutomationPills();
        }

        private void UpdatePaperAndDetailBadges()
        {
            if (TxtCopyDetailSummary != null)
            {
                string textInfo = _config.ShowHumanReadableText ? $"{_config.BarcodeTextSizePt:0.#}pt" : "OFF";
                TxtCopyDetailSummary.Text = $"📐 {_config.BarcodeWidthPercent}% × {_config.BarcodeHeightPercent}% · {textInfo}  ▸";
            }
        }

        private void PopulatePreviewPaperPresetCombo()
        {
            if (CboPreviewPaperPresets == null) return;
            bool prevInit = _isInitializing;
            _isInitializing = true;
            try
            {
                var options = new List<ScanPaperPresetOption>();
                var presets = _config.PaperPresets ?? new List<ScanPaperPreset>();
                int matchedIdx = -1;

                for (int i = 0; i < presets.Count; i++)
                {
                    var p = presets[i];
                    options.Add(new ScanPaperPresetOption
                    {
                        DisplayText = $"{p.WidthMm:0.#} × {p.HeightMm:0.#} mm",
                        WidthMm = p.WidthMm,
                        HeightMm = p.HeightMm
                    });
                    if (matchedIdx < 0 && Math.Abs(p.WidthMm - _config.PaperWidthMm) < 0.1 && Math.Abs(p.HeightMm - _config.PaperHeightMm) < 0.1)
                    {
                        matchedIdx = i;
                    }
                }

                if (matchedIdx < 0)
                {
                    options.Insert(0, new ScanPaperPresetOption
                    {
                        DisplayText = $"{_config.PaperWidthMm:0.#} × {_config.PaperHeightMm:0.#} mm",
                        WidthMm = _config.PaperWidthMm,
                        HeightMm = _config.PaperHeightMm
                    });
                    matchedIdx = 0;
                }

                CboPreviewPaperPresets.ItemsSource = options;
                CboPreviewPaperPresets.SelectedIndex = matchedIdx;
            }
            finally
            {
                _isInitializing = prevInit;
            }
        }

        private void OnPreviewPaperPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (CboPreviewPaperPresets?.SelectedItem is ScanPaperPresetOption opt)
            {
                _config.PaperWidthMm = opt.WidthMm;
                _config.PaperHeightMm = opt.HeightMm;
                _config.Save();
                UpdatePreview();
            }
            FocusScanInputIfLocked();
        }

        private void OnOpenWizardClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var owner = ResolveOwnerWindow();
                var dlg = new ScanPrintWizardDialog(_config, _lookupEngine);
                if (owner != null && owner.IsVisible)
                {
                    dlg.Owner = owner;
                }
                if (dlg.ShowDialog() == true)
                {
                    UpdateExcelStatusUi();
                    PopulateExcelColumnCombos();
                    ApplyConfigToUi();
                    UpdatePreview();
                    if (dlg.OpenEditorAfterFinish)
                    {
                        OnEditCustomTemplateClick(sender, e);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                SetStatusToast(ex.Message, isError: true);
            }
            FocusScanInputIfLocked();
        }

        private void UpdateModeVisuals()
        {
            bool isExcel = _config.Mode == ScanPrintMode.ExcelLookup;
            BtnModeCopy.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(isExcel ? (byte)30 : (byte)124, isExcel ? (byte)41 : (byte)58, isExcel ? (byte)59 : (byte)237));
            BtnModeCopy.Foreground = new SolidColorBrush(isExcel ? System.Windows.Media.Color.FromRgb(148, 163, 184) : Colors.White);

            BtnModeExcel.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(isExcel ? (byte)124 : (byte)30, isExcel ? (byte)58 : (byte)41, isExcel ? (byte)237 : (byte)59));
            BtnModeExcel.Foreground = new SolidColorBrush(isExcel ? Colors.White : System.Windows.Media.Color.FromRgb(148, 163, 184));

            if (CardCopySettings != null) CardCopySettings.Visibility = isExcel ? Visibility.Collapsed : Visibility.Visible;
            if (CardExcelLookup != null) CardExcelLookup.Visibility = isExcel ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateAutomationPills()
        {
            var loc = LocalizationService.Instance;
            bool autoPrint = _config.AutoPrintOnScan;
            ReadyStatusPill.Background = new SolidColorBrush(autoPrint ? System.Windows.Media.Color.FromRgb(6, 78, 59) : System.Windows.Media.Color.FromRgb(30, 41, 59));
            ReadyStatusPill.BorderBrush = new SolidColorBrush(autoPrint ? System.Windows.Media.Color.FromRgb(16, 185, 129) : System.Windows.Media.Color.FromRgb(71, 85, 105));
            ReadyDot.Fill = new SolidColorBrush(autoPrint ? System.Windows.Media.Color.FromRgb(52, 211, 153) : System.Windows.Media.Color.FromRgb(148, 163, 184));
            TxtReadyBadge.Text = autoPrint ? loc["ScanPrintReadyBadge"] : loc["ScanPrintPausedBadge"];
            TxtReadyBadge.Foreground = new SolidColorBrush(autoPrint ? System.Windows.Media.Color.FromRgb(167, 243, 208) : System.Windows.Media.Color.FromRgb(203, 213, 225));

            FocusLockPill.Visibility = _config.AutoFocusLock ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var owner = ResolveOwnerWindow();
                var dlg = new ScanPrintSettingsDialog(_config, _lookupEngine.Headers, OnSettingsLiveChanged);
                if (owner != null && owner.IsVisible)
                {
                    dlg.Owner = owner;
                }
                dlg.ShowDialog();
                OnSettingsLiveChanged();
            }
            catch (Exception ex)
            {
                SetStatusToast(ex.Message, isError: true);
            }
            FocusScanInputIfLocked();
        }

        private void OnSettingsLiveChanged()
        {
            PopulatePreviewPaperPresetCombo();
            UpdatePaperAndDetailBadges();
            UpdateAutomationPills();
            UpdatePreview();
        }

        private void OnSelectCopyModeClick(object sender, RoutedEventArgs e)
        {
            _config.Mode = ScanPrintMode.CopyBarcode;
            _config.Save();
            UpdateModeVisuals();
            UpdatePreview();
            FocusScanInputIfLocked();
        }

        private void OnSelectExcelModeClick(object sender, RoutedEventArgs e)
        {
            _config.Mode = ScanPrintMode.ExcelLookup;
            _config.Save();
            UpdateModeVisuals();
            UpdatePreview();
            FocusScanInputIfLocked();
        }

        private void OnDecreaseCopiesClick(object sender, RoutedEventArgs e)
        {
            _config.Copies = Math.Max(1, _config.Copies - 1);
            TxtCopies.Text = _config.Copies.ToString();
            _config.Save();
            FocusScanInputIfLocked();
        }

        private void OnIncreaseCopiesClick(object sender, RoutedEventArgs e)
        {
            _config.Copies = Math.Min(999, _config.Copies + 1);
            TxtCopies.Text = _config.Copies.ToString();
            _config.Save();
            FocusScanInputIfLocked();
        }

        private void OnSettingTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (int.TryParse(TxtCopies?.Text, out int c) && c >= 1 && c <= 999) _config.Copies = c;
            _config.HeaderText = TxtHeaderText?.Text ?? "";
            _config.Save();
            UpdatePreview();
        }

        private void OnSettingSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (CboBarcodeType?.SelectedItem is ComboBoxItem item && item.Tag != null)
            {
                _config.BarcodeType = item.Tag.ToString();
                _config.Save();
                UpdatePreview();
            }
            FocusScanInputIfLocked();
        }

        #endregion

        #region Excel Lookup

        private void LoadSavedExcelIfExists()
        {
            if (!string.IsNullOrWhiteSpace(_config.ExcelFilePath) && File.Exists(_config.ExcelFilePath))
            {
                LoadExcelFileInternal(_config.ExcelFilePath, savePath: false);
            }
        }

        private void OnLoadExcelClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Excel / CSV (*.xlsx;*.xlsm;*.csv)|*.xlsx;*.xlsm;*.csv|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(ResolveOwnerWindow()) == true)
            {
                LoadExcelFileInternal(dlg.FileName, savePath: true);
            }
            FocusScanInputIfLocked();
        }

        private void OnClearExcelClick(object sender, RoutedEventArgs e)
        {
            _lookupEngine.ClearFile();
            _config.ExcelFilePath = "";
            _config.Save();
            TxtExcelStatus.Text = LocalizationService.Instance["ScanPrintNoExcel"];
            BtnClearExcel.Visibility = Visibility.Collapsed;
            PopulateExcelColumnCombos();
            UpdatePreview();
            FocusScanInputIfLocked();
        }

        private void UpdateExcelStatusUi()
        {
            var loc = LocalizationService.Instance;
            if (_lookupEngine.IsLoaded && !string.IsNullOrWhiteSpace(_config.ExcelFilePath))
            {
                string fileName = Path.GetFileName(_config.ExcelFilePath);
                TxtExcelStatus.Text = string.Format(loc["ScanPrintExcelLoadedRowsFmt"], fileName, _lookupEngine.RowCount);
                BtnClearExcel.Visibility = Visibility.Visible;
            }
            else
            {
                TxtExcelStatus.Text = loc["ScanPrintNoExcel"];
                BtnClearExcel.Visibility = Visibility.Collapsed;
            }
        }

        private void LoadExcelFileInternal(string filePath, bool savePath)
        {
            var loc = LocalizationService.Instance;
            if (!_lookupEngine.LoadFile(filePath, out string err))
            {
                SetStatusToast(string.Format(loc["ScanPrintStatusFailedFmt"], Path.GetFileName(filePath), err), isError: true);
                return;
            }

            if (savePath)
            {
                _config.ExcelFilePath = filePath;
            }

            AutoPickDefaultColumns();
            PopulateExcelColumnCombos();
            _lookupEngine.RebuildIndex(_config.MatchColumnName);
            _config.Save();

            string fileName = Path.GetFileName(filePath);
            UpdateExcelStatusUi();
            SetStatusToast(string.Format(loc["ScanPrintStatusExcelLoadedFmt"], fileName, _lookupEngine.RowCount), isSuccess: true);
            UpdatePreview();
        }

        private void AutoPickDefaultColumns()
        {
            ScanLookupEngine.AutoPickColumns(_config, _lookupEngine.Headers);
        }

        private void PopulateExcelColumnCombos()
        {
            bool prevInit = _isInitializing;
            _isInitializing = true;
            try
            {
                var headers = _lookupEngine.Headers.ToList();
                CboMatchColumn.ItemsSource = headers;
                CboMatchColumn.SelectedItem = headers.Contains(_config.MatchColumnName) ? _config.MatchColumnName : headers.FirstOrDefault();
            }
            finally
            {
                _isInitializing = prevInit;
            }
        }

        private void OnExcelMappingChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            string v = CboMatchColumn.SelectedItem as string;
            _config.MatchColumnName = string.IsNullOrWhiteSpace(v) ? "" : v;
            _lookupEngine.RebuildIndex(_config.MatchColumnName);
            _config.Save();
            UpdatePreview();
            FocusScanInputIfLocked();
        }

        public static List<ScanTemplateOption> BuildTemplateOptions(ScanPrintConfig cfg)
        {
            var loc = LocalizationService.Instance;
            var list = new List<ScanTemplateOption>
            {
                new ScanTemplateOption { DisplayName = loc["ScanPrintSampleStandard"], IsCustomLbm = false, PresetKey = "Standard" },
                new ScanTemplateOption { DisplayName = loc["ScanPrintSampleCompact"], IsCustomLbm = false, PresetKey = "Compact" },
                new ScanTemplateOption { DisplayName = loc["ScanPrintSampleQr"], IsCustomLbm = false, PresetKey = "QrDetail" }
            };

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void TryAddLbm(string path)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
                if (!seen.Add(path.Trim())) return;
                list.Add(new ScanTemplateOption
                {
                    DisplayName = string.Format(loc["ScanPrintMyTemplateFmt"], Path.GetFileNameWithoutExtension(path)),
                    IsCustomLbm = true,
                    FilePath = path.Trim()
                });
            }

            if (cfg != null)
            {
                TryAddLbm(cfg.CustomLbmTemplatePath);
                if (cfg.SavedLbmTemplatePaths != null)
                {
                    foreach (var p in cfg.SavedLbmTemplatePaths) TryAddLbm(p);
                }
            }

            try
            {
                string tplDir = Path.GetDirectoryName(ScanPrintConfig.DefaultCustomTemplatePath);
                if (!string.IsNullOrEmpty(tplDir) && Directory.Exists(tplDir))
                {
                    foreach (var f in Directory.GetFiles(tplDir, "*.lbm").OrderByDescending(File.GetLastWriteTime))
                    {
                        TryAddLbm(f);
                    }
                }
            }
            catch { }

            try
            {
                string recentDir = AppDataPathHelper.RecentWorksDirectory;
                if (!string.IsNullOrEmpty(recentDir) && Directory.Exists(recentDir))
                {
                    foreach (var f in Directory.GetFiles(recentDir, "*.lbm").OrderByDescending(File.GetLastWriteTime).Take(5))
                    {
                        TryAddLbm(f);
                    }
                }
            }
            catch { }

            return list;
        }

        private void PopulateOutputTemplateCombo()
        {
            if (CboOutputTemplate == null) return;
            if (_config.UseCustomLbmTemplate && (string.IsNullOrWhiteSpace(_config.CustomLbmTemplatePath) || !File.Exists(_config.CustomLbmTemplatePath)))
            {
                _config.UseCustomLbmTemplate = false;
            }

            bool prevInit = _isInitializing;
            _isInitializing = true;
            try
            {
                var options = BuildTemplateOptions(_config);
                CboOutputTemplate.ItemsSource = options;
                int idx = options.FindIndex(o =>
                    _config.UseCustomLbmTemplate
                        ? (o.IsCustomLbm && string.Equals(o.FilePath, _config.CustomLbmTemplatePath, StringComparison.OrdinalIgnoreCase))
                        : (!o.IsCustomLbm && string.Equals(o.PresetKey, _config.LookupLayoutPreset, StringComparison.OrdinalIgnoreCase)));
                CboOutputTemplate.SelectedIndex = idx >= 0 ? idx : 0;
            }
            finally
            {
                _isInitializing = prevInit;
            }
        }

        private void OnOutputTemplateSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (CboOutputTemplate?.SelectedItem is ScanTemplateOption opt)
            {
                if (opt.IsCustomLbm)
                {
                    _config.UseCustomLbmTemplate = true;
                    _config.CustomLbmTemplatePath = opt.FilePath;
                    try
                    {
                        var model = new TemplateService().ImportTemplateModel(opt.FilePath, out _);
                        if (model != null && model.WidthMm > 0 && model.HeightMm > 0)
                        {
                            _config.PaperWidthMm = model.WidthMm;
                            _config.PaperHeightMm = model.HeightMm;
                            PopulatePreviewPaperPresetCombo();
                        }
                    }
                    catch { }
                }
                else
                {
                    _config.UseCustomLbmTemplate = false;
                    _config.LookupLayoutPreset = opt.PresetKey;
                }
                _config.Save();
                UpdatePreview();
            }
            FocusScanInputIfLocked();
        }

        private void OnImportLbmTemplateClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new OpenFileDialog
                {
                    Filter = "LabelMaster Template (*.lbm)|*.lbm|All Files (*.*)|*.*"
                };
                if (dlg.ShowDialog(ResolveOwnerWindow()) == true)
                {
                    RegisterSavedLbmPath(dlg.FileName);
                    _config.CustomLbmTemplatePath = dlg.FileName;
                    _config.UseCustomLbmTemplate = true;

                    var model = new TemplateService().ImportTemplateModel(dlg.FileName, out _);
                    if (model != null && model.WidthMm > 0 && model.HeightMm > 0)
                    {
                        _config.PaperWidthMm = model.WidthMm;
                        _config.PaperHeightMm = model.HeightMm;
                    }
                    _config.Save();
                    PopulatePreviewPaperPresetCombo();
                    PopulateOutputTemplateCombo();
                    UpdatePreview();
                }
            }
            catch (Exception ex)
            {
                SetStatusToast(ex.Message, isError: true);
            }
            FocusScanInputIfLocked();
        }

        private void RegisterSavedLbmPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (_config.SavedLbmTemplatePaths == null) _config.SavedLbmTemplatePaths = new List<string>();
            if (!_config.SavedLbmTemplatePaths.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)))
            {
                _config.SavedLbmTemplatePaths.Insert(0, path);
            }
        }

        private void OnEditCustomTemplateClick(object sender, RoutedEventArgs e)
        {
            try
            {
                string lbmPath;
                if (_config.UseCustomLbmTemplate &&
                    !string.IsNullOrWhiteSpace(_config.CustomLbmTemplatePath) &&
                    File.Exists(_config.CustomLbmTemplatePath))
                {
                    lbmPath = _config.CustomLbmTemplatePath;
                }
                else
                {
                    lbmPath = ScanPrintConfig.DefaultCustomTemplatePath;
                    // 샘플에서 새로 편집을 시작할 때는 현재 로드된 엑셀 열이 자동 연결되도록 스타터 템플릿을 새로 생성
                    ScanLabelRenderEngine.CreateStarterLbmTemplate(_config, _lookupEngine.Headers, lbmPath);
                }

                var owner = ResolveOwnerWindow();
                var editor = new WpfMainWindow
                {
                    TouchPadEditTargetLbmPath = lbmPath
                };
                if (owner != null && owner.IsVisible)
                {
                    editor.Owner = owner;
                }
                editor.Loaded += (s, ev) => editor.LoadTemplateFileForScanPrint(lbmPath, _config.ExcelFilePath);
                editor.ShowDialog();

                if (File.Exists(lbmPath))
                {
                    var svc = new TemplateService();
                    var model = svc.ImportTemplateModel(lbmPath, out _);
                    if (model != null && model.WidthMm > 0 && model.HeightMm > 0)
                    {
                        _config.PaperWidthMm = model.WidthMm;
                        _config.PaperHeightMm = model.HeightMm;
                        PopulatePreviewPaperPresetCombo();
                        UpdatePaperAndDetailBadges();
                    }
                    RegisterSavedLbmPath(lbmPath);
                    _config.CustomLbmTemplatePath = lbmPath;
                    _config.UseCustomLbmTemplate = true;
                    _config.Save();
                }

                PopulateOutputTemplateCombo();
                UpdatePreview();
            }
            catch (Exception ex)
            {
                SetStatusToast(ex.Message, isError: true);
                MessageBox.Show(ex.Message, LocalizationService.Instance["ScanPrintHeaderTitle"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
            FocusScanInputIfLocked();
        }

        #endregion

        #region Scan Input, Focus Lock & Printing

        private void OnStudioRootPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_config.AutoFocusLock) return;
            DependencyObject src = e.OriginalSource as DependencyObject;
            while (src != null)
            {
                if (src is TextBox || src is ComboBox || src is DataGrid)
                {
                    return;
                }
                src = VisualTreeHelper.GetParent(src);
            }
            FocusScanInputIfLocked();
        }

        private void FocusScanInputIfLocked()
        {
            if (!_config.AutoFocusLock || TxtScanInput == null) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (!TxtScanInput.IsVisible) return;
                    IInputElement focused = Keyboard.FocusedElement;
                    if (focused is TextBox tb && tb != TxtScanInput) return;
                    if (focused is ComboBox) return;
                    TxtScanInput.Focus();
                    TxtScanInput.SelectAll();
                }
                catch { }
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void OnScanInputTextChanged(object sender, TextChangedEventArgs e)
        {
            if (TxtScanPlaceholder != null)
            {
                TxtScanPlaceholder.Visibility = string.IsNullOrEmpty(TxtScanInput.Text) ? Visibility.Visible : Visibility.Collapsed;
            }
            if (!string.IsNullOrWhiteSpace(TxtScanInput.Text))
            {
                _lastPreviewCode = TxtScanInput.Text.Trim();
                UpdatePreview();
            }
        }

        private void OnScanInputPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Return)
            {
                e.Handled = true;
                string raw = TxtScanInput.Text?.Trim() ?? "";
                TxtScanInput.Clear();
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    ProcessScannedCode(raw, fromAutoScan: true);
                }
            }
        }

        private void OnPrintNowClick(object sender, RoutedEventArgs e)
        {
            string code = TxtScanInput.Text?.Trim();
            if (string.IsNullOrWhiteSpace(code))
            {
                code = _lastPreviewCode;
            }
            else
            {
                TxtScanInput.Clear();
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                code = "2000000000015";
            }

            ProcessScannedCode(code, fromAutoScan: false);
            FocusScanInputIfLocked();
        }

        private void ProcessScannedCode(string rawCode, bool fromAutoScan)
        {
            if (_isPrinting) return;
            var loc = LocalizationService.Instance;
            string code = ScanLookupEngine.NormalizeCode(rawCode);
            if (string.IsNullOrWhiteSpace(code)) return;

            _lastPreviewCode = code;

            // Excel lookup if in Excel mode
            Dictionary<string, string> matchedRow = null;
            if (_config.Mode == ScanPrintMode.ExcelLookup)
            {
                matchedRow = _lookupEngine.Lookup(code);
                if (matchedRow == null && !_config.FallbackCopyWhenNotFound)
                {
                    _lastPreviewRow = null;
                    UpdatePreview();
                    AddHistoryItem(code, "-", 0, loc["ScanPrintStatusNotFoundFmt"].Replace("{0}", code), false, false, null);
                    SetStatusToast(string.Format(loc["ScanPrintStatusNotFoundFmt"], code), isWarning: true);
                    PlayFeedbackSound(success: false);
                    return;
                }
            }

            _lastPreviewRow = matchedRow;
            UpdatePreview();

            if (fromAutoScan && !_config.AutoPrintOnScan)
            {
                return;
            }

            // Duplicate check
            bool isDup = _lookupEngine.IsDuplicate(code);
            if (isDup && _config.WarnOnDuplicate)
            {
                PlayFeedbackSound(success: false);
                var ans = MessageBox.Show(
                    ResolveOwnerWindow(),
                    string.Format(loc["ScanPrintStatusDupQuestionFmt"], code),
                    loc["ScanPrintHeaderTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (ans != MessageBoxResult.Yes)
                {
                    AddHistoryItem(code, ResolveDisplayTitle(code, matchedRow), 0, "SKIP (DUP)", false, true, matchedRow);
                    SetStatusToast(string.Format(loc["ScanPrintStatusDuplicateFmt"], code), isWarning: true);
                    FocusScanInputIfLocked();
                    return;
                }
            }

            ExecutePrintForCode(code, matchedRow, isDup);
        }

        private void ExecutePrintForCode(string code, Dictionary<string, string> row, bool isDup)
        {
            if (!EnsureCanExecuteOrShowPurchase())
            {
                FocusScanInputIfLocked();
                return;
            }

            var loc = LocalizationService.Instance;
            string printer = CboPrinters.SelectedItem?.ToString();
            int copies = Math.Max(1, _config.Copies);
            string displayTitle = ResolveDisplayTitle(code, row);

            _isPrinting = true;
            try
            {
                int dpi = AddonPrintHelper.GetTargetPrinterDpi(printer);
                using (Bitmap bmp = (_config.Mode == ScanPrintMode.ExcelLookup && (row != null || _config.UseCustomLbmTemplate))
                    ? ScanLabelRenderEngine.RenderLookupLabel(code, row, _lookupEngine.Headers, _config, dpi)
                    : ScanLabelRenderEngine.RenderCopyLabel(code, _config, dpi))
                {
                    bool ok = AddonPrintHelper.PrintLabelBitmap(
                        printer,
                        bmp,
                        _config.PaperWidthMm,
                        _config.PaperHeightMm,
                        copies,
                        isContinuous: false,
                        useRibbon: null,
                        useCutter: null,
                        preferTsplDirect: true,
                        out string err);

                    if (ok)
                    {
                        _licenseService.TryConsumeTicket(AddonModuleType.ScanToPrint, out _);
                        RefreshLicenseBanner();
                        _lookupEngine.MarkPrinted(code);
                        _config.TodayPrintCount += copies;
                        _config.Save();
                        UpdateTodayCounterUi();

                        string msg = string.Format(loc["ScanPrintStatusPrintedFmt"], code, copies);
                        AddHistoryItem(code, displayTitle, copies, "OK", true, isDup, row);
                        SetStatusToast(msg, isSuccess: true);
                        PlayFeedbackSound(success: true);
                    }
                    else
                    {
                        string msg = string.Format(loc["ScanPrintStatusFailedFmt"], code, err);
                        AddHistoryItem(code, displayTitle, copies, "ERR", false, isDup, row);
                        SetStatusToast(msg, isError: true);
                        PlayFeedbackSound(success: false);
                        TroubleshootingGuideWindow.ShowPrintErrorWithGuidePrompt(err, ResolveOwnerWindow());
                    }
                }
            }
            catch (Exception ex)
            {
                SetStatusToast(string.Format(loc["ScanPrintStatusFailedFmt"], code, ex.Message), isError: true);
                PlayFeedbackSound(success: false);
                TroubleshootingGuideWindow.ShowPrintErrorWithGuidePrompt(ex.Message, ResolveOwnerWindow());
            }
            finally
            {
                _isPrinting = false;
                FocusScanInputIfLocked();
            }
        }

        private string ResolveDisplayTitle(string code, Dictionary<string, string> row)
        {
            if (row != null && !string.IsNullOrWhiteSpace(_config.TitleColumnName) &&
                row.TryGetValue(_config.TitleColumnName, out string t) && !string.IsNullOrWhiteSpace(t))
            {
                return t;
            }
            return !string.IsNullOrWhiteSpace(_config.HeaderText) ? _config.HeaderText : code;
        }

        private void AddHistoryItem(string code, string title, int copies, string status, bool isSuccess, bool isDup, Dictionary<string, string> row)
        {
            _history.Insert(0, new ScanHistoryItem
            {
                TimeText = DateTime.Now.ToString("HH:mm:ss"),
                ScannedCode = code,
                MatchedTitle = title,
                Copies = copies,
                StatusText = status,
                IsSuccess = isSuccess,
                IsDuplicate = isDup,
                RowData = row
            });
            while (_history.Count > 500)
            {
                _history.RemoveAt(_history.Count - 1);
            }
        }

        private void OnReprintRowClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is ScanHistoryItem item)
            {
                _lastPreviewCode = item.ScannedCode;
                _lastPreviewRow = item.RowData ?? (_config.Mode == ScanPrintMode.ExcelLookup ? _lookupEngine.Lookup(item.ScannedCode) : null);
                UpdatePreview();
                ExecutePrintForCode(item.ScannedCode, _lastPreviewRow, false);
            }
        }

        private void OnExportHistoryClick(object sender, RoutedEventArgs e)
        {
            if (_history.Count == 0) return;
            var dlg = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx",
                FileName = $"ScanPrintHistory_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
            };
            if (dlg.ShowDialog(ResolveOwnerWindow()) == true)
            {
                if (ScanLookupEngine.ExportHistoryToExcel(dlg.FileName, _history, out string err))
                {
                    SetStatusToast(string.Format(LocalizationService.Instance["ScanPrintStatusExportedFmt"], Path.GetFileName(dlg.FileName)), isSuccess: true);
                }
                else
                {
                    SetStatusToast(err, isError: true);
                }
            }
            FocusScanInputIfLocked();
        }

        private void OnClearHistoryClick(object sender, RoutedEventArgs e)
        {
            _history.Clear();
            _lookupEngine.ClearDuplicateTracker();
            FocusScanInputIfLocked();
        }

        private void PlayFeedbackSound(bool success)
        {
            if (_config.PlaySound)
            {
                try
                {
                    if (success) SystemSounds.Beep.Play();
                    else SystemSounds.Hand.Play();
                }
                catch { }
            }
        }

        private void SetStatusToast(string text, bool isSuccess = false, bool isWarning = false, bool isError = false)
        {
            TxtStatusToast.Text = text ?? "";
            if (isError) TxtStatusToast.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 113, 113));
            else if (isWarning) TxtStatusToast.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
            else if (isSuccess) TxtStatusToast.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153));
            else TxtStatusToast.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
        }

        #endregion

        #region Preview Rendering

        private void UpdatePreview()
        {
            if (TxtPreviewBarcodeBadge != null)
            {
                TxtPreviewBarcodeBadge.Text = (_config.Mode == ScanPrintMode.ExcelLookup && _config.UseCustomLbmTemplate && !string.IsNullOrWhiteSpace(_config.CustomLbmTemplatePath))
                    ? Path.GetFileNameWithoutExtension(_config.CustomLbmTemplatePath)
                    : _config.BarcodeType;
            }

            string code = !string.IsNullOrWhiteSpace(_lastPreviewCode) ? _lastPreviewCode : "2000000000015";
            Dictionary<string, string> row = null;
            if (_config.Mode == ScanPrintMode.ExcelLookup)
            {
                row = _lastPreviewRow ?? _lookupEngine.Lookup(code) ?? _lookupEngine.GetFirstSampleRow();
                if (row != null && !string.IsNullOrWhiteSpace(_config.MatchColumnName) &&
                    row.TryGetValue(_config.MatchColumnName, out string matchVal) && !string.IsNullOrWhiteSpace(matchVal) &&
                    _lastPreviewRow == null && string.IsNullOrWhiteSpace(_lastPreviewCode))
                {
                    code = matchVal;
                }
            }

            try
            {
                using (Bitmap bmp = (_config.Mode == ScanPrintMode.ExcelLookup && (row != null || _config.UseCustomLbmTemplate))
                    ? ScanLabelRenderEngine.RenderLookupLabel(code, row, _lookupEngine.Headers, _config, 203)
                    : ScanLabelRenderEngine.RenderCopyLabel(code, _config, 203))
                {
                    ImgLabelPreview.Source = ToBitmapSource(bmp);
                    TxtEmptyPreview.Visibility = Visibility.Collapsed;
                }
            }
            catch
            {
                ImgLabelPreview.Source = null;
                TxtEmptyPreview.Visibility = Visibility.Visible;
            }
        }

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private static BitmapSource ToBitmapSource(Bitmap bmp)
        {
            if (bmp == null) return null;
            IntPtr hBitmap = bmp.GetHbitmap();
            try
            {
                return Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }

        #endregion
    }
}
