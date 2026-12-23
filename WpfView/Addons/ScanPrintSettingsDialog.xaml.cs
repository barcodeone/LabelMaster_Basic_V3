using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BarcodePrint.Model.Addons.ScanPrint;
using BarcodePrint.Services;

namespace BarcodePrint.WpfView.Addons
{
    public partial class ScanPrintSettingsDialog : Window
    {
        private readonly ScanPrintConfig _config;
        private readonly IReadOnlyList<string> _excelHeaders;
        private readonly Action _onChanged;
        private bool _isInitializing = true;
        private int _selectedPresetIndex = -1;

        public ScanPrintSettingsDialog(ScanPrintConfig config, IReadOnlyList<string> excelHeaders, Action onChanged)
        {
            InitializeComponent();
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _excelHeaders = excelHeaders ?? Array.Empty<string>();
            _onChanged = onChanged;

            LoadConfigIntoUi();
            _isInitializing = false;
        }

        private void LoadConfigIntoUi()
        {
            TxtPaperWidth.Text = _config.PaperWidthMm.ToString("0.#");
            TxtPaperHeight.Text = _config.PaperHeightMm.ToString("0.#");
            TxtBarcodeWidth.Text = _config.BarcodeWidthPercent.ToString();
            TxtBarcodeHeight.Text = _config.BarcodeHeightPercent.ToString();
            TxtBarcodeTextSize.Text = _config.BarcodeTextSizePt.ToString("0.#");
            ChkShowHumanText.IsChecked = _config.ShowHumanReadableText;

            ChkAutoPrint.IsChecked = _config.AutoPrintOnScan;
            ChkAutoFocus.IsChecked = _config.AutoFocusLock;
            ChkDupWarn.IsChecked = _config.WarnOnDuplicate;
            ChkBeep.IsChecked = _config.PlaySound;
            ChkFallbackCopy.IsChecked = _config.FallbackCopyWhenNotFound;

            UpdateTextSizeAvailability();
            RenderPresetChips();
            PopulateExcelCombos();
        }

        private void PopulateExcelCombos()
        {
            bool hasExcel = _excelHeaders != null && _excelHeaders.Count > 0;
            PanelExcelColumns.Visibility = hasExcel ? Visibility.Visible : Visibility.Collapsed;
            if (!hasExcel) return;

            string noneLabel = LocalizationService.Instance["ScanPrintColumnNone"];
            var withNone = new List<string> { noneLabel };
            withNone.AddRange(_excelHeaders);

            CboTitleColumn.ItemsSource = withNone;
            CboTitleColumn.SelectedItem = _excelHeaders.Contains(_config.TitleColumnName) ? _config.TitleColumnName : noneLabel;

            CboSubColumn.ItemsSource = withNone;
            CboSubColumn.SelectedItem = _excelHeaders.Contains(_config.SubColumnName) ? _config.SubColumnName : noneLabel;

            CboPriceColumn.ItemsSource = withNone;
            CboPriceColumn.SelectedItem = _excelHeaders.Contains(_config.PriceColumnName) ? _config.PriceColumnName : noneLabel;
        }

        private void RenderPresetChips()
        {
            if (PanelPaperPresets == null) return;
            PanelPaperPresets.Children.Clear();

            var presets = _config.PaperPresets ?? new List<ScanPaperPreset>();
            if (_selectedPresetIndex < 0 || _selectedPresetIndex >= presets.Count)
            {
                _selectedPresetIndex = presets.FindIndex(p =>
                    Math.Abs(p.WidthMm - _config.PaperWidthMm) < 0.1 &&
                    Math.Abs(p.HeightMm - _config.PaperHeightMm) < 0.1);
            }

            var loc = LocalizationService.Instance;
            for (int i = 0; i < presets.Count; i++)
            {
                int idx = i;
                var preset = presets[i];
                bool isSelected = idx == _selectedPresetIndex;
                string label = string.IsNullOrWhiteSpace(preset.Name)
                    ? $"{preset.WidthMm:0.#}×{preset.HeightMm:0.#}"
                    : preset.Name;

                var btn = new Button
                {
                    Content = label,
                    Style = (Style)FindResource("PresetChipBtn"),
                    Background = new SolidColorBrush(isSelected
                        ? Color.FromRgb(124, 58, 237)
                        : Color.FromRgb(30, 41, 59)),
                    Foreground = new SolidColorBrush(isSelected
                        ? Colors.White
                        : Color.FromRgb(203, 213, 225)),
                    BorderBrush = new SolidColorBrush(isSelected
                        ? Color.FromRgb(167, 139, 250)
                        : Color.FromRgb(51, 65, 85))
                };

                btn.Click += (s, ev) =>
                {
                    _selectedPresetIndex = idx;
                    _config.PaperWidthMm = preset.WidthMm;
                    _config.PaperHeightMm = preset.HeightMm;
                    _isInitializing = true;
                    TxtPaperWidth.Text = preset.WidthMm.ToString("0.#");
                    TxtPaperHeight.Text = preset.HeightMm.ToString("0.#");
                    _isInitializing = false;
                    _config.Save();
                    RenderPresetChips();
                    _onChanged?.Invoke();
                };

                var ctx = new ContextMenu();
                var miUpdate = new MenuItem { Header = loc["ScanPrintPresetUpdate"] };
                miUpdate.Click += (s, ev) => UpdatePresetAt(idx);
                var miDelete = new MenuItem { Header = loc["ScanPrintPresetDelete"] };
                miDelete.Click += (s, ev) => DeletePresetAt(idx);
                ctx.Items.Add(miUpdate);
                ctx.Items.Add(miDelete);
                btn.ContextMenu = ctx;

                PanelPaperPresets.Children.Add(btn);
            }
        }

