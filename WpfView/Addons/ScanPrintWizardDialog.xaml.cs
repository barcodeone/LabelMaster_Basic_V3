using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BarcodePrint.Model.Addons.ScanPrint;
using BarcodePrint.Services;
using Microsoft.Win32;

namespace BarcodePrint.WpfView.Addons
{
    public partial class ScanPrintWizardDialog : Window
    {
        private readonly ScanPrintConfig _config;
        private readonly ScanLookupEngine _lookupEngine;
        private int _step = 1;
        private bool _isExcelMode;
        private bool _isInitializing = true;

        public bool OpenEditorAfterFinish { get; private set; } = false;

        public ScanPrintWizardDialog(ScanPrintConfig config, ScanLookupEngine lookupEngine)
        {
            InitializeComponent();
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _lookupEngine = lookupEngine ?? throw new ArgumentNullException(nameof(lookupEngine));
            _isExcelMode = _config.Mode == ScanPrintMode.ExcelLookup;

            InitControls();
            _isInitializing = false;
            RenderStep();
        }

        private void InitControls()
        {
            var loc = LocalizationService.Instance;
            TxtWizCopies.Text = _config.Copies.ToString();
            TxtWizBarcodeW.Text = _config.BarcodeWidthPercent.ToString();
            TxtWizBarcodeH.Text = _config.BarcodeHeightPercent.ToString();
            TxtWizHeaderText.Text = _config.HeaderText ?? "";

            foreach (ComboBoxItem item in CboWizBarcodeType.Items)
            {
                if (string.Equals(item.Tag?.ToString(), _config.BarcodeType, StringComparison.OrdinalIgnoreCase))
                {
                    CboWizBarcodeType.SelectedItem = item;
                    break;
                }
            }
            if (CboWizBarcodeType.SelectedIndex < 0) CboWizBarcodeType.SelectedIndex = 0;

            CboWizPaperPreset.ItemsSource = (_config.PaperPresets ?? new List<ScanPaperPreset>())
                .Select(p => string.IsNullOrWhiteSpace(p.Name) ? $"{p.WidthMm:0.#}×{p.HeightMm:0.#}" : p.Name)
                .ToList();
            int pIdx = (_config.PaperPresets ?? new List<ScanPaperPreset>()).FindIndex(p =>
                Math.Abs(p.WidthMm - _config.PaperWidthMm) < 0.1 && Math.Abs(p.HeightMm - _config.PaperHeightMm) < 0.1);
            CboWizPaperPreset.SelectedIndex = pIdx >= 0 ? pIdx : 0;

            ChkWizAutoPrint.IsChecked = _config.AutoPrintOnScan;
            ChkWizAutoFocus.IsChecked = _config.AutoFocusLock;
            ChkWizDupWarn.IsChecked = _config.WarnOnDuplicate;

            UpdateModeButtons();
            RefreshExcelUi();
            PopulateWizTemplateCombo();
        }

        private void UpdateModeButtons()
        {
            BtnWizModeCopy.Background = new SolidColorBrush(_isExcelMode ? Color.FromRgb(30, 41, 59) : Color.FromRgb(124, 58, 237));
            BtnWizModeCopy.BorderBrush = new SolidColorBrush(_isExcelMode ? Color.FromRgb(51, 65, 85) : Color.FromRgb(167, 139, 250));
            BtnWizModeExcel.Background = new SolidColorBrush(_isExcelMode ? Color.FromRgb(124, 58, 237) : Color.FromRgb(30, 41, 59));
            BtnWizModeExcel.BorderBrush = new SolidColorBrush(_isExcelMode ? Color.FromRgb(167, 139, 250) : Color.FromRgb(51, 65, 85));
        }

