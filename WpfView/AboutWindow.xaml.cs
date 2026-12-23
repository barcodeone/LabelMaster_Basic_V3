using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace BarcodePrint.WpfView
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponentSafely();
            LoadVersionInfo();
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
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_3e96b623"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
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
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_15a884a8"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnOpenLicenseClick(object sender, RoutedEventArgs e)
        {
            BarcodePrint.Services.EmbeddedDocsService.OpenLicenseNotice();
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