        private void OnAddPresetClick(object sender, RoutedEventArgs e)
        {
            if (_config.PaperPresets == null) _config.PaperPresets = new List<ScanPaperPreset>();
            double w = double.TryParse(TxtPaperWidth?.Text, out double pw) && pw >= 10 && pw <= 300 ? pw : _config.PaperWidthMm;
            double h = double.TryParse(TxtPaperHeight?.Text, out double ph) && ph >= 10 && ph <= 500 ? ph : _config.PaperHeightMm;
            string name = $"{w:0.#}×{h:0.#}";

            int existingIdx = _config.PaperPresets.FindIndex(p => Math.Abs(p.WidthMm - w) < 0.1 && Math.Abs(p.HeightMm - h) < 0.1);
            if (existingIdx >= 0)
            {
                _selectedPresetIndex = existingIdx;
            }
            else
            {
                _config.PaperPresets.Add(new ScanPaperPreset { Name = name, WidthMm = w, HeightMm = h });
                _selectedPresetIndex = _config.PaperPresets.Count - 1;
            }
            _config.PaperWidthMm = w;
            _config.PaperHeightMm = h;
            _config.Save();
            RenderPresetChips();
            _onChanged?.Invoke();
        }

        private void OnUpdatePresetClick(object sender, RoutedEventArgs e) => UpdatePresetAt(_selectedPresetIndex);

        private void UpdatePresetAt(int idx)
        {
            if (_config.PaperPresets == null || _config.PaperPresets.Count == 0) return;
            if (idx < 0 || idx >= _config.PaperPresets.Count) idx = 0;

            double w = double.TryParse(TxtPaperWidth?.Text, out double pw) && pw >= 10 && pw <= 300 ? pw : _config.PaperWidthMm;
            double h = double.TryParse(TxtPaperHeight?.Text, out double ph) && ph >= 10 && ph <= 500 ? ph : _config.PaperHeightMm;

            _config.PaperPresets[idx].WidthMm = w;
            _config.PaperPresets[idx].HeightMm = h;
            _config.PaperPresets[idx].Name = $"{w:0.#}×{h:0.#}";
            _selectedPresetIndex = idx;
            _config.PaperWidthMm = w;
            _config.PaperHeightMm = h;
            _config.Save();
            RenderPresetChips();
            _onChanged?.Invoke();
        }

        private void OnDeletePresetClick(object sender, RoutedEventArgs e) => DeletePresetAt(_selectedPresetIndex);

        private void DeletePresetAt(int idx)
        {
            if (_config.PaperPresets == null || _config.PaperPresets.Count <= 1) return;
            if (idx < 0 || idx >= _config.PaperPresets.Count) idx = _config.PaperPresets.Count - 1;

            _config.PaperPresets.RemoveAt(idx);
            _selectedPresetIndex = Math.Min(idx, _config.PaperPresets.Count - 1);
            var next = _config.PaperPresets[_selectedPresetIndex];
            _config.PaperWidthMm = next.WidthMm;
            _config.PaperHeightMm = next.HeightMm;
            _isInitializing = true;
            TxtPaperWidth.Text = next.WidthMm.ToString("0.#");
            TxtPaperHeight.Text = next.HeightMm.ToString("0.#");
            _isInitializing = false;
            _config.Save();
            RenderPresetChips();
            _onChanged?.Invoke();
        }