        private void RefreshExcelUi()
        {
            var loc = LocalizationService.Instance;
            if (_lookupEngine.IsLoaded && !string.IsNullOrWhiteSpace(_config.ExcelFilePath))
            {
                TxtWizExcelStatus.Text = string.Format(loc["ScanPrintExcelLoadedRowsFmt"], Path.GetFileName(_config.ExcelFilePath), _lookupEngine.RowCount);
            }
            else
            {
                TxtWizExcelStatus.Text = loc["ScanPrintNoExcel"];
            }

            var headers = _lookupEngine.Headers.ToList();
            string noneLabel = loc["ScanPrintColumnNone"];
            var withNone = new List<string> { noneLabel };
            withNone.AddRange(headers);

            CboWizMatchCol.ItemsSource = headers;
            CboWizMatchCol.SelectedItem = headers.Contains(_config.MatchColumnName) ? _config.MatchColumnName : headers.FirstOrDefault();

            CboWizTitleCol.ItemsSource = withNone;
            CboWizTitleCol.SelectedItem = headers.Contains(_config.TitleColumnName) ? _config.TitleColumnName : noneLabel;
        }

        private void PopulateWizTemplateCombo()
        {
            var options = ScanToPrintWindow.BuildTemplateOptions(_config);
            CboWizTemplate.ItemsSource = options;
            int idx = options.FindIndex(o =>
                _config.UseCustomLbmTemplate
                    ? (o.IsCustomLbm && string.Equals(o.FilePath, _config.CustomLbmTemplatePath, StringComparison.OrdinalIgnoreCase))
                    : (!o.IsCustomLbm && string.Equals(o.PresetKey, _config.LookupLayoutPreset, StringComparison.OrdinalIgnoreCase)));
            CboWizTemplate.SelectedIndex = idx >= 0 ? idx : 0;
        }

        private void RenderStep()
        {
            PanelStep1.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
            PanelStep2.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
            PanelStep3.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;

            PanelStep2Copy.Visibility = _isExcelMode ? Visibility.Collapsed : Visibility.Visible;
            PanelStep2Excel.Visibility = _isExcelMode ? Visibility.Visible : Visibility.Collapsed;
            PanelStep3Template.Visibility = _isExcelMode ? Visibility.Visible : Visibility.Collapsed;

            BtnWizPrev.Visibility = _step > 1 ? Visibility.Visible : Visibility.Collapsed;
            BtnWizNext.Visibility = _step < 3 ? Visibility.Visible : Visibility.Collapsed;
            BtnWizFinish.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;

            void PaintBadge(Border bdr, TextBlock tb, bool active)
            {
                bdr.Background = new SolidColorBrush(active ? Color.FromRgb(124, 58, 237) : Color.FromRgb(30, 41, 59));
                tb.Foreground = new SolidColorBrush(active ? Colors.White : Color.FromRgb(148, 163, 184));
                tb.FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
            }
            PaintBadge(StepBadge1, TxtStep1, _step == 1);
            PaintBadge(StepBadge2, TxtStep2, _step == 2);
            PaintBadge(StepBadge3, TxtStep3, _step == 3);
        }

        private void OnWizSelectCopyClick(object sender, RoutedEventArgs e)
        {
            _isExcelMode = false;
            UpdateModeButtons();
        }

        private void OnWizSelectExcelClick(object sender, RoutedEventArgs e)
        {
            _isExcelMode = true;
            UpdateModeButtons();
        }

        private void OnWizPaperPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            int idx = CboWizPaperPreset.SelectedIndex;
            if (_config.PaperPresets != null && idx >= 0 && idx < _config.PaperPresets.Count)
            {
                _config.PaperWidthMm = _config.PaperPresets[idx].WidthMm;
                _config.PaperHeightMm = _config.PaperPresets[idx].HeightMm;
            }
        }

        private void OnWizDecreaseCopies(object sender, RoutedEventArgs e)
        {
            int c = int.TryParse(TxtWizCopies.Text, out int v) ? v : 1;
            TxtWizCopies.Text = Math.Max(1, c - 1).ToString();
        }

        private void OnWizIncreaseCopies(object sender, RoutedEventArgs e)
        {
            int c = int.TryParse(TxtWizCopies.Text, out int v) ? v : 1;
            TxtWizCopies.Text = Math.Min(999, c + 1).ToString();
        }

