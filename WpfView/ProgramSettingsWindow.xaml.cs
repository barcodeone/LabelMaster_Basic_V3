using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using BarcodePrint.Model;
using BarcodePrint.Services;

namespace BarcodePrint.WpfView
{
    public partial class ProgramSettingsWindow : Window
    {
        private readonly double _initialScale;
        private readonly bool _initialDarkTheme;
        private readonly string _initialLanguage;
        private bool _isInitializing = true;

        public ProgramSettingsWindow()
        {
            InitializeComponent();
            _initialScale = UiScaleService.Instance.Scale;
            _initialDarkTheme = ThemeService.Instance.IsDarkTheme;
            _initialLanguage = LocalizationService.Instance.CurrentLanguageCode;

            SliderUiScale.Value = _initialScale;
            if (_initialDarkTheme) RbThemeDark.IsChecked = true;
            else RbThemeLight.IsChecked = true;

            if (CmbLanguage != null)
                CmbLanguage.SelectedValue = _initialLanguage;

            _isInitializing = false;
        }

        private void OnScalePresetClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag != null &&
                double.TryParse(fe.Tag.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
            {
                SliderUiScale.Value = val;
                UiScaleService.Instance.SetScale(val);
            }
        }

        private void OnScaleSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing) return;
            UiScaleService.Instance.SetScale(e.NewValue);
        }

        private void OnThemeRadioChecked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            bool isDark = RbThemeDark.IsChecked == true;
            ThemeService.Instance.SetTheme(isDark);
        }

        private void OnLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || CmbLanguage == null) return;
            if (CmbLanguage.SelectedValue is string langCode && !string.IsNullOrEmpty(langCode))
            {
                LocalizationService.Instance.SetLanguage(langCode);
            }
        }

        private void OnOpenInfoFolderClick(object sender, RoutedEventArgs e)
        {
            try
            {
                string infoDir = AppDataPathHelper.WritableInfoDirectory;
                if (!Directory.Exists(infoDir))
                    Directory.CreateDirectory(infoDir);

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{infoDir}\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_a0d3d4da"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnResetScaleClick(object sender, RoutedEventArgs e)
        {
            SliderUiScale.Value = 1.0;
            UiScaleService.Instance.SetScale(1.0);
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            UiScaleService.Instance.SetScale(_initialScale);
            ThemeService.Instance.SetTheme(_initialDarkTheme);
            LocalizationService.Instance.SetLanguage(_initialLanguage);
            DialogResult = false;
            Close();
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            var settings = AppSettings.Default;
            settings.UiScale = UiScaleService.Instance.Scale;
            settings.ThemeMode = ThemeService.Instance.ThemeMode;
            settings.LanguageCode = LocalizationService.Instance.CurrentLanguageCode;
            settings.Save();
            DialogResult = true;
            Close();
        }
    }
}