        private void OnDecreaseBarcodeWidthClick(object sender, RoutedEventArgs e)
        {
            _config.BarcodeWidthPercent = Math.Max(30, _config.BarcodeWidthPercent - 5);
            TxtBarcodeWidth.Text = _config.BarcodeWidthPercent.ToString();
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnIncreaseBarcodeWidthClick(object sender, RoutedEventArgs e)
        {
            _config.BarcodeWidthPercent = Math.Min(100, _config.BarcodeWidthPercent + 5);
            TxtBarcodeWidth.Text = _config.BarcodeWidthPercent.ToString();
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnDecreaseBarcodeHeightClick(object sender, RoutedEventArgs e)
        {
            _config.BarcodeHeightPercent = Math.Max(20, _config.BarcodeHeightPercent - 5);
            TxtBarcodeHeight.Text = _config.BarcodeHeightPercent.ToString();
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnIncreaseBarcodeHeightClick(object sender, RoutedEventArgs e)
        {
            _config.BarcodeHeightPercent = Math.Min(100, _config.BarcodeHeightPercent + 5);
            TxtBarcodeHeight.Text = _config.BarcodeHeightPercent.ToString();
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnDecreaseBarcodeTextSizeClick(object sender, RoutedEventArgs e)
        {
            _config.BarcodeTextSizePt = Math.Max(6.0, Math.Round(_config.BarcodeTextSizePt - 1.0, 1));
            TxtBarcodeTextSize.Text = _config.BarcodeTextSizePt.ToString("0.#");
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnIncreaseBarcodeTextSizeClick(object sender, RoutedEventArgs e)
        {
            _config.BarcodeTextSizePt = Math.Min(28.0, Math.Round(_config.BarcodeTextSizePt + 1.0, 1));
            TxtBarcodeTextSize.Text = _config.BarcodeTextSizePt.ToString("0.#");
            _config.Save();
            _onChanged?.Invoke();
        }

        private void UpdateTextSizeAvailability()
        {
            if (PanelBarcodeTextSize != null)
            {
                bool show = ChkShowHumanText?.IsChecked == true;
                PanelBarcodeTextSize.IsEnabled = show;
                PanelBarcodeTextSize.Opacity = show ? 1.0 : 0.45;
            }
        }

        private void OnTextSettingChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (double.TryParse(TxtPaperWidth?.Text, out double w) && w >= 10 && w <= 300) _config.PaperWidthMm = w;
            if (double.TryParse(TxtPaperHeight?.Text, out double h) && h >= 10 && h <= 500) _config.PaperHeightMm = h;
            if (int.TryParse(TxtBarcodeWidth?.Text, out int bw) && bw >= 30 && bw <= 100) _config.BarcodeWidthPercent = bw;
            if (int.TryParse(TxtBarcodeHeight?.Text, out int bh) && bh >= 20 && bh <= 100) _config.BarcodeHeightPercent = bh;
            if (double.TryParse(TxtBarcodeTextSize?.Text, out double ts) && ts >= 6.0 && ts <= 28.0) _config.BarcodeTextSizePt = ts;
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnCheckboxSettingChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            _config.ShowHumanReadableText = ChkShowHumanText?.IsChecked == true;
            _config.AutoPrintOnScan = ChkAutoPrint?.IsChecked == true;
            _config.AutoFocusLock = ChkAutoFocus?.IsChecked == true;
            _config.WarnOnDuplicate = ChkDupWarn?.IsChecked == true;
            _config.PlaySound = ChkBeep?.IsChecked == true;
            _config.FallbackCopyWhenNotFound = ChkFallbackCopy?.IsChecked == true;
            UpdateTextSizeAvailability();
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnExcelColumnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            string noneLabel = LocalizationService.Instance["ScanPrintColumnNone"];
            string GetSel(ComboBox cb)
            {
                string v = cb.SelectedItem as string;
                return string.IsNullOrWhiteSpace(v) || string.Equals(v, noneLabel, StringComparison.Ordinal) ? "" : v;
            }

            _config.TitleColumnName = GetSel(CboTitleColumn);
            _config.SubColumnName = GetSel(CboSubColumn);
            _config.PriceColumnName = GetSel(CboPriceColumn);
            _config.Save();
            _onChanged?.Invoke();
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}
