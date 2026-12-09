using System;
using System.Windows;
using System.Windows.Threading;

namespace BarcodePrint.WpfView
{
    public partial class SplashScreenWindow : Window
    {
        public SplashScreenWindow()
        {
            InitializeComponentSafely();
            try
            {
                var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                if (ver != null)
                {
                    string verStr = $"v{ver.Major}.{ver.Minor}.{ver.Build}";
                    this.Title = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_019eea1d"], verStr);
                    if (TxtSplashVersion != null)
                    {
                        TxtSplashVersion.Text = verStr;
                    }
                }
            }
            catch { }

            Loaded += (s, e) =>
            {
                try
                {
                    if (SplashRingRotate != null)
                    {
                        var ringAnim = new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(2200))
                        {
                            RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                        };
                        SplashRingRotate.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, ringAnim);
                    }
                    if (LoadingProgressBar != null)
                    {
                        var progEase = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut };
                        var progAnim = new System.Windows.Media.Animation.DoubleAnimation(0, 100, TimeSpan.FromMilliseconds(3000)) { EasingFunction = progEase };
                        LoadingProgressBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, progAnim);
                    }
                }
                catch { }
            };
        }

        private void InitializeComponentSafely()
        {
            try
            {
                var resourceLocater = new Uri("/LabelMaster;component/wpfview/splashscreenwindow.xaml", UriKind.Relative);
                System.Windows.Application.LoadComponent(this, resourceLocater);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SplashScreenWindow Load Exception: {ex.Message}");
            }
        }

        public void UpdateProgress(int percent, string message)
        {
            Dispatcher.Invoke(() =>
            {
                try
                {
                    if (LoadingProgressBar != null)
                    {
                        LoadingProgressBar.Value = percent;
                    }
                    if (TxtPercent != null)
                    {
                        TxtPercent.Text = $"{percent}%";
                    }
                    if (TxtStatus != null && !string.IsNullOrEmpty(message))
                    {
                        TxtStatus.Text = message;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"UpdateProgress Error: {ex.Message}");
                }
            }, DispatcherPriority.Render);
        }
    }
}
