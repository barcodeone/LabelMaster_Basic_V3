using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using BarcodePrint.Model;

namespace BarcodePrint.WpfView
{
    public class PresetDisplayModel
    {
        public string Name { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public string DisplayDim => $"{Width} x {Height} mm";

        public PresetDisplayModel(PdfPaperPresetItem item)
        {
            Name = item.Name;
            Width = item.Width;
            Height = item.Height;
        }

        public PdfPaperPresetItem ToPresetItem()
        {
            return new PdfPaperPresetItem(Name, Width, Height);
        }
    }

    public partial class PdfPaperPresetManagerDialog : Window
    {
        private ObservableCollection<PresetDisplayModel> _presets = new ObservableCollection<PresetDisplayModel>();
        public List<PdfPaperPresetItem> ResultPresets { get; private set; }

        public PdfPaperPresetManagerDialog(List<PdfPaperPresetItem> currentPresets, double initialWidth = 100, double initialHeight = 100)
        {
            InitializeComponentSafely();

            var list = currentPresets ?? AppSettings.GetDefaultPdfPaperPresets();
            foreach (var item in list)
            {
                _presets.Add(new PresetDisplayModel(item));
            }

            LstPresets.ItemsSource = _presets;

            TxtInputName.Text = $"{initialWidth}x{initialHeight}";
            TxtInputWidth.Text = initialWidth.ToString("0.#");
            TxtInputHeight.Text = initialHeight.ToString("0.#");

            if (_presets.Count > 0)
            {
                LstPresets.SelectedIndex = 0;
            }
        }

        private void InitializeComponentSafely()
        {
            try
            {
                var resourceLocater = new Uri("/LabelMaster;component/wpfview/pdfpaperpresetmanagerdialog.xaml", UriKind.Relative);
                System.Windows.Application.LoadComponent(this, resourceLocater);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"PdfPaperPresetManagerDialog InitializeComponent Error: {ex.Message}");
            }
        }

        private void OnPresetSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (LstPresets.SelectedItem is PresetDisplayModel item)
            {
                TxtInputName.Text = item.Name;
                TxtInputWidth.Text = item.Width.ToString("0.#");
                TxtInputHeight.Text = item.Height.ToString("0.#");
            }
        }

        private void OnAddClick(object sender, RoutedEventArgs e)
        {
            if (!ValidateInputs(out string name, out double w, out double h)) return;

            var newItem = new PresetDisplayModel(new PdfPaperPresetItem(name, w, h));
            _presets.Add(newItem);
            LstPresets.SelectedItem = newItem;
        }

        private void OnEditClick(object sender, RoutedEventArgs e)
        {
            if (LstPresets.SelectedItem is PresetDisplayModel item)
            {
                if (!ValidateInputs(out string name, out double w, out double h)) return;

                int idx = _presets.IndexOf(item);
                if (idx >= 0)
                {
                    _presets[idx] = new PresetDisplayModel(new PdfPaperPresetItem(name, w, h));
                    LstPresets.SelectedIndex = idx;
                }
            }
            else
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_a28761ef"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnDeleteClick(object sender, RoutedEventArgs e)
        {
            if (LstPresets.SelectedItem is PresetDisplayModel item)
            {
                if (_presets.Count <= 1)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_2bfe8013"], BarcodePrint.Services.LocalizationService.Instance["Loc_0481cfe6"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_137ec97d"], item.Name), BarcodePrint.Services.LocalizationService.Instance["Loc_f34c0dec"], MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    int idx = _presets.IndexOf(item);
                    _presets.Remove(item);
                    if (_presets.Count > 0)
                    {
                        LstPresets.SelectedIndex = Math.Min(idx, _presets.Count - 1);
                    }
                }
            }
            else
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_8af03ef1"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnResetDefaultsClick(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_bcec5695"], BarcodePrint.Services.LocalizationService.Instance["UI_e8b10a8c"], MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _presets.Clear();
                foreach (var item in AppSettings.GetDefaultPdfPaperPresets())
                {
                    _presets.Add(new PresetDisplayModel(item));
                }
                if (_presets.Count > 0) LstPresets.SelectedIndex = 0;
            }
        }

        private bool ValidateInputs(out string name, out double width, out double height)
        {
            name = TxtInputName.Text.Trim();
            width = 0;
            height = 0;

            if (!double.TryParse(TxtInputWidth.Text.Trim(), out width) || width <= 5 || width > 500)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_deaba096"], BarcodePrint.Services.LocalizationService.Instance["Loc_b32945f4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtInputWidth.Focus();
                return false;
            }

            if (!double.TryParse(TxtInputHeight.Text.Trim(), out height) || height <= 5 || height > 500)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_9ff8ab2e"], BarcodePrint.Services.LocalizationService.Instance["Loc_b32945f4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtInputHeight.Focus();
                return false;
            }

            if (string.IsNullOrEmpty(name))
            {
                name = $"{width}x{height}";
            }

            return true;
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            ResultPresets = _presets.Select(p => p.ToPresetItem()).ToList();
            this.DialogResult = true;
            this.Close();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }
    }
}
