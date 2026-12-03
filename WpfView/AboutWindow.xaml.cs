using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace BarcodePrint.WpfView
{
    public partial class AboutWindow : Window
    {
        private bool _isInitializingLanguage = false;

        public AboutWindow()
        {
            InitializeComponentSafely();
            LoadVersionInfo();
            InitLanguageSelector();
        }

        private void InitLanguageSelector()
        {
            if (CmbLanguage == null) return;
            _isInitializingLanguage = true;
            try
            {
                string cur = BarcodePrint.Services.LocalizationService.Instance.CurrentLanguageCode;
                CmbLanguage.SelectedValue = cur;
            }
            finally
            {
                _isInitializingLanguage = false;
            }
        }

        private void OnLanguageSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_isInitializingLanguage || CmbLanguage == null) return;
            if (CmbLanguage.SelectedValue is string langCode && !string.IsNullOrEmpty(langCode))
            {
                BarcodePrint.Services.LocalizationService.Instance.SetLanguage(langCode);
                var settings = BarcodePrint.Model.AppSettings.Default;
                settings.LanguageCode = langCode;
                settings.Save();
            }
        }

        private void LoadVersionInfo()
        {
            try
            {
                var asm = typeof(AboutWindow).Assembly;
                var ver = asm.GetName().Version;
                string verStr = ver != null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v1.0.7";
                
                try
                {
                    if (!string.IsNullOrEmpty(asm.Location) && System.IO.File.Exists(asm.Location))
                    {
                        var fvi = System.Diagnostics.FileVersionInfo.GetVersionInfo(asm.Location);
                        if (!string.IsNullOrEmpty(fvi.ProductVersion))
                        {
                            verStr = "v" + fvi.ProductVersion.Trim().TrimStart('v');
                        }
                    }
                }
                catch { }

                if (TxtVersionBadge != null)
                {
                    TxtVersionBadge.Text = verStr;
                }

                if (TxtBuildVersionInfo != null)
                {
                    TxtBuildVersionInfo.Text = verStr;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoadVersionInfo Error: {ex.Message}");
            }
        }

        private void InitializeComponentSafely()
        {
            try
            {
                InitializeComponent();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"AboutWindow InitializeComponent Error: {ex.Message}");
            }
        }

        private void OnHyperlinkRequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                e.Handled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"링크를 여는 중 오류가 발생했습니다: {ex.Message}", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnOpenDownloadClick(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://xpix.co.kr/labelmaster/windows/download") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"다운로드 링크를 여는 중 오류가 발생했습니다: {ex.Message}", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnOpenInfoFolderClick(object sender, RoutedEventArgs e)
        {
            try
            {
                string infoDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Info");
                if (!System.IO.Directory.Exists(infoDir))
                {
                    System.IO.Directory.CreateDirectory(infoDir);
                }
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{infoDir}\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Info 폴더를 여는 중 오류가 발생했습니다: {ex.Message}", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
