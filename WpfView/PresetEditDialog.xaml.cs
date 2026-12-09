using System;
using System.Globalization;
using System.Windows;
using BarcodePrint.Model;

namespace BarcodePrint.WpfView
{
    public partial class PresetEditDialog : Window
    {
        public PresetLabelItem PresetItem { get; private set; }

        public PresetEditDialog(PresetLabelItem item)
        {
            InitializeComponent();

            PresetItem = item?.Clone() ?? new PresetLabelItem();

            TxtTitle.Text = PresetItem.Title;
            TxtWidth.Text = PresetItem.WidthMm.ToString("0.##", CultureInfo.InvariantCulture);
            TxtHeight.Text = PresetItem.HeightMm.ToString("0.##", CultureInfo.InvariantCulture);
            TxtDescription.Text = PresetItem.Description;

            Loaded += (s, e) =>
            {
                TxtTitle.Focus();
                TxtTitle.SelectAll();
            };
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            string title = TxtTitle.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(title))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_4e2f605d"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtTitle.Focus();
                return;
            }

            if (!double.TryParse(TxtWidth.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double w) &&
                !double.TryParse(TxtWidth.Text.Trim(), out w))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_1b676c81"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtWidth.Focus();
                return;
            }

            if (!double.TryParse(TxtHeight.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double h) &&
                !double.TryParse(TxtHeight.Text.Trim(), out h))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_7182dd60"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtHeight.Focus();
                return;
            }

            if (w < 10 || w > 300)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_2b6cff03"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtWidth.Focus();
                return;
            }

            if (h < 10 || h > 300)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_49f1fd31"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtHeight.Focus();
                return;
            }

            PresetItem.Title = title;
            PresetItem.WidthMm = Math.Round(w, 1);
            PresetItem.HeightMm = Math.Round(h, 1);
            PresetItem.Description = TxtDescription.Text?.Trim() ?? "";

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