        private void OnWizLoadExcelClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Excel / CSV (*.xlsx;*.xlsm;*.csv)|*.xlsx;*.xlsm;*.csv|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == true)
            {
                if (_lookupEngine.LoadFile(dlg.FileName, out string err))
                {
                    _config.ExcelFilePath = dlg.FileName;
                    _config.MatchColumnName = "";
                    _config.TitleColumnName = "";
                    _config.SubColumnName = "";
                    _config.PriceColumnName = "";
                    ScanLookupEngine.AutoPickColumns(_config, _lookupEngine.Headers);
                    _lookupEngine.RebuildIndex(_config.MatchColumnName);
                    RefreshExcelUi();
                }
                else
                {
                    MessageBox.Show(this, err, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnWizImportLbmClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "LabelMaster Template (*.lbm)|*.lbm|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == true)
            {
                if (_config.SavedLbmTemplatePaths == null) _config.SavedLbmTemplatePaths = new List<string>();
                if (!_config.SavedLbmTemplatePaths.Any(p => string.Equals(p, dlg.FileName, StringComparison.OrdinalIgnoreCase)))
                {
                    _config.SavedLbmTemplatePaths.Insert(0, dlg.FileName);
                }
                _config.UseCustomLbmTemplate = true;
                _config.CustomLbmTemplatePath = dlg.FileName;
                PopulateWizTemplateCombo();
            }
        }

        private void OnWizPrevClick(object sender, RoutedEventArgs e)
        {
            if (_step > 1)
            {
                _step--;
                RenderStep();
            }
        }

        private void OnWizNextClick(object sender, RoutedEventArgs e)
        {
            if (_step < 3)
            {
                _step++;
                RenderStep();
            }
        }

        private void OnWizCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void OnWizFinishClick(object sender, RoutedEventArgs e)
        {
            _config.Mode = _isExcelMode ? ScanPrintMode.ExcelLookup : ScanPrintMode.CopyBarcode;

            if (int.TryParse(TxtWizCopies.Text, out int c) && c >= 1 && c <= 999) _config.Copies = c;
            if (int.TryParse(TxtWizBarcodeW.Text, out int bw) && bw >= 30 && bw <= 100) _config.BarcodeWidthPercent = bw;
            if (int.TryParse(TxtWizBarcodeH.Text, out int bh) && bh >= 20 && bh <= 100) _config.BarcodeHeightPercent = bh;
            _config.HeaderText = TxtWizHeaderText.Text ?? "";

            if (CboWizBarcodeType.SelectedItem is ComboBoxItem bcItem && bcItem.Tag != null)
            {
                _config.BarcodeType = bcItem.Tag.ToString();
            }

            if (_isExcelMode)
            {
                string noneLabel = LocalizationService.Instance["ScanPrintColumnNone"];
                if (CboWizMatchCol.SelectedItem is string mc && !string.IsNullOrWhiteSpace(mc))
                {
                    _config.MatchColumnName = mc;
                    _lookupEngine.RebuildIndex(mc);
                }
                string tc = CboWizTitleCol.SelectedItem as string;
                _config.TitleColumnName = string.IsNullOrWhiteSpace(tc) || string.Equals(tc, noneLabel, StringComparison.Ordinal) ? "" : tc;

                if (CboWizTemplate.SelectedItem is ScanTemplateOption opt)
                {
                    _config.UseCustomLbmTemplate = opt.IsCustomLbm;
                    if (opt.IsCustomLbm) _config.CustomLbmTemplatePath = opt.FilePath;
                    else _config.LookupLayoutPreset = opt.PresetKey;
                }
                OpenEditorAfterFinish = ChkWizOpenEditorAfter.IsChecked == true;
            }

            _config.AutoPrintOnScan = ChkWizAutoPrint.IsChecked == true;
            _config.AutoFocusLock = ChkWizAutoFocus.IsChecked == true;
            _config.WarnOnDuplicate = ChkWizDupWarn.IsChecked == true;
            _config.Save();

            DialogResult = true;
            Close();
        }
    }
}
