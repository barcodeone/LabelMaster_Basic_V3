using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using BarcodePrint.Model;
using BarcodePrint.Model.Addons;
using BarcodePrint.Services;
using BarcodePrint.ViewModel;
using BarcodePrint.WpfView.Addons;

namespace BarcodePrint.WpfView
{
    public partial class StartWindow : Window
    {
        private string _detectedPrinterName = string.Empty;
        private string _detectedPortName = string.Empty;
        private string _detectedConnType = string.Empty;
        private bool _isPrinterOnline = false;
        private System.Collections.Generic.List<PresetLabelItem> _presets;

        public StartWindow()
        {
            SetBrowserEmulationMode();
            InitializeComponent();
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape &&
                    _activeHostedAddonWindow is QuickTouchPadWindow qtWin &&
                    qtWin.ExitEditModeIfActive())
                {
                    e.Handled = true;
                }
            };
            try
            {
                var asm = typeof(StartWindow).Assembly;
                var ver = asm.GetName().Version;
                string verStr = ver != null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v1.1.0";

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

                string appTitle = BarcodePrint.Services.LocalizationService.Instance["AppTitle"];
                this.Title = $"{appTitle} ({verStr})";

                if (TxtAppVersion != null)
                {
                    TxtAppVersion.Text = $"{appTitle} {verStr}";
                }
            }
            catch { }

            LoadRecentInfo();
            LoadSavedDocsInfo();
            LoadPresets();
            CheckCurrentPrinterStatus();
            System.ComponentModel.PropertyChangedEventHandler themeHandler = (ts, te) =>
            {
                if (te.PropertyName == nameof(BarcodePrint.Services.ThemeService.IsDarkTheme))
                {
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        ApplyBannerThemeToWebBrowser(QuickToolsWebBrowser, isSidebar: false);
                        ApplyBannerThemeToWebBrowser(SidebarWebBrowser, isSidebar: true);
                    }));
                }
            };
            BarcodePrint.Services.ThemeService.Instance.PropertyChanged += themeHandler;
            System.ComponentModel.PropertyChangedEventHandler langHandler = (ls, le) =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    ApplyBannerThemeToWebBrowser(QuickToolsWebBrowser, isSidebar: false);
                    ApplyBannerThemeToWebBrowser(SidebarWebBrowser, isSidebar: true);
                }));
            };
            BarcodePrint.Services.LocalizationService.Instance.PropertyChanged += langHandler;
            this.Closed += (cs, ce) =>
            {
                BarcodePrint.Services.ThemeService.Instance.PropertyChanged -= themeHandler;
                BarcodePrint.Services.LocalizationService.Instance.PropertyChanged -= langHandler;
            };
            if (AppFeatureFlags.EnableAddonStudios)
            {
                if (AddonStudioNavSection != null) AddonStudioNavSection.Visibility = Visibility.Visible;
                RefreshAddonBadges();
                StoreLicenseService.Instance.LicenseChanged += (s, m) => Dispatcher.BeginInvoke(new Action(RefreshAddonBadges));
                _ = StoreLicenseService.Instance.RefreshStoreProductsAsync();
            }
            else
            {
                if (AddonStudioNavSection != null) AddonStudioNavSection.Visibility = Visibility.Collapsed;
            }

            this.Loaded += (s, e) =>
            {
                try
                {
                    double screenH = SystemParameters.WorkArea.Height;
                    double screenW = SystemParameters.WorkArea.Width;
                    if (screenH <= 768 || screenW <= 1366)
                    {
                        if (this.Height > screenH - 10) this.Height = Math.Max(560, screenH - 10);
                        if (this.Width > screenW - 10) this.Width = Math.Max(960, screenW - 10);
                        if (screenH <= 768 && screenW <= 1366)
                        {
                            this.WindowState = WindowState.Maximized;
                        }
                    }
                }
                catch { }

                if (MainDashboardScrollViewer != null && MainDashboardScrollViewer.ActualWidth > 0)
                {
                    AdjustResponsiveLayout(MainDashboardScrollViewer.ActualWidth);
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    LoadQuickToolsHtml();
                    LoadSidebarHtml();
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };

            Closing += (s, e) =>
            {
                BarcodePrint.Model.PrinterOnlineDetector.IsAppExiting = true;
                BarcodePrint.Model.UsbPrinterHelper.IsAppExiting = true;
                _dashboardStatusTimer?.Stop();
                BarcodePrint.Model.PrinterOnlineDetector.WaitForWmiCompletion(600);
            };

            StartDashboardPrinterMonitor();
        }

        private System.Windows.Interop.HwndSource _hwndSource;
        private System.Windows.Threading.DispatcherTimer _dashboardStatusTimer;
        private DateTime _lastDeviceChangeHandled = DateTime.MinValue;
        private bool _isCheckingDashboardPrinter = false;
        private bool _recheckDashboardPrinterRequested = false;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                _hwndSource = System.Windows.Interop.HwndSource.FromHwnd(handle);
                _hwndSource?.AddHook(WndProcDeviceChange);
            }
            catch { }
        }

        protected override void OnClosed(EventArgs e)
        {
            try
            {
                CloseHostedAddonIfAny(animateDashboardReturn: false, restoreDashboardUi: false);
                SidebarWebBrowser?.Dispose();
                QuickToolsWebBrowser?.Dispose();
                _hwndSource?.RemoveHook(WndProcDeviceChange);
                _dashboardStatusTimer?.Stop();
                BarcodePrint.Model.PrinterOnlineDetector.IsAppExiting = true;
                BarcodePrint.Model.UsbPrinterHelper.IsAppExiting = true;
                BarcodePrint.Model.PrinterOnlineDetector.WaitForWmiCompletion(600);
            }
            catch { }
            base.OnClosed(e);
            try
            {
                if (Application.Current != null &&
                    (ReferenceEquals(Application.Current.MainWindow, this) || Application.Current.Windows.Count == 0))
                {
                    Application.Current.Shutdown();
                }
            }
            catch { }
        }

        private void StartDashboardPrinterMonitor()
        {
            try
            {
                _dashboardStatusTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(3.0)
                };
                _dashboardStatusTimer.Tick += (s, e) =>
                {
                    if (IsVisible && !_isCheckingDashboardPrinter)
                    {
                        _ = CheckCurrentPrinterStatusAsync(silent: true);
                    }
                };
                _dashboardStatusTimer.Start();
            }
            catch { }
        }

        private IntPtr WndProcDeviceChange(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_DEVICECHANGE = 0x0219;
            if (msg == WM_DEVICECHANGE && IsVisible)
            {
                if ((DateTime.Now - _lastDeviceChangeHandled).TotalMilliseconds > 350)
                {
                    _lastDeviceChangeHandled = DateTime.Now;
                    BarcodePrint.Services.PrinterService.InvalidateUsbCache();
                    PrinterOnlineDetector.InvalidateCache();
                    UsbPrinterHelper.InvalidatePrinterCache();
                    _ = CheckCurrentPrinterStatusAsync(silent: true);
                }
            }
            return IntPtr.Zero;
        }

        private void CheckCurrentPrinterStatus(bool force = false)
        {
            _ = CheckCurrentPrinterStatusAsync(silent: false, force: force);
        }

        /// <summary>
        /// 실제 PC에 물리적으로 연결되어 켜져 있는(온라인) 라벨 프린터만 비동기로 감지하여 UI를 업데이트합니다. (UI 블로킹 0ms)
        /// </summary>
        private async System.Threading.Tasks.Task CheckCurrentPrinterStatusAsync(bool silent = false, bool force = false)
        {
            if (_isCheckingDashboardPrinter)
            {
                if (force) _recheckDashboardPrinterRequested = true;
                return;
            }
            _isCheckingDashboardPrinter = true;
            try
            {
                var settings = AppSettings.Default;
                string savedPrinter = settings.LastSelectedPrinterName ?? "";

                if (!silent)
                {
                    if (!string.IsNullOrEmpty(savedPrinter))
                    {
                        TxtSidePrinterName.Text = savedPrinter;
                        TxtSidePrinterStatusText.Text = BarcodePrint.Services.LocalizationService.Instance["UI_0309a18e"];
                    }
                    else
                    {
                        TxtSidePrinterStatusText.Text = BarcodePrint.Services.LocalizationService.Instance["UI_0309a18e"];
                    }
                }

                // 1. 실제 온라인 라벨 프린터 목록 검색 (WMI 및 하드웨어 탐색을 백그라운드로 분리)
                var onlinePrinters = await System.Threading.Tasks.Task.Run(() =>
                    PrinterOnlineDetector.GetOnlinePrinters(labelPrintersOnly: true));

                if ((onlinePrinters != null && onlinePrinters.Count > 0) || !string.IsNullOrEmpty(savedPrinter))
                {
                    Func<string, string> norm = s => (s ?? "")
                        .Replace("[블루투스]", "")
                        .Replace("[네트워크]", "")
                        .Replace(" ", "")
                        .Trim();

                    var target = (onlinePrinters ?? new System.Collections.Generic.List<OnlinePrinterItem>())
                        .FirstOrDefault(p => p.Name.Equals(savedPrinter, StringComparison.OrdinalIgnoreCase) ||
                                             (!string.IsNullOrEmpty(savedPrinter) && norm(p.Name).Equals(norm(savedPrinter), StringComparison.OrdinalIgnoreCase)));

                    string detectedPrinterName = "";
                    string detectedPortName = "-";
                    string detectedConnType = "-";
                    bool isActuallyOnline = false;

                    if (target != null)
                    {
                        detectedPrinterName = target.Name;
                        detectedPortName = target.PortName;
                        detectedConnType = target.ConnectionType;
                        isActuallyOnline = true;
                    }
                    else if (!string.IsNullOrEmpty(savedPrinter))
                    {
                        // 사용자가 명시적으로 선택한 설치 프린터가 온라인 목록에 없을 때(케이블 분리/전원 꺼짐 등)
                        // 다른 프린터로 덮어쓰지 않고 선택한 프린터명과 실제 오프라인 상태를 정확히 표시
                        bool isInstalled = false;
                        try
                        {
                            foreach (string ip in System.Drawing.Printing.PrinterSettings.InstalledPrinters)
                            {
                                if (ip.Equals(savedPrinter, StringComparison.OrdinalIgnoreCase) ||
                                    norm(ip).Equals(norm(savedPrinter), StringComparison.OrdinalIgnoreCase))
                                {
                                    isInstalled = true;
                                    detectedPrinterName = ip;
                                    break;
                                }
                            }
                        }
                        catch { }

                        if (!isInstalled && (savedPrinter.StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase) || savedPrinter.Contains("(BT)")))
                        {
                            isInstalled = true;
                            detectedPrinterName = savedPrinter;
                        }

                        if (isInstalled)
                        {
                            detectedConnType = (savedPrinter.StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase) || savedPrinter.Contains("(BT)") || string.Equals(settings.PrinterConnectionType, "BT", StringComparison.OrdinalIgnoreCase))
                                ? "Bluetooth"
                                : (settings.PrinterConnectionType ?? "-");
                            detectedPortName = detectedConnType == "Bluetooth" ? (settings.BluetoothPortName ?? "-") : "-";
                            isActuallyOnline = detectedConnType == "Bluetooth" &&
                                await System.Threading.Tasks.Task.Run(() => PrinterOnlineDetector.CheckIsPrinterOnline(detectedPrinterName));
                        }
                        else if (onlinePrinters != null && onlinePrinters.Count > 0)
                        {
                            var fallback = onlinePrinters.First();
                            detectedPrinterName = fallback.Name;
                            detectedPortName = fallback.PortName;
                            detectedConnType = fallback.ConnectionType;
                            isActuallyOnline = true;
                        }
                    }
                    else if (onlinePrinters != null && onlinePrinters.Count > 0)
                    {
                        var fallback = onlinePrinters.First();
                        detectedPrinterName = fallback.Name;
                        detectedPortName = fallback.PortName;
                        detectedConnType = fallback.ConnectionType;
                        isActuallyOnline = true;
                    }

                    if (!string.IsNullOrEmpty(detectedPrinterName))
                    {

                    // 블루투스 프린터인 경우 COM 포트 번호 대신 실제 장치 이름 표시 보장
                    if (detectedConnType == "Bluetooth" &&
                        (detectedPrinterName.StartsWith("[블루투스] COM", StringComparison.OrdinalIgnoreCase) ||
                         detectedPrinterName.Contains("(COM") ||
                         detectedPrinterName.Equals("[블루투스] 블루투스 장치", StringComparison.OrdinalIgnoreCase)))
                    {
                        string realDev = await System.Threading.Tasks.Task.Run(() =>
                            UsbPrinterHelper.GetBluetoothDeviceNameForPort(detectedPortName));
                        detectedPrinterName = $"[블루투스] {realDev}";
                    }

                    _detectedPrinterName = detectedPrinterName;
                    _detectedPortName = detectedPortName;
                    _detectedConnType = detectedConnType;
                    _isPrinterOnline = isActuallyOnline;

                    // 선택된 프린터가 비어 있을 때만 자동 감지된 프린터를 기본값으로 저장
                    if (isActuallyOnline && string.IsNullOrEmpty(settings.LastSelectedPrinterName))
                    {
                        settings.LastSelectedPrinterName = _detectedPrinterName;
                        settings.Save();
                    }

                    // 상단 헤더 프린터 상태 박스 업데이트 (실제 온라인/오프라인 상태 정확히 반영)
                    var statusColor = isActuallyOnline ? Color.FromRgb(16, 185, 129) : Color.FromRgb(239, 68, 68);
                    if (DotSidebarPrinter != null) DotSidebarPrinter.Fill = new SolidColorBrush(statusColor);
                    if (BorderTopPrinterStatus != null)
                    {
                        BorderTopPrinterStatus.ToolTip = isActuallyOnline
                            ? $"온라인 프린터: {_detectedPrinterName}\n포트: {_detectedPortName} ({_detectedConnType})"
                            : $"오프라인 프린터: {_detectedPrinterName}\n전원, 케이블 또는 블루투스 연결을 확인하세요.";
                    }
                    TxtSidePrinterName.Text = _detectedPrinterName;
                    TxtSidePrinterPort.Text = $"{BarcodePrint.Services.LocalizationService.Instance["RuntimePortPrefix"]}: {_detectedPortName} ({_detectedConnType})";
                    TxtSidePrinterStatusText.Text = isActuallyOnline
                        ? BarcodePrint.Services.LocalizationService.Instance["RuntimePrinterOnline"]
                        : BarcodePrint.Services.LocalizationService.Instance["RuntimePrinterOffline"];
                    TxtSidePrinterStatusText.Foreground = new SolidColorBrush(statusColor);
                    }
                    else
                    {
                        _detectedPrinterName = string.Empty;
                        _detectedPortName = "-";
                        _detectedConnType = "-";
                        _isPrinterOnline = false;

                        if (DotSidebarPrinter != null) DotSidebarPrinter.Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                        if (BorderTopPrinterStatus != null) BorderTopPrinterStatus.ToolTip = BarcodePrint.Services.LocalizationService.Instance["Loc_a18bc8e7"];

                        TxtSidePrinterName.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_7221932c"];
                        TxtSidePrinterPort.Text = BarcodePrint.Services.LocalizationService.Instance["UI_f64912d2"];
                        TxtSidePrinterStatusText.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_0b965d57"];
                        TxtSidePrinterStatusText.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                    }
                }
                else
                {
                    // 온라인 라벨 프린터 없음: 완전 오프라인으로 명확히 표시
                    _detectedPrinterName = string.Empty;
                    _detectedPortName = "-";
                    _detectedConnType = "-";
                    _isPrinterOnline = false;

                    if (DotSidebarPrinter != null) DotSidebarPrinter.Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                    if (BorderTopPrinterStatus != null) BorderTopPrinterStatus.ToolTip = BarcodePrint.Services.LocalizationService.Instance["Loc_ffe055d1"];

                    TxtSidePrinterName.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_7221932c"];
                    TxtSidePrinterPort.Text = BarcodePrint.Services.LocalizationService.Instance["UI_f64912d2"];
                    TxtSidePrinterStatusText.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_0b965d57"];
                    TxtSidePrinterStatusText.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                }
            }
            catch (Exception ex)
            {
                _isPrinterOnline = false;
                if (DotSidebarPrinter != null) DotSidebarPrinter.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                if (BorderTopPrinterStatus != null) BorderTopPrinterStatus.ToolTip = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_7fd6f437"], ex.Message);
                TxtSidePrinterStatusText.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_13a68106"];
                TxtSidePrinterStatusText.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                Debug.WriteLine($"[StartWindow] CheckCurrentPrinterStatus Error: {ex.Message}");
            }
            finally
            {
                _isCheckingDashboardPrinter = false;
                if (_recheckDashboardPrinterRequested)
                {
                    _recheckDashboardPrinterRequested = false;
                    _ = CheckCurrentPrinterStatusAsync(silent: false, force: false);
                }
            }
        }

        private void LoadRecentInfo()
        {
            try
            {
                var settings = AppSettings.Default;

                var recentList = settings.RecentWorks ?? new System.Collections.Generic.List<RecentWorkItem>();

                // 기존 설정 파일 호환: 리스트는 비었지만 이전 규격이 있는 경우
                if (recentList.Count == 0 && settings.PaperWidth > 0 && settings.PaperHeight > 0 && settings.HasRecentWork)
                {
                    settings.AddRecentWork("이전 작업 이어서 하기", settings.PaperWidth, settings.PaperHeight);
                    recentList = settings.RecentWorks ?? new System.Collections.Generic.List<RecentWorkItem>();
                }

                if (recentList.Count == 0)
                {
                    if (CardRecentEmpty != null) CardRecentEmpty.Visibility = Visibility.Visible;
                    if (BtnRecent0 != null) BtnRecent0.Visibility = Visibility.Collapsed;
                    if (BtnRecent1 != null) BtnRecent1.Visibility = Visibility.Collapsed;
                    if (BtnRecent2 != null) BtnRecent2.Visibility = Visibility.Collapsed;
                    if (BtnRecent3 != null) BtnRecent3.Visibility = Visibility.Collapsed;
                    return;
                }

                if (CardRecentEmpty != null) CardRecentEmpty.Visibility = Visibility.Collapsed;

                Button[] buttons = new[] { BtnRecent0, BtnRecent1, BtnRecent2, BtnRecent3 };
                TextBlock[] titles = new[] { TxtRecentTitle0, TxtRecentTitle1, TxtRecentTitle2, TxtRecentTitle3 };
                TextBlock[] sizes = new[] { TxtRecentSize0, TxtRecentSize1, TxtRecentSize2, TxtRecentSize3 };
                TextBlock[] subtitles = new[] { TxtRecentSubtitle0, TxtRecentSubtitle1, TxtRecentSubtitle2, TxtRecentSubtitle3 };

                for (int i = 0; i < 4; i++)
                {
                    if (buttons[i] == null) continue;

                    if (i < recentList.Count)
                    {
                        var item = recentList[i];
                        int elemCount = -1;
                        string tplPaperType = item.PaperType;
                        if (!string.IsNullOrEmpty(item.TemplateFilePath) && File.Exists(item.TemplateFilePath))
                        {
                            try
                            {
                                var tpl = LabelTemplateModel.LoadFromFile(item.TemplateFilePath);
                                if (tpl != null)
                                {
                                    elemCount = tpl.Elements != null ? tpl.Elements.Count : 0;
                                    if (!string.IsNullOrEmpty(tpl.PaperType)) tplPaperType = tpl.PaperType;
                                    if (tpl.WidthMm > 0 && tpl.HeightMm > 0)
                                    {
                                        int actualW = (int)Math.Round(tpl.WidthMm);
                                        int actualH = (int)Math.Round(tpl.HeightMm);
                                        if (item.Width != actualW || item.Height != actualH || item.Rotation != tpl.Rotation)
                                        {
                                            item.Width = actualW;
                                            item.Height = actualH;
                                            item.Rotation = tpl.Rotation;
                                        }
                                    }
                                }
                            }
                            catch { }
                        }

                        int dispW = (item.Rotation == 90 || item.Rotation == 270) ? item.Height : item.Width;
                        int dispH = (item.Rotation == 90 || item.Rotation == 270) ? item.Width : item.Height;
                        if (!string.IsNullOrEmpty(item.Title) &&
                            System.Text.RegularExpressions.Regex.IsMatch(item.Title, @"^라벨\s+\d+×\d+\s*mm$"))
                        {
                            item.Title = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_24ffd607"], dispW, dispH);
                        }

                        buttons[i].Visibility = Visibility.Visible;
                        if (titles[i] != null) titles[i].Text = !string.IsNullOrEmpty(item.Title) ? item.Title : $"{BarcodePrint.Services.LocalizationService.Instance["RuntimeLabelPrefix"]} {dispW}×{dispH} mm";
                        if (sizes[i] != null) sizes[i].Text = $"{dispW}×{dispH} mm";
                        if (subtitles[i] != null)
                        {
                            string elemFmt = BarcodePrint.Services.LocalizationService.Instance["RuntimeElementsFmt"];
                            string meta = elemCount >= 0 ? $"{string.Format(elemFmt, elemCount)} · {tplPaperType ?? "GAP"}" : (tplPaperType ?? "GAP");
                            subtitles[i].Text = !string.IsNullOrEmpty(item.LastModified)
                                ? $"{meta} · {item.LastModified}"
                                : $"{meta} · 편집 이어서 하기";
                        }
                    }
                    else
                    {
                        buttons[i].Visibility = Visibility.Collapsed;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoadRecentInfo Error: {ex.Message}");
                if (CardRecentEmpty != null) CardRecentEmpty.Visibility = Visibility.Visible;
                if (BtnRecent0 != null) BtnRecent0.Visibility = Visibility.Collapsed;
                if (BtnRecent1 != null) BtnRecent1.Visibility = Visibility.Collapsed;
                if (BtnRecent2 != null) BtnRecent2.Visibility = Visibility.Collapsed;
                if (BtnRecent3 != null) BtnRecent3.Visibility = Visibility.Collapsed;
            }
        }

        #region Event Handlers

        private void OnPrinterBadgeClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenPrinterSetupWizard();
        }

        #region Official Website & Supplies Store Navigation

        private void OnOfficialSiteClick(object sender, RoutedEventArgs e)
        {
            OpenOfficialSiteUrl();
        }

        private void OnOfficialSiteClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenOfficialSiteUrl();
        }

        private void OpenOfficialSiteUrl()
        {
            try
            {
                // 한국 Xprinter 공식 홈페이지 (기본: https://xprinter.co.kr)
                string url = AppSettings.Default.OfficialWebsiteUrl;
                if (string.IsNullOrWhiteSpace(url)) url = "https://xprinter.co.kr";
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_5c979911"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnSuppliesStoreClick(object sender, RoutedEventArgs e)
        {
            OpenSuppliesStoreUrl();
        }

        private void OnSuppliesStoreClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenSuppliesStoreUrl();
        }

        public void OpenSuppliesStoreUrl()
        {
            try
            {
                // 정품 소모품 몰 / 배너 링크 URL
                string url = AppSettings.Default.SuppliesStoreUrl;
                if (string.IsNullOrWhiteSpace(url))
                {
                    url = "https://smartstore.naver.com/xprinter/category/61ccd82fe17043f59401bbfb6802fcc9?cp=1";
                }
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_f613c3d8"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        // 기존 이벤트 핸들러 호환성 유지
        private void OnStoreLinkClick(object sender, RoutedEventArgs e)
        {
            OpenSuppliesStoreUrl();
        }

        private void OnStoreLinkClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenSuppliesStoreUrl();
        }

        private void OpenStoreUrl()
        {
            OpenSuppliesStoreUrl();
        }

        #endregion

        private async void OnRefreshPrinterClick(object sender, RoutedEventArgs e)
        {
            await CheckCurrentPrinterStatusAsync();
            MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_b4bdfb5c"], BarcodePrint.Services.LocalizationService.Instance["Loc_2cfb25dc"], MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OnQuickFeedClick(object sender, RoutedEventArgs e)
        {
            if (!_isPrinterOnline || string.IsNullOrEmpty(_detectedPrinterName))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_8f053f2b"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                // TSPL 피드 1장 급지
                bool ok = PrinterHelper.SendStringToPrinter(_detectedPrinterName, "FORMFEED\r\n");
                if (!ok)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_ebbc6d89"], BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2380f59c"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnQuickHomeClick(object sender, RoutedEventArgs e)
        {
            if (!_isPrinterOnline || string.IsNullOrEmpty(_detectedPrinterName))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_25dd8db8"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                // TSPL 라벨 첫 시작점 정렬 (HOME)
                bool ok = PrinterHelper.SendStringToPrinter(_detectedPrinterName, "HOME\r\n");
                if (!ok)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_82429649"], BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_49f4fb87"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnQuickCalibrateClick(object sender, RoutedEventArgs e)
        {
            if (!_isPrinterOnline || string.IsNullOrEmpty(_detectedPrinterName))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_25dd8db8"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                // 안드로이드 TsplImageBuilder 표준 센서 보정: GAP 2mm 설정 -> CLS -> GAPDETECT 단일 수행 (중복 AUTODETECT 및 HOME 제거)
                string cmd = "GAP 2 mm,0 mm\r\nCLS\r\nGAPDETECT\r\n";
                bool ok = PrinterHelper.SendStringToPrinter(_detectedPrinterName, cmd);
                if (ok)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_0de6ea01"], BarcodePrint.Services.LocalizationService.Instance["Loc_a3409825"], MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_e83c247d"], BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2f9e7b98"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnQuickSelfTestClick(object sender, RoutedEventArgs e)
        {
            if (!_isPrinterOnline || string.IsNullOrEmpty(_detectedPrinterName))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_8f053f2b"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var res = MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_992d613a"], _detectedPrinterName), BarcodePrint.Services.LocalizationService.Instance["Loc_d8493a55"], MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return;

            try
            {
                // 안드로이드 TsplImageBuilder.buildSelfTestCommand() 일치: SELFTEST\r\n
                bool ok = PrinterHelper.SendStringToPrinter(_detectedPrinterName, "SELFTEST\r\n");
                if (ok)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_d080b269"], BarcodePrint.Services.LocalizationService.Instance["Loc_4ed1c7b4"], MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_c6bda514"], BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_ba9d7434"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void OnQuickPrinterInfoClick(object sender, RoutedEventArgs e)
        {
            if (!_isPrinterOnline || string.IsNullOrEmpty(_detectedPrinterName))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_25dd8db8"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var prevCursor = System.Windows.Input.Mouse.OverrideCursor;
            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
            try
            {
                var svc = new BarcodePrint.Services.PrinterService();
                // 전체 프린터 목록 전수조사(GetVerifiedPrinters)를 건너뛰고 이미 감지된 포트 정보 직접 주입으로 즉시 조회 (초고속)
                var cachedPrinters = new System.Collections.Generic.List<BarcodePrint.Model.UsbPrinterInfo>
                {
                    new BarcodePrint.Model.UsbPrinterInfo
                    {
                        Name = _detectedPrinterName,
                        PortName = _detectedPortName,
                        Type = _detectedConnType
                    }
                };
                var details = await System.Threading.Tasks.Task.Run(() => svc.GetPrinterHardwareDetails(_detectedPrinterName, cachedPrinters));

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[🖨️ {_detectedPrinterName} 하드웨어 상세 정보]");
                sb.AppendLine($"• 연결 포트: {_detectedPortName} ({_detectedConnType})");
                sb.AppendLine();
                foreach (var kv in details)
                {
                    sb.AppendLine($"• {kv.Key} : {kv.Value}");
                }

                System.Windows.Input.Mouse.OverrideCursor = prevCursor;
                MessageBox.Show(sb.ToString(), BarcodePrint.Services.LocalizationService.Instance["Loc_00566ab4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.Input.Mouse.OverrideCursor = prevCursor;
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_7110f177"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                System.Windows.Input.Mouse.OverrideCursor = prevCursor;
            }
        }

        private void NavigateToEditor(WpfMainWindow mainWindow)
        {
            var prevCursor = System.Windows.Input.Mouse.OverrideCursor;
            try
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                if (mainWindow == null)
                {
                    throw new InvalidOperationException("편집 화면 창(WpfMainWindow)이 정상적으로 생성되지 않았습니다.");
                }
                if (mainWindow.DataContext == null)
                {
                    BarcodePrint.Services.CrashLogger.LogInfo("StartWindow.NavigateToEditor", "DataContext was null on WpfMainWindow; attaching new MainViewModel fallback.");
                    mainWindow.DataContext = new MainViewModel();
                }

                mainWindow.DashboardWindow = this;
                WindowLocationHelper.TransitionToWindow(this, mainWindow, hideInsteadOfClose: true);
            }
            catch (Exception ex)
            {
                BarcodePrint.Services.CrashLogger.LogException("StartWindow.NavigateToEditor", ex);
                try
                {
                    if (!this.IsVisible) this.Show();
                    this.Activate();
                }
                catch { }
                BarcodePrint.Services.CrashLogger.ShowCrashAlert("편집 화면 전환 오류", ex);
            }
            finally
            {
                System.Windows.Input.Mouse.OverrideCursor = prevCursor;
            }
        }

        public void RefreshDashboard()
        {
            LoadRecentInfo();
            LoadSavedDocsInfo();
            CheckCurrentPrinterStatus();
            System.ComponentModel.PropertyChangedEventHandler themeHandler = (ts, te) =>
            {
                if (te.PropertyName == nameof(BarcodePrint.Services.ThemeService.IsDarkTheme))
                {
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        ApplyBannerThemeToWebBrowser(QuickToolsWebBrowser, isSidebar: false);
                        ApplyBannerThemeToWebBrowser(SidebarWebBrowser, isSidebar: true);
                    }));
                }
            };
            BarcodePrint.Services.ThemeService.Instance.PropertyChanged += themeHandler;
            System.ComponentModel.PropertyChangedEventHandler langHandler = (ls, le) =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    ApplyBannerThemeToWebBrowser(QuickToolsWebBrowser, isSidebar: false);
                    ApplyBannerThemeToWebBrowser(SidebarWebBrowser, isSidebar: true);
                }));
            };
            BarcodePrint.Services.LocalizationService.Instance.PropertyChanged += langHandler;
            this.Closed += (cs, ce) =>
            {
                BarcodePrint.Services.ThemeService.Instance.PropertyChanged -= themeHandler;
                BarcodePrint.Services.LocalizationService.Instance.PropertyChanged -= langHandler;
            };
        }

        private void OnHeroStudioClick(object sender, MouseButtonEventArgs e)
        {
            OnNewTemplateClick(sender, e);
        }

        private void OnNewTemplateClick(object sender, RoutedEventArgs e)
        {
            var settings = AppSettings.Default;
            var wizard = new LabelSetupWizardDialog(settings.PaperWidth, settings.PaperHeight);
            wizard.Owner = this;
            if (wizard.ShowDialog() == true)
            {
                var mainWindow = new WpfMainWindow(
                    wizard.SelectedWidth, wizard.SelectedHeight, wizard.SelectedPaperType, wizard.SelectedRotation,
                    wizard.SelectedColumns, wizard.SelectedRows, wizard.SelectedMarginLeft, wizard.SelectedMarginRight,
                    wizard.SelectedColumnGap, wizard.SelectedRowGap, wizard.SelectedUseRibbon);
                NavigateToEditor(mainWindow);
            }
            else
            {
                // 마법사에서 프리셋을 변경한 후 취소했더라도 메인 프리셋 UI 동기화
                LoadPresets();
            }
        }

        private void LoadSavedDocsInfo()
        {
            try
            {
                var savedList = (AppSettings.Default.RecentSavedDocs ?? new System.Collections.Generic.List<RecentWorkItem>())
                    .Where(x => x != null && !string.IsNullOrEmpty(x.TemplateFilePath) && File.Exists(x.TemplateFilePath))
                    .Take(4)
                    .ToList();

                Button[] buttons = new[] { BtnSaved0, BtnSaved1, BtnSaved2, BtnSaved3 };
                TextBlock[] titles = new[] { TxtSavedTitle0, TxtSavedTitle1, TxtSavedTitle2, TxtSavedTitle3 };
                TextBlock[] sizes = new[] { TxtSavedSize0, TxtSavedSize1, TxtSavedSize2, TxtSavedSize3 };
                TextBlock[] subs = new[] { TxtSavedSubtitle0, TxtSavedSubtitle1, TxtSavedSubtitle2, TxtSavedSubtitle3 };

                if (savedList.Count == 0)
                {
                    if (CardSavedEmpty != null) CardSavedEmpty.Visibility = Visibility.Visible;
                    foreach (var b in buttons) if (b != null) b.Visibility = Visibility.Collapsed;
                    return;
                }

                if (CardSavedEmpty != null) CardSavedEmpty.Visibility = Visibility.Collapsed;
                for (int i = 0; i < 4; i++)
                {
                    if (buttons[i] == null) continue;
                    if (i < savedList.Count)
                    {
                        var item = savedList[i];
                        buttons[i].Visibility = Visibility.Visible;
                        if (titles[i] != null) titles[i].Text = item.Title;
                        if (sizes[i] != null) sizes[i].Text = $"{item.Width}×{item.Height} mm";
                        if (subs[i] != null) subs[i].Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_13741cdc"], item.LastModified);
                        buttons[i].ToolTip = item.TemplateFilePath;
                    }
                    else
                    {
                        buttons[i].Visibility = Visibility.Collapsed;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoadSavedDocsInfo Error: {ex.Message}");
            }
        }

        private void OnSavedDocClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int index))
            {
                var savedList = (AppSettings.Default.RecentSavedDocs ?? new System.Collections.Generic.List<RecentWorkItem>())
                    .Where(x => x != null && !string.IsNullOrEmpty(x.TemplateFilePath) && File.Exists(x.TemplateFilePath))
                    .Take(4)
                    .ToList();

                if (index >= 0 && index < savedList.Count)
                {
                    OpenRecentWorkItem(savedList[index]);
                }
            }
        }

        private void OnRecentCardClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int index))
            {
                var settings = AppSettings.Default;
                if (settings.RecentWorks != null && index >= 0 && index < settings.RecentWorks.Count)
                {
                    OpenRecentWorkItem(settings.RecentWorks[index]);
                    return;
                }
            }

            // 폴백: 기본 이전 작업 열기
            OnRecentTemplateClick(sender, e);
        }

        private void OpenRecentWorkItem(RecentWorkItem item)
        {
            if (item == null) return;

            var settings = AppSettings.Default;
            bool isSameAsCurrentSettingsPaper = (settings.PaperWidth == item.Width && settings.PaperHeight == item.Height);
            string templatePath = item.TemplateFilePath;

            // TemplateFilePath가 비어있거나 파일이 없는 경우(구버전 이력 호환), 스냅샷 및 자동백업 파일에서 탐색
            if (string.IsNullOrEmpty(templatePath) || !System.IO.File.Exists(templatePath))
            {
                string infoDir = AppDataPathHelper.WritableInfoDirectory;
                string recentDir = AppDataPathHelper.RecentWorksDirectory;
                if (Directory.Exists(recentDir))
                {
                    string pType = item.PaperType ?? "GAP";
                    string patternExact = $"*_{item.Width}x{item.Height}_{pType}_{item.Rotation}.lbm";
                    string patternSize = $"*_{item.Width}x{item.Height}_*.lbm";

                    var matchFiles = Directory.GetFiles(recentDir, patternExact);
                    if (matchFiles.Length == 0)
                    {
                        matchFiles = Directory.GetFiles(recentDir, patternSize);
                    }
                    if (matchFiles.Length > 0)
                    {
                        templatePath = matchFiles
                            .OrderByDescending(f => File.GetLastWriteTime(f))
                            .First();
                    }
                }

                // RecentWorks 폴더에 없으면 autosave_template.lbm의 규격 일치 여부 확인
                if (string.IsNullOrEmpty(templatePath) || !System.IO.File.Exists(templatePath))
                {
                    string autoSavePath = Path.Combine(infoDir, "autosave_template.lbm");
                    if (File.Exists(autoSavePath))
                    {
                        var autoLoaded = LabelTemplateModel.LoadFromFile(autoSavePath);
                        if (autoLoaded != null)
                        {
                            int aw = (int)Math.Round(autoLoaded.WidthMm);
                            int ah = (int)Math.Round(autoLoaded.HeightMm);
                            if ((aw == item.Width && ah == item.Height) || (aw == item.Height && ah == item.Width))
                            {
                                templatePath = autoSavePath;
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(templatePath) && System.IO.File.Exists(templatePath))
            {
                var mainWindow = new WpfMainWindow();
                if (mainWindow.DataContext is MainViewModel vm)
                {
                    vm.LoadTemplateFromFile(templatePath, item.Title);
                }
                NavigateToEditor(mainWindow);
            }
            else if (isSameAsCurrentSettingsPaper)
            {
                // 마지막으로 작업하던 규격이 AppSettings(1~8열 설정)에 남아있는 경우 초기화하지 않고 그대로 복원 후 스냅샷 생성
                var mainWindow = new WpfMainWindow();
                if (mainWindow.DataContext is MainViewModel vm)
                {
                    vm.InitializeDefaultTemplateFromCurrentSettings();
                    vm.SaveSettingsSilently();
                    vm.UpdatePreview();
                }
                NavigateToEditor(mainWindow);
            }
            else
            {
                var mainWindow = new WpfMainWindow(item.Width, item.Height, item.PaperType, item.Rotation);
                NavigateToEditor(mainWindow);
            }
        }

        private void OnRecentTemplateClick(object sender, RoutedEventArgs e)
        {
            var settings = AppSettings.Default;
            if (settings.RecentWorks != null && settings.RecentWorks.Count > 0)
            {
                OpenRecentWorkItem(settings.RecentWorks[0]);
                return;
            }
            var mainWindow = new WpfMainWindow();
            NavigateToEditor(mainWindow);
        }

        private void OnLoadTemplateClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "저장된 라벨 서식 템플릿 열기",
                Filter = "LabelMaster 템플릿 (*.lbm)|*.lbm|JSON 파일 (*.json)|*.json|모든 파일 (*.*)|*.*"
            };

            if (dlg.ShowDialog(this) == true)
            {
                var mainWindow = new WpfMainWindow();
                if (mainWindow.DataContext is MainViewModel vm)
                {
                    vm.LoadTemplateFromFile(dlg.FileName);
                    var settings = AppSettings.Default;
                    string templateTitle = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                    string paperType = vm.CurrentTemplate?.PaperType ?? "GAP";
                    int rot = vm.CurrentTemplate?.Rotation ?? vm.LabelRotationAngle;
                    settings.AddRecentWork(templateTitle, (int)vm.PaperWidth, (int)vm.PaperHeight, paperType, rot, dlg.FileName);
                    settings.AddRecentSavedDoc(templateTitle, (int)vm.PaperWidth, (int)vm.PaperHeight, paperType, rot, dlg.FileName);
                }
                NavigateToEditor(mainWindow);
            }
        }

        private void OnPdfPrintClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "인쇄할 PDF 송장 또는 문서 선택",
                Filter = "PDF 문서 (*.pdf)|*.pdf|이미지 파일 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|모든 파일 (*.*)|*.*"
            };

            if (dlg.ShowDialog(this) == true)
            {
                string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                if (ext == ".pdf")
                {
                    var pdfDialog = new PdfPrintDialog(dlg.FileName, 100, 100, (tempPng, w, h) =>
                    {
                        var mainWindow = new WpfMainWindow();
                        if (mainWindow.DataContext is MainViewModel vm)
                        {
                            vm.ImportImageFile(tempPng);
                        }
                        NavigateToEditor(mainWindow);
                    });
                    pdfDialog.Owner = this;
                    pdfDialog.ShowDialog();
                }
                else
                {
                    var mainWindow = new WpfMainWindow();
                    if (mainWindow.DataContext is MainViewModel vm)
                    {
                        vm.ImportImageFile(dlg.FileName);
                    }
                    NavigateToEditor(mainWindow);
                }
            }
        }

        private void OnPrinterSetupWizardClick(object sender, RoutedEventArgs e)
        {
            OpenPrinterSetupWizard();
        }

        private void OpenPrinterSetupWizard()
        {
            var wizard = new PrinterSetupWizardDialog();
            wizard.Owner = this;
            wizard.ShowDialog();
            CheckCurrentPrinterStatus();
            System.ComponentModel.PropertyChangedEventHandler themeHandler = (ts, te) =>
            {
                if (te.PropertyName == nameof(BarcodePrint.Services.ThemeService.IsDarkTheme))
                {
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        ApplyBannerThemeToWebBrowser(QuickToolsWebBrowser, isSidebar: false);
                        ApplyBannerThemeToWebBrowser(SidebarWebBrowser, isSidebar: true);
                    }));
                }
            };
            BarcodePrint.Services.ThemeService.Instance.PropertyChanged += themeHandler;
            System.ComponentModel.PropertyChangedEventHandler langHandler = (ls, le) =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    ApplyBannerThemeToWebBrowser(QuickToolsWebBrowser, isSidebar: false);
                    ApplyBannerThemeToWebBrowser(SidebarWebBrowser, isSidebar: true);
                }));
            };
            BarcodePrint.Services.LocalizationService.Instance.PropertyChanged += langHandler;
            this.Closed += (cs, ce) =>
            {
                BarcodePrint.Services.ThemeService.Instance.PropertyChanged -= themeHandler;
                BarcodePrint.Services.LocalizationService.Instance.PropertyChanged -= langHandler;
            };
            LoadRecentInfo();
        }

        private void OnProgramSettingsClick(object sender, RoutedEventArgs e)
        {
            var dlg = new ProgramSettingsWindow();
            dlg.Owner = this;
            dlg.ShowDialog();
        }

        private void OnUserManualClick(object sender, RoutedEventArgs e)
        {
            BarcodePrint.Services.EmbeddedDocsService.OpenUserManual();
        }

        private void OnTroubleshootingGuideClick(object sender, RoutedEventArgs e)
        {
            var dlg = new TroubleshootingGuideWindow();
            dlg.Owner = this;
            dlg.ShowDialog();
        }

        private void OnAboutClick(object sender, RoutedEventArgs e)
        {
            var about = new AboutWindow();
            about.Owner = this;
            about.ShowDialog();
        }

        private void OnOpenPrinterSettingsClick(object sender, RoutedEventArgs e)
        {
            OpenPrinterSettings();
        }

        private void OnOpenPrinterSettingsClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenPrinterSettings();
        }

        private void OpenPrinterSettings()
        {
            try
            {
                var vm = new MainViewModel();

                // 1. 대시보드(사이드바)에서 감지된 연결 방식과 설정창 탭 강제 일치
                if (!string.IsNullOrEmpty(_detectedConnType))
                {
                    if (_detectedConnType.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase) || _detectedConnType.Equals("BT", StringComparison.OrdinalIgnoreCase))
                        vm.SelectedConnectionType = "BT";
                    else if (_detectedConnType.Equals("LAN", StringComparison.OrdinalIgnoreCase) || _detectedConnType.Equals("Network", StringComparison.OrdinalIgnoreCase))
                        vm.SelectedConnectionType = "LAN";
                    else if (_detectedConnType.Equals("USB", StringComparison.OrdinalIgnoreCase))
                        vm.SelectedConnectionType = "USB";
                    else
                        vm.SelectedConnectionType = "ALL";
                }

                // 2. 대시보드에서 감지된 프린터 선택 즉시 반영 (동기 WMI 조회 없이 창 즉시 표시, 목록은 비동기 갱신)
                if (!string.IsNullOrEmpty(_detectedPrinterName))
                {
                    string cleanDet = _detectedPrinterName.Replace("[블루투스]", "").Replace("[네트워크]", "").Trim();
                    var matched = vm.AvailablePrinters.FirstOrDefault(p =>
                        p.Replace("[블루투스]", "").Replace("[네트워크]", "").Trim().Equals(cleanDet, StringComparison.OrdinalIgnoreCase));

                    string finalName = matched ?? _detectedPrinterName;
                    if (!vm.AvailablePrinters.Contains(finalName))
                    {
                        vm.AvailablePrinters.Add(finalName);
                    }
                    vm.SelectedPrinterName = finalName;
                    vm.TargetPrinterName = finalName;
                }

                var win = new PrinterSettingsWindow
                {
                    DataContext = vm,
                    Owner = this
                };
                win.ShowDialog();
                vm.StopRealtimeStatusMonitoring();

                string latestPrinter = !string.IsNullOrEmpty(AppSettings.Default.LastSelectedPrinterName)
                    ? AppSettings.Default.LastSelectedPrinterName
                    : vm.SelectedPrinterName;
                if (!string.IsNullOrEmpty(latestPrinter))
                {
                    _detectedPrinterName = latestPrinter;
                    if (TxtSidePrinterName != null) TxtSidePrinterName.Text = latestPrinter;
                    if (TxtSidePrinterStatusText != null) TxtSidePrinterStatusText.Text = BarcodePrint.Services.LocalizationService.Instance["UI_0309a18e"];
                }

                CheckCurrentPrinterStatus(force: true);
                LoadRecentInfo();
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_08de9673"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #region Preset Label Handlers (동적 편집 및 기본값 복원 지원)

        private void LoadPresets()
        {
            try
            {
                var settings = AppSettings.Default;
                _presets = settings.FavoritePresets ?? AppSettings.GetDefaultPresets();
                if (_presets.Count < 4)
                {
                    _presets = AppSettings.GetDefaultPresets();
                }
                UpdatePresetCardUI();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartWindow] LoadPresets Error: {ex.Message}");
                _presets = AppSettings.GetDefaultPresets();
                UpdatePresetCardUI();
            }
        }

        private void UpdatePresetCardUI()
        {
            // 규격 라벨 목록이 다이얼로그(PresetSelectDialog)로 분리되어 메인 화면 직접 바인딩 불필요
        }

        #region Quick Tools HTML WebBrowser Integration

        private void SetBrowserEmulationMode()
        {
            try
            {
                string appName = AppDomain.CurrentDomain.FriendlyName;
                if (!appName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    appName += ".exe";
                }
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION"))
                {
                    if (key != null)
                    {
                        key.SetValue(appName, 11001, RegistryValueKind.DWord);
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// 창 크기나 대시보드 너비 변경 시 배너 및 카드들의 높이를 황금 비율로 동적 스케일링합니다.
        /// </summary>
        private void OnDashboardSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged || e.HeightChanged)
            {
                AdjustResponsiveLayout(e.NewSize.Width, e.NewSize.Height);
            }
        }

        private void AdjustResponsiveLayout(double actualWidth, double actualHeight = 0)
        {
            try
            {
                if (actualWidth <= 0) return;

                // ScrollViewer 좌우 마진(24 * 2 = 48px) 제외, MaxWidth 1550 제약 반영
                double availableWidth = Math.Max(700, Math.Min(1550, actualWidth - 48));

                // 4분할 슬롯 1개당 가로 너비
                double slotWidth = availableWidth / 4.0;

                // 하단 고정 배너 높이(115~145px)와 최근 작업 카드 높이(105~132px)를 뷰포트 크기에 맞춰 조절
                double maxBannerByHeight = actualHeight > 0 ? Math.Max(110, actualHeight - 360) : 135;
                double targetBannerHeight = Math.Min(maxBannerByHeight, Math.Max(115, Math.Min(145, slotWidth * 0.40 + 10)));

                if (QuickToolsHtmlBorder != null)
                {
                    QuickToolsHtmlBorder.Height = targetBannerHeight;
                }
                if (QuickToolsWebBrowser != null)
                {
                    QuickToolsWebBrowser.Height = targetBannerHeight;
                }

                // [최근 작업 내역 카드 높이]: 108px ~ 136px
                double targetCardHeight = Math.Max(108, Math.Min(136, slotWidth * 0.35 + 24));
                if (GridRecentEmpty != null) GridRecentEmpty.Height = targetCardHeight;
                if (GridRecent0 != null) GridRecent0.Height = targetCardHeight;
                if (GridRecent1 != null) GridRecent1.Height = targetCardHeight;
                if (GridRecent2 != null) GridRecent2.Height = targetCardHeight;
                if (GridRecent3 != null) GridRecent3.Height = targetCardHeight;

                if (SavedDocsSection != null && actualHeight > 0)
                {
                    bool isAddonActiveOrTransitioning = _activeHostedAddonWindow != null
                        || (AddonHostBorder != null && AddonHostBorder.Visibility == Visibility.Visible)
                        || (QuickToolsHtmlBorder != null && QuickToolsHtmlBorder.Visibility != Visibility.Visible);
                    if (!isAddonActiveOrTransitioning)
                    {
                        SavedDocsSection.Visibility = actualHeight >= 590 ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartWindow] AdjustResponsiveLayout Error: {ex.Message}");
            }
        }

        // 현재 활성화된 배너 URL/경로 (내부 로드 허용 판정용)
        // 항상 고정된 원격 공지/배너 웹페이지 URL 및 파일명
        private const string FIXED_BANNER_URL = "https://pub-50e160c2ce5d41f6a4e2edcf7267f555.r2.dev/banner.html";
        private string _activeBannerBaseUrl = "";
        private static readonly System.Net.Http.HttpClient _bannerProbeClient = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMilliseconds(2500) };
        private bool _isMainBannerOffline = false;
        private bool _isSidebarBannerOffline = false;
        private int _mainBannerLoadSeq = 0;
        private int _sidebarBannerLoadSeq = 0;

        private static async System.Threading.Tasks.Task<bool> ProbeBannerReachableAsync(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            try
            {
                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                {
                    return false;
                }

                using (var headReq = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Head, url))
                using (var headRes = await _bannerProbeClient.SendAsync(headReq, System.Net.Http.HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    if (headRes.IsSuccessStatusCode) return true;
                    if (headRes.StatusCode != System.Net.HttpStatusCode.MethodNotAllowed &&
                        headRes.StatusCode != System.Net.HttpStatusCode.NotImplemented)
                    {
                        return false;
                    }
                }

                using (var getReq = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url))
                using (var getRes = await _bannerProbeClient.SendAsync(getReq, System.Net.Http.HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    return getRes.IsSuccessStatusCode;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string GetLocalizedBannerString(string key, string fallback)
        {
            string val = BarcodePrint.Services.LocalizationService.Instance[key];
            return string.IsNullOrWhiteSpace(val) ? fallback : val;
        }

        private static string BuildOfflineMainBannerHtml()
        {
            bool isDark = BarcodePrint.Services.ThemeService.Instance.IsDarkTheme;
            string pageBg = isDark ? "#0F172A" : "#F8FAFC";
            string cardBg = isDark
                ? "linear-gradient(135deg, #162033 0%, #1E293B 100%)"
                : "linear-gradient(135deg, #F8FAFC 0%, #EFF6FF 100%)";
            string cardBorder = isDark ? "#334155" : "#DBEAFE";
            string iconBg = isDark ? "#1E3A5F" : "#DBEAFE";
            string iconStroke = isDark ? "#38BDF8" : "#2563EB";
            string titleColor = isDark ? "#F1F5F9" : "#0F172A";
            string subColor = isDark ? "#94A3B8" : "#475569";
            string badgeBg = isDark ? "#0F2942" : "#FFFFFF";
            string badgeBorder = isDark ? "#1E40AF" : "#BFDBFE";
            string badgeText = isDark ? "#7DD3FC" : "#1D4ED8";
            string dotColor = isDark ? "#34D399" : "#10B981";

            string badge = System.Net.WebUtility.HtmlEncode(GetLocalizedBannerString("OfflineBannerBadge", "Offline Ready"));
            string title = System.Net.WebUtility.HtmlEncode(GetLocalizedBannerString("OfflineBannerMainTitle", "All label design & printing features work offline"));
            string sub = System.Net.WebUtility.HtmlEncode(GetLocalizedBannerString("OfflineBannerMainSub", "USB, Network & Bluetooth printing, Excel batch print, and PDF print are ready without internet."));

            return $@"<!DOCTYPE html>
<html>
<head>
    <meta charset=""UTF-8"">
    <meta http-equiv=""X-UA-Compatible"" content=""IE=edge"">
    <style>
        * {{ box-sizing: border-box; margin: 0; padding: 0; }}
        html, body {{
            width: 100%; height: 100%; overflow: hidden;
            background: {pageBg};
            font-family: 'Segoe UI', 'Malgun Gothic', sans-serif;
            -webkit-user-select: none; user-select: none;
        }}
        .card {{
            width: 100%; height: 100%;
            display: table; table-layout: fixed;
            border-radius: 12px;
            background: {cardBg};
            border: 1px solid {cardBorder};
            padding: 0 20px;
        }}
        .cell {{ display: table-cell; vertical-align: middle; }}
        .cell-icon {{ width: 58px; }}
        .icon-box {{
            width: 44px; height: 44px; border-radius: 11px;
            background: {iconBg}; border: 1px solid {cardBorder};
            text-align: center; line-height: 44px;
        }}
        .icon-box svg {{ vertical-align: middle; margin-top: -3px; }}
        .cell-text {{ padding: 0 14px 0 4px; }}
        .title {{
            font-size: 14px; font-weight: 700; color: {titleColor};
            line-height: 1.35; margin-bottom: 4px;
            white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
        }}
        .sub {{
            font-size: 11.5px; color: {subColor};
            line-height: 1.45;
            max-height: 34px; overflow: hidden;
        }}
        .cell-badge {{ width: 152px; text-align: right; }}
        .badge {{
            display: inline-block;
            padding: 6px 12px; border-radius: 999px;
            background: {badgeBg}; border: 1px solid {badgeBorder};
            color: {badgeText}; font-size: 11px; font-weight: 700;
            white-space: nowrap;
        }}
        .dot {{
            display: inline-block; width: 7px; height: 7px;
            border-radius: 50%; background: {dotColor};
            margin-right: 6px; vertical-align: middle; margin-top: -1px;
        }}
    </style>
</head>
<body oncontextmenu=""return false;"">
    <div class=""card"">
        <div class=""cell cell-icon"">
            <div class=""icon-box"">
                <svg width=""22"" height=""22"" viewBox=""0 0 24 24"" fill=""none"" stroke=""{iconStroke}"" stroke-width=""2"" stroke-linecap=""round"" stroke-linejoin=""round"">
                    <path d=""M20.59 13.41l-7.17 7.17a2 2 0 0 1-2.83 0L2 12V2h10l8.59 8.59a2 2 0 0 1 0 2.82z""></path>
                    <line x1=""7"" y1=""7"" x2=""7.01"" y2=""7""></line>
                </svg>
            </div>
        </div>
        <div class=""cell cell-text"">
            <div class=""title"">{title}</div>
            <div class=""sub"">{sub}</div>
        </div>
        <div class=""cell cell-badge"">
            <span class=""badge""><span class=""dot""></span>{badge}</span>
        </div>
    </div>
</body>
</html>";
        }

        private static string BuildOfflineSidebarBannerHtml()
        {
            bool isDark = BarcodePrint.Services.ThemeService.Instance.IsDarkTheme;
            string pageBg = isDark ? "#1E293B" : "#FFFFFF";
            string cardBg = isDark
                ? "linear-gradient(160deg, #162033 0%, #1E293B 100%)"
                : "linear-gradient(160deg, #F8FAFC 0%, #EFF6FF 100%)";
            string cardBorder = isDark ? "#334155" : "#DBEAFE";
            string accentBar = isDark ? "#38BDF8" : "#2563EB";
            string iconBg = isDark ? "#1E3A5F" : "#DBEAFE";
            string titleColor = isDark ? "#F1F5F9" : "#0F172A";
            string subColor = isDark ? "#94A3B8" : "#475569";
            string tagBg = isDark ? "#0F2942" : "#FFFFFF";
            string tagBorder = isDark ? "#334155" : "#BFDBFE";
            string tagText = isDark ? "#7DD3FC" : "#1D4ED8";

            string title = System.Net.WebUtility.HtmlEncode(GetLocalizedBannerString("OfflineSidebarTitle", "LabelMaster Studio"));
            string sub = System.Net.WebUtility.HtmlEncode(GetLocalizedBannerString("OfflineSidebarSub", "Ready to print\neven without internet")).Replace("\n", "<br/>");
            string tag = System.Net.WebUtility.HtmlEncode(GetLocalizedBannerString("OfflineSidebarTag", "TSPL · Excel · PDF"));

            return $@"<!DOCTYPE html>
<html>
<head>
    <meta charset=""UTF-8"">
    <meta http-equiv=""X-UA-Compatible"" content=""IE=edge"">
    <style>
        * {{ box-sizing: border-box; margin: 0; padding: 0; }}
        html, body {{
            width: 100%; height: 100%; overflow: hidden;
            background: {pageBg};
            font-family: 'Segoe UI', 'Malgun Gothic', sans-serif;
            -webkit-user-select: none; user-select: none;
        }}
        .card {{
            width: 100%; height: 100%;
            border-radius: 10px;
            background: {cardBg};
            border: 1px solid {cardBorder};
            position: relative;
            display: table; table-layout: fixed;
        }}
        .top-bar {{
            position: absolute; top: 0; left: 0; right: 0; height: 3px;
            background: {accentBar};
        }}
        .inner {{
            display: table-cell; vertical-align: middle; text-align: center;
            padding: 10px 12px 8px 12px;
        }}
        .icon-circle {{
            width: 30px; height: 30px; border-radius: 8px;
            background: {iconBg}; border: 1px solid {cardBorder};
            margin: 0 auto 6px auto; line-height: 30px; text-align: center;
        }}
        .icon-circle svg {{ vertical-align: middle; margin-top: -2px; }}
        .title {{
            font-size: 12px; font-weight: 700; color: {titleColor};
            margin-bottom: 4px;
        }}
        .sub {{
            font-size: 10.5px; color: {subColor}; line-height: 1.38;
            margin-bottom: 8px;
        }}
        .tag {{
            display: inline-block; padding: 3px 9px; border-radius: 999px;
            background: {tagBg}; border: 1px solid {tagBorder};
            color: {tagText}; font-size: 10px; font-weight: 700;
            letter-spacing: 0.2px;
        }}
    </style>
</head>
<body oncontextmenu=""return false;"">
    <div class=""card"">
        <div class=""top-bar""></div>
        <div class=""inner"">
            <div class=""icon-circle"">
                <svg width=""16"" height=""16"" viewBox=""0 0 24 24"" fill=""none"" stroke=""{accentBar}"" stroke-width=""2.1"" stroke-linecap=""round"" stroke-linejoin=""round"">
                    <path d=""M20.59 13.41l-7.17 7.17a2 2 0 0 1-2.83 0L2 12V2h10l8.59 8.59a2 2 0 0 1 0 2.82z""></path>
                    <line x1=""7"" y1=""7"" x2=""7.01"" y2=""7""></line>
                </svg>
            </div>
            <div class=""title"">{title}</div>
            <div class=""sub"">{sub}</div>
            <span class=""tag"">{tag}</span>
        </div>
    </div>
</body>
</html>";
        }

        private void ShowOfflineQuickToolsBanner()
        {
            if (QuickToolsWebBrowser == null) return;
            _isMainBannerOffline = true;
            QuickToolsWebBrowser.NavigateToString(BuildOfflineMainBannerHtml());
        }

        private void ShowOfflineSidebarBanner()
        {
            if (SidebarWebBrowser == null) return;
            _isSidebarBannerOffline = true;
            SidebarWebBrowser.NavigateToString(BuildOfflineSidebarBannerHtml());
        }

        private async void LoadQuickToolsHtml(bool forceReload = false)
        {
            try
            {
                if (QuickToolsWebBrowser == null) return;

                // 항상 고정된 원격 배너 URL (banner.html) 로드
                string targetUrl = FIXED_BANNER_URL;

                // AppSettings에 사용자 지정 URL이 명시되어 있는 경우에만 오버라이드
                string cfgUrl = AppSettings.Default.QuickToolsBannerUrl?.Trim();
                if (!string.IsNullOrEmpty(cfgUrl) &&
                    (cfgUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     cfgUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    targetUrl = cfgUrl;
                }

                _activeBannerBaseUrl = targetUrl;
                string fullUrl = targetUrl;
                if (forceReload)
                {
                    fullUrl += (fullUrl.Contains("?") ? "&" : "?") + "t=" + DateTime.Now.Ticks;
                }

                int seq = ++_mainBannerLoadSeq;
                bool reachable = await ProbeBannerReachableAsync(fullUrl);
                if (seq != _mainBannerLoadSeq || QuickToolsWebBrowser == null) return;

                if (reachable)
                {
                    _isMainBannerOffline = false;
                    QuickToolsWebBrowser.Navigate(new Uri(fullUrl));
                }
                else
                {
                    ShowOfflineQuickToolsBanner();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartWindow] LoadQuickToolsHtml Error: {ex.Message}");
                ShowOfflineQuickToolsBanner();
            }
        }

        public void OnRefreshQuickToolsHtmlClick(object sender, RoutedEventArgs e)
        {
            if (e != null) e.Handled = true;
            LoadQuickToolsHtml(forceReload: true);
        }

        private void OnQuickToolsWebBrowserNavigating(object sender, System.Windows.Navigation.NavigatingCancelEventArgs e)
        {
            try
            {
                if (e.Uri == null) return;

                string uriStr = e.Uri.AbsoluteUri;

                // 0. IE 오류 페이지(res://) 리다이렉트 차단 및 오프라인 안내 카드 전환
                if (uriStr.StartsWith("res:", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    ShowOfflineQuickToolsBanner();
                    return;
                }

                // 1. about:blank 허용
                if (uriStr.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                // 2. 로컬 파일인 경우 quick_tools.html 허용
                if (uriStr.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && 
                    uriStr.IndexOf("quick_tools.html", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return;
                }

                // 3. 외부 URL인 경우: 현재 배너 타겟 주소와 동일한 루트(초기 로딩 및 리로드)는 허용
                if (!string.IsNullOrWhiteSpace(_activeBannerBaseUrl) &&
                    (_activeBannerBaseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     _activeBannerBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    string cleanTarget = _activeBannerBaseUrl.Split('?')[0].TrimEnd('/');
                    string cleanUri = uriStr.Split('?')[0].TrimEnd('/');
                    if (string.Equals(cleanTarget, cleanUri, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }

                // 4. 사용자가 배너 내부의 링크(<a> 태그 등)를 클릭한 경우 시스템 기본 브라우저(Edge, Chrome 등)로 새 창 실행
                e.Cancel = true;
                Process.Start(new ProcessStartInfo(uriStr) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartWindow] QuickTools WebBrowser Link Error: {ex.Message}");
            }
        }

        private void OnQuickToolsWebBrowserLoadCompleted(object sender, System.Windows.Navigation.NavigationEventArgs e)
        {
            ApplyBannerThemeToWebBrowser(QuickToolsWebBrowser, isSidebar: false, allowOfflineRedraw: false);
        }

        private void CreateDefaultQuickToolsHtml(string filePath)
        {
            try
            {
                string html = @"<!DOCTYPE html>
<html lang=""ko"">
<head>
    <meta charset=""UTF-8"">
    <meta http-equiv=""X-UA-Compatible"" content=""IE=edge"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>메인 배너</title>
    <style>
        * { box-sizing: border-box; margin: 0; padding: 0; }
        body, html { width: 100%; height: 100%; overflow: hidden; background: #FFFFFF; }
    </style>
</head>
<body>
</body>
</html>";
                File.WriteAllText(filePath, html, System.Text.Encoding.UTF8);
            }
            catch { }
        }

        #endregion

        #region Sidebar HTML Banner Integration

        // Cloudflare R2 원격 사이드바 배너 고정 URL
        private const string FIXED_SIDEBAR_BANNER_URL = "https://pub-50e160c2ce5d41f6a4e2edcf7267f555.r2.dev/sidebar_banner.html";
        private string _activeSidebarBannerBaseUrl = "";

        public async void LoadSidebarHtml(bool forceReload = false)
        {
            try
            {
                if (SidebarWebBrowser == null) return;

                // 기본 원격 서버 URL
                string targetUrl = FIXED_SIDEBAR_BANNER_URL;

                // 1. AppSettings.Default.SidebarBannerUrl 에 사용자 정의 URL이 있는 경우 오버라이드
                string cfgUrl = AppSettings.Default.SidebarBannerUrl?.Trim();
                if (!string.IsNullOrEmpty(cfgUrl) &&
                    (cfgUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     cfgUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    targetUrl = cfgUrl;
                }

                _activeSidebarBannerBaseUrl = targetUrl;
                string fullUrl = targetUrl;
                if (forceReload)
                {
                    fullUrl += (fullUrl.Contains("?") ? "&" : "?") + "t=" + DateTime.Now.Ticks;
                }

                int seq = ++_sidebarBannerLoadSeq;
                bool reachable = await ProbeBannerReachableAsync(fullUrl);
                if (seq != _sidebarBannerLoadSeq || SidebarWebBrowser == null) return;

                if (reachable)
                {
                    _isSidebarBannerOffline = false;
                    SidebarWebBrowser.Navigate(new Uri(fullUrl));
                }
                else
                {
                    ShowOfflineSidebarBanner();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartWindow] LoadSidebarHtml Error: {ex.Message}");
                ShowOfflineSidebarBanner();
            }
        }

        private void OnSidebarWebBrowserNavigating(object sender, System.Windows.Navigation.NavigatingCancelEventArgs e)
        {
            try
            {
                if (e.Uri == null) return;
                string uriStr = e.Uri.AbsoluteUri;

                // 0. IE 오류 페이지(res://) 리다이렉트 차단 및 오프라인 안내 카드 전환
                if (uriStr.StartsWith("res:", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    ShowOfflineSidebarBanner();
                    return;
                }

                // 1. about:blank 허용
                if (uriStr.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return;

                // 2. 로컬 sidebar_banner.html 허용
                if (uriStr.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && 
                    uriStr.IndexOf("sidebar_banner.html", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return;
                }

                // 3. 외부 타겟 URL 자체 로딩 허용
                if (!string.IsNullOrWhiteSpace(_activeSidebarBannerBaseUrl) &&
                    (_activeSidebarBannerBaseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     _activeSidebarBannerBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    string cleanTarget = _activeSidebarBannerBaseUrl.Split('?')[0].TrimEnd('/');
                    string cleanUri = uriStr.Split('?')[0].TrimEnd('/');
                    if (string.Equals(cleanTarget, cleanUri, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }

                // 4. 배너 내부 링크 클릭 시 시스템 기본 브라우저로 열기
                e.Cancel = true;
                Process.Start(new ProcessStartInfo(uriStr) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartWindow] Sidebar WebBrowser Navigating Error: {ex.Message}");
            }
        }

        private void OnSidebarWebBrowserLoadCompleted(object sender, System.Windows.Navigation.NavigationEventArgs e)
        {
            ApplyBannerThemeToWebBrowser(SidebarWebBrowser, isSidebar: true, allowOfflineRedraw: false);
        }

        private void ApplyBannerThemeToWebBrowser(System.Windows.Controls.WebBrowser wb, bool isSidebar, bool allowOfflineRedraw = true)
        {
            if (wb == null) return;
            try
            {
                bool isOffline = isSidebar ? _isSidebarBannerOffline : _isMainBannerOffline;
                if (isOffline)
                {
                    if (allowOfflineRedraw)
                    {
                        wb.NavigateToString(isSidebar ? BuildOfflineSidebarBannerHtml() : BuildOfflineMainBannerHtml());
                    }
                    return;
                }

                dynamic doc = wb.Document;
                if (doc == null || doc.body == null || doc.body.style == null) return;

                doc.body.style.overflow = "hidden";
                doc.body.scroll = "no";

                bool isDark = BarcodePrint.Services.ThemeService.Instance.IsDarkTheme;
                string pageBg = isDark ? (isSidebar ? "#1E293B" : "#0F172A") : (isSidebar ? "#FFFFFF" : "#F8FAFC");
                string slotBg = isDark ? "#1E293B" : "#F1F5F9";
                string slotBorder = isDark ? "#334155" : "#CBD5E1";
                string slotText = isDark ? "#64748B" : "#94A3B8";
                string adInquiry = (BarcodePrint.Services.LocalizationService.Instance["BannerAdInquiry"] ?? "Ad Inquiry").Replace("'", "\\'");
                string sponsorSlot = (BarcodePrint.Services.LocalizationService.Instance["BannerSponsorSlot"] ?? "Sponsor").Replace("'", "\\'");

                string js = $@"
(function() {{
    try {{
        document.documentElement.style.background = '{pageBg}';
        document.body.style.background = '{pageBg}';
        var old = document.getElementById('lm-banner-theme');
        if (old && old.parentNode) old.parentNode.removeChild(old);
        var st = document.createElement('style');
        st.id = 'lm-banner-theme';
        st.type = 'text/css';
        st.innerHTML = 'html, body {{ background: {pageBg} !important; }} ' +
            '.lm-empty-slot {{ background: {slotBg} !important; border: 1px dashed {slotBorder} !important; color: {slotText} !important; box-shadow: none !important; }} ' +
            '.lm-empty-slot * {{ color: {slotText} !important; }}';
        (document.head || document.getElementsByTagName('head')[0] || document.body).appendChild(st);

        // 이미지가 없는 빈 스폰서 슬롯/광고 문의 카드에 차분한 다크/뮤트 스타일 및 다국어 텍스트 적용
        var nodes = document.querySelectorAll('div, a');
        for (var i = 0; i < nodes.length; i++) {{
            var el = nodes[i];
            if (el.id === 'lm-sidebar-placeholder') continue;
            var hasImg = el.querySelectorAll('img').length > 0;
            var txt = (el.innerText || el.textContent || '').trim();
            if (!hasImg && (txt.indexOf('광고') >= 0 || txt.indexOf('스폰서') >= 0 || el.className.indexOf('empty') >= 0 || el.className.indexOf('placeholder') >= 0)) {{
                if (el.offsetWidth > 80 && el.offsetWidth < 460 && el.offsetHeight > 40) {{
                    if (el.className.indexOf('lm-empty-slot') < 0) el.className += ' lm-empty-slot';
                }}
            }}
        }}
        var textWalk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT, null, false);
        var tn;
        while ((tn = textWalk.nextNode())) {{
            if (!tn.nodeValue) continue;
            if (tn.nodeValue.indexOf('광고 제휴 문의') >= 0) tn.nodeValue = tn.nodeValue.replace('광고 제휴 문의', '{adInquiry}');
            if (tn.nodeValue.indexOf('스폰서 배너') >= 0) tn.nodeValue = tn.nodeValue.replace('스폰서 배너', '{sponsorSlot}');
        }}

        // 사이드바 배너가 완전히 비어있으면 테마에 어울리는 깔끔한 안내 카드 표시
        {(isSidebar ? $@"
        var hasAnyImg = document.images && document.images.length > 0;
        var bodyTxt = (document.body.innerText || document.body.textContent || '').replace(/\s+/g, '');
        if (!hasAnyImg && bodyTxt.length === 0) {{
            var ph = document.getElementById('lm-sidebar-placeholder');
            if (!ph) {{
                ph = document.createElement('div');
                ph.id = 'lm-sidebar-placeholder';
                ph.innerHTML = '<div style=""font-size:18px;margin-bottom:6px;"">🏷️</div><div style=""font-size:12px;font-weight:700;margin-bottom:3px;"">LabelMaster Studio</div><div style=""font-size:10.5px;opacity:0.75;line-height:1.4;"">TSPL · Excel · PDF<br/>All-in-One Label Solution</div>';
                document.body.appendChild(ph);
            }}
            ph.style.cssText = 'width:100%;height:100%;display:flex;flex-direction:column;align-items:center;justify-content:center;text-align:center;border-radius:10px;padding:12px;box-sizing:border-box;background:{slotBg};border:1px solid {slotBorder};color:{slotText};font-family:Malgun Gothic,sans-serif;';
        }}" : "")}
    }} catch (ex) {{}}
}})();";
                doc.parentWindow.execScript(js, "JavaScript");
            }
            catch { }
        }

        private void CreateDefaultSidebarBannerHtml(string filePath)
        {
            try
            {
                string html = @"<!DOCTYPE html>
<html lang=""ko"">
<head>
    <meta charset=""UTF-8"">
    <meta http-equiv=""X-UA-Compatible"" content=""IE=edge"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>사이드바 배너</title>
    <style>
        * { box-sizing: border-box; margin: 0; padding: 0; }
        body, html { width: 100%; height: 100%; overflow: hidden; background: #FFFFFF; }
    </style>
</head>
<body>
</body>
</html>";
                File.WriteAllText(filePath, html, System.Text.Encoding.UTF8);
            }
            catch { }
        }

        #endregion

        public void OnOpenPresetSelectDialogClick(object sender, RoutedEventArgs e)
        {
            if (e != null) e.Handled = true;

            var dlg = new PresetSelectDialog
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true && dlg.SelectedPreset != null)
            {
                OpenPresetLabel(dlg.SelectedPreset.WidthMm, dlg.SelectedPreset.HeightMm);
            }
        }

        private void OnPreset1Click(object sender, RoutedEventArgs e)
        {
            OpenPresetByIndex(0);
        }

        private void OnPreset2Click(object sender, RoutedEventArgs e)
        {
            OpenPresetByIndex(1);
        }

        private void OnPreset3Click(object sender, RoutedEventArgs e)
        {
            OpenPresetByIndex(2);
        }

        private void OnPreset4Click(object sender, RoutedEventArgs e)
        {
            OpenPresetByIndex(3);
        }

        private void OpenPresetByIndex(int index)
        {
            if (_presets != null && index >= 0 && index < _presets.Count)
            {
                OpenPresetLabel(_presets[index].WidthMm, _presets[index].HeightMm);
            }
            else
            {
                var defaults = AppSettings.GetDefaultPresets();
                OpenPresetLabel(defaults[index].WidthMm, defaults[index].HeightMm);
            }
        }

        private void OnEditPreset1Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            EditPresetByIndex(0);
        }

        private void OnEditPreset2Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            EditPresetByIndex(1);
        }

        private void OnEditPreset3Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            EditPresetByIndex(2);
        }

        private void OnEditPreset4Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            EditPresetByIndex(3);
        }

        private void OnManagePresetsClick(object sender, RoutedEventArgs e)
        {
            if (e != null) e.Handled = true;

            var dlg = new PresetManagerDialog(_presets)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true && dlg.ResultPresets != null)
            {
                _presets = dlg.ResultPresets;
                SaveAndApplyPresets();
            }
        }

        private void MovePreset(int fromIndex, int toIndex)
        {
            if (_presets == null || fromIndex < 0 || fromIndex >= _presets.Count || toIndex < 0 || toIndex >= _presets.Count || fromIndex == toIndex)
                return;

            var item = _presets[fromIndex];
            _presets.RemoveAt(fromIndex);
            _presets.Insert(toIndex, item);

            SaveAndApplyPresets();
        }

        private void OnMovePreset1RightClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MovePreset(0, 1);
        }

        private void OnMovePreset2LeftClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MovePreset(1, 0);
        }

        private void OnMovePreset2RightClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MovePreset(1, 2);
        }

        private void OnMovePreset3LeftClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MovePreset(2, 1);
        }

        private void OnMovePreset3RightClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MovePreset(2, 3);
        }

        private void OnMovePreset4LeftClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MovePreset(3, 2);
        }

        private void SaveAndApplyPresets()
        {
            try
            {
                var settings = AppSettings.Default;
                settings.FavoritePresets = _presets;
                settings.Save();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartWindow] Save Preset Error: {ex.Message}");
            }

            UpdatePresetCardUI();
        }

        private void EditPresetByIndex(int index)
        {
            if (_presets == null || index < 0 || index >= _presets.Count) return;

            var dlg = new PresetEditDialog(_presets[index])
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true)
            {
                _presets[index] = dlg.PresetItem;
                SaveAndApplyPresets();
            }
        }

        private void OnResetPresetsClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var res = MessageBox.Show(
                "자주 사용하는 라벨 규격 프리셋 4개를 초기 기본 설정으로 복원하시겠습니까?",
                "기본 규격 복원",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (res == MessageBoxResult.Yes)
            {
                _presets = AppSettings.GetDefaultPresets();
                SaveAndApplyPresets();
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_c09d2c3b"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OpenPresetLabel(double widthMm, double heightMm)
        {
            var mainWindow = new WpfMainWindow(widthMm, heightMm, "GAP", 0);
            NavigateToEditor(mainWindow);
        }

        #region PRO Add-on Studio Hub & License Gate

        private void RefreshAddonBadges()
        {
            try
            {
                var svc = StoreLicenseService.Instance;
                var s1 = svc.GetModuleState(AddonModuleType.BarcodeSplitter);
                var s2 = svc.GetModuleState(AddonModuleType.FlowerRibbon);
                var s3 = svc.GetModuleState(AddonModuleType.QuickTouchPad);
                var s4 = svc.GetModuleState(AddonModuleType.ScanToPrint);

                if (TxtSideBadgeSplitter != null) TxtSideBadgeSplitter.Text = s1.ShortBadgeText;
                if (TxtSideBadgeRibbon != null) TxtSideBadgeRibbon.Text = s2.ShortBadgeText;
                if (TxtSideBadgeTouch != null) TxtSideBadgeTouch.Text = s3.ShortBadgeText;
                if (TxtSideBadgeScanPrint != null) TxtSideBadgeScanPrint.Text = s4.ShortBadgeText;
            }
            catch { }
        }

        private Window _activeHostedAddonWindow = null;

        private void SetActiveSidebarButton(Button activeBtn)
        {
            var normalStyle = TryFindResource("SidebarNavItemStyle") as Style;
            var activeStyle = TryFindResource("SidebarActiveNavItemStyle") as Style;
            Button[] navBtns = { BtnNavSplitter, BtnNavRibbon, BtnNavTouch, BtnNavScanPrint };
            foreach (var btn in navBtns)
            {
                if (btn == null) continue;
                btn.Style = (btn == activeBtn) ? activeStyle : normalStyle;
            }
        }

        private string _defaultWindowTitle;

        private static void PlaySlideFadeTransition(UIElement target, double fromOffsetX, int durationMs = 240)
        {
            if (target == null) return;

            var tt = target.RenderTransform as TranslateTransform;
            if (tt == null || tt.IsFrozen)
            {
                tt = new TranslateTransform();
                target.RenderTransform = tt;
            }

            var ease = new System.Windows.Media.Animation.CubicEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            };
            var dur = TimeSpan.FromMilliseconds(durationMs);

            var slideAnim = new System.Windows.Media.Animation.DoubleAnimation(fromOffsetX, 0, dur)
            {
                EasingFunction = ease
            };
            var fadeAnim = new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, dur)
            {
                EasingFunction = ease
            };

            tt.BeginAnimation(TranslateTransform.XProperty, null);
            target.BeginAnimation(UIElement.OpacityProperty, null);

            tt.X = fromOffsetX;
            target.Opacity = 0.0;

            tt.BeginAnimation(TranslateTransform.XProperty, slideAnim);
            target.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private void SetWebBrowsersVisible(bool visible)
        {
            var vis = visible ? Visibility.Visible : Visibility.Collapsed;
            int swCmd = visible ? 5 : 0; // SW_SHOW : SW_HIDE

            if (SidebarBannerBorder != null)
            {
                SidebarBannerBorder.Visibility = vis;
                SidebarBannerBorder.Width = visible ? 230 : 0;
                SidebarBannerBorder.Height = visible ? 145 : 0;
            }
            if (QuickToolsHtmlBorder != null)
            {
                QuickToolsHtmlBorder.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
                QuickToolsHtmlBorder.MinHeight = 110;
                QuickToolsHtmlBorder.Height = 120;
            }

            if (SidebarWebBrowser != null)
            {
                SidebarWebBrowser.Visibility = vis;
                SidebarWebBrowser.Width = visible ? 230 : 0;
                SidebarWebBrowser.Height = visible ? 145 : 0;
                try { if (SidebarWebBrowser.Handle != IntPtr.Zero) ShowWindow(SidebarWebBrowser.Handle, swCmd); } catch { }
            }
            if (QuickToolsWebBrowser != null)
            {
                QuickToolsWebBrowser.Visibility = vis;
                QuickToolsWebBrowser.MinHeight = visible ? 110 : 0;
                QuickToolsWebBrowser.Height = visible ? 120 : 0;
                try { if (QuickToolsWebBrowser.Handle != IntPtr.Zero) ShowWindow(QuickToolsWebBrowser.Handle, swCmd); } catch { }
            }
        }

        private void CloseHostedAddonIfAny(bool animateDashboardReturn = false, bool restoreDashboardUi = true)
        {
            if (_activeHostedAddonWindow is FlowerRibbonWindow ribbonWin)
            {
                ribbonWin.SaveCurrentState();
            }
            bool wasAddonVisible = AddonHostBorder != null && AddonHostBorder.Visibility == Visibility.Visible;
            _activeHostedAddonWindow = null;
            if (AddonHostContent != null) AddonHostContent.Content = null;
            if (AddonHostBorder != null) AddonHostBorder.Visibility = Visibility.Collapsed;

            if (!restoreDashboardUi) return;

            SetWebBrowsersVisible(true);
            if (MainDashboardScrollViewer != null) MainDashboardScrollViewer.Visibility = Visibility.Visible;
            if (SidebarBorder != null) SidebarBorder.Visibility = Visibility.Visible;
            if (SidebarColumn != null) SidebarColumn.Width = new GridLength(274);
            if (!string.IsNullOrEmpty(_defaultWindowTitle)) this.Title = _defaultWindowTitle;

            if (animateDashboardReturn && wasAddonVisible)
            {
                PlaySlideFadeTransition(SidebarBorder, -24, 210);
                PlaySlideFadeTransition(MainDashboardScrollViewer, -32, 230);
            }
        }

        private void OnNavHomeClick(object sender, RoutedEventArgs e)
        {
            CloseHostedAddonIfAny(animateDashboardReturn: true);
            SetActiveSidebarButton(null);
            RefreshAddonBadges();
        }

        private bool _isTransitioningAddon = false;

        private async void OpenAddonWithAccessGate(AddonModuleType moduleType, Func<Window> windowFactory, Button navButton = null)
        {
            if (_isTransitioningAddon) return;

            var svc = StoreLicenseService.Instance;
            var preCheck = svc.GetModuleState(moduleType);

            if (!preCheck.CanOpenModule)
            {
                var purchaseDlg = new AddonPurchaseDialog(moduleType) { Owner = this };
                if (purchaseDlg.ShowDialog() == true && svc.GetModuleState(moduleType).CanOpenModule)
                {
                    RefreshAddonBadges();
                }
                else
                {
                    RefreshAddonBadges();
                    return;
                }
            }

            svc.EnterModuleAndStartTrialIfNeeded(moduleType);
            RefreshAddonBadges();

            if (string.IsNullOrEmpty(_defaultWindowTitle))
            {
                _defaultWindowTitle = this.Title;
            }

            _isTransitioningAddon = true;
            try
            {
                string loadingTitle = BarcodePrint.Services.LocalizationService.Instance["UI_0a1ab0aa"];
                string loadingIcon = "✨";
                string bgResourcePath = null;
                if (moduleType == AddonModuleType.BarcodeSplitter)
                {
                    loadingTitle = BarcodePrint.Services.LocalizationService.Instance["NavAddonSplitter"];
                    loadingIcon = "✂️";
                    bgResourcePath = "pack://application:,,,/Resources/addon_bg_splitter.jpg";
                }
                else if (moduleType == AddonModuleType.FlowerRibbon)
                {
                    loadingTitle = BarcodePrint.Services.LocalizationService.Instance["NavAddonRibbon"];
                    loadingIcon = "🎀";
                    bgResourcePath = "pack://application:,,,/Resources/addon_bg_ribbon.jpg";
                }
                else if (moduleType == AddonModuleType.QuickTouchPad)
                {
                    loadingTitle = BarcodePrint.Services.LocalizationService.Instance["NavAddonTouch"];
                    loadingIcon = "⚡";
                    bgResourcePath = "pack://application:,,,/Resources/addon_bg_touchpad.jpg";
                }
                else if (moduleType == AddonModuleType.ScanToPrint)
                {
                    loadingTitle = BarcodePrint.Services.LocalizationService.Instance["NavAddonScanPrint"];
                    loadingIcon = "📡";
                    bgResourcePath = "pack://application:,,,/Resources/addon_bg_splitter.jpg";
                }

                if (ImgAddonLoadingBg != null)
                {
                    try
                    {
                        ImgAddonLoadingBg.Source = !string.IsNullOrEmpty(bgResourcePath)
                            ? new System.Windows.Media.Imaging.BitmapImage(new Uri(bgResourcePath, UriKind.Absolute))
                            : null;
                    }
                    catch { ImgAddonLoadingBg.Source = null; }
                }

                if (TxtAddonLoadingTitle != null) TxtAddonLoadingTitle.Text = loadingTitle;
                if (TxtAddonLoadingIcon != null) TxtAddonLoadingIcon.Text = loadingIcon;
                if (AddonLoadingProgress != null) AddonLoadingProgress.Value = 0;

                // Win32 WebBrowser HWND가 오버레이 위로 뚫고 나오지 않도록 부모 Border 및 WebBrowser를 숨긴 뒤 Render 패스 완료 대기
                SetWebBrowsersVisible(false);
                Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                await System.Threading.Tasks.Task.Delay(30);

                if (AddonLoadingOverlay != null)
                {
                    AddonLoadingOverlay.BeginAnimation(UIElement.OpacityProperty, null);
                    AddonLoadingOverlay.Opacity = 1;
                    AddonLoadingOverlay.Visibility = Visibility.Visible;
                }
                if (AddonLoadingCardScale != null)
                {
                    AddonLoadingCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    AddonLoadingCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    AddonLoadingCardScale.ScaleX = 1.0;
                    AddonLoadingCardScale.ScaleY = 1.0;
                }
                if (AddonLoadingRingRotate != null)
                {
                    var ringAnim = new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(2200))
                    {
                        RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                    };
                    AddonLoadingRingRotate.BeginAnimation(RotateTransform.AngleProperty, ringAnim);
                }
                if (AddonLoadingIconRotate != null)
                {
                    var rotAnim = new System.Windows.Media.Animation.DoubleAnimation(-10, 10, TimeSpan.FromMilliseconds(650))
                    {
                        AutoReverse = true,
                        RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                    };
                    AddonLoadingIconRotate.BeginAnimation(RotateTransform.AngleProperty, rotAnim);
                }
                if (AddonLoadingProgress != null)
                {
                    var progAnim = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames();
                    progAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    progAnim.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(
                        88,
                        System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3000)),
                        new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }));
                    progAnim.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(
                        100,
                        System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(4000)),
                        new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }));
                    AddonLoadingProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, progAnim);
                }

                await System.Threading.Tasks.Task.Delay(120);

                CloseHostedAddonIfAny(animateDashboardReturn: false, restoreDashboardUi: false);
                var win = windowFactory();
                _activeHostedAddonWindow = win;

                if (win is BarcodeSplitterWindow bsWin) bsWin.BackToDashboardRequested += () => OnNavHomeClick(null, null);
                else if (win is FlowerRibbonWindow frWin) frWin.BackToDashboardRequested += () => OnNavHomeClick(null, null);
                else if (win is QuickTouchPadWindow qtWin) qtWin.BackToDashboardRequested += () => OnNavHomeClick(null, null);
                else if (win is ScanToPrintWindow spWin) spWin.BackToDashboardRequested += () => OnNavHomeClick(null, null);

                await System.Threading.Tasks.Task.Delay(3880);

                if (win.Content is FrameworkElement fe && AddonHostContent != null && AddonHostBorder != null)
                {
                    foreach (System.Collections.DictionaryEntry entry in win.Resources)
                    {
                        if (!fe.Resources.Contains(entry.Key))
                        {
                            fe.Resources.Add(entry.Key, entry.Value);
                        }
                    }
                    win.Content = null;
                    AddonHostContent.Content = fe;
                    Dispatcher.BeginInvoke((Action)(() => BarcodePrint.Services.ThemeService.Instance.RefreshWindowTheme(this)),
                        System.Windows.Threading.DispatcherPriority.Loaded);
                    if (SidebarBorder != null) SidebarBorder.Visibility = Visibility.Collapsed;
                    if (SidebarColumn != null) SidebarColumn.Width = new GridLength(0);
                    if (QuickToolsHtmlBorder != null) QuickToolsHtmlBorder.Visibility = Visibility.Collapsed;
                    if (MainDashboardScrollViewer != null) MainDashboardScrollViewer.Visibility = Visibility.Collapsed;
                    AddonHostBorder.Visibility = Visibility.Visible;
                    PlaySlideFadeTransition(AddonHostBorder, 42, 280);
                    if (!string.IsNullOrWhiteSpace(win.Title)) this.Title = win.Title;
                    if (navButton != null) SetActiveSidebarButton(navButton);

                    // 로딩 애니메이션 종료 시에만 부드러운 페이드아웃 + 살짝 확대 효과 적용
                    if (AddonLoadingOverlay != null && AddonLoadingOverlay.Visibility == Visibility.Visible)
                    {
                        var exitEase = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                        var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = exitEase };
                        AddonLoadingOverlay.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                        if (AddonLoadingCardScale != null)
                        {
                            var scaleOut = new System.Windows.Media.Animation.DoubleAnimation(1.0, 1.06, TimeSpan.FromMilliseconds(280)) { EasingFunction = exitEase };
                            AddonLoadingCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleOut);
                            AddonLoadingCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleOut);
                        }
                        await System.Threading.Tasks.Task.Delay(280);
                    }
                }
                else
                {
                    if (AddonLoadingOverlay != null) AddonLoadingOverlay.Visibility = Visibility.Collapsed;
                    win.Owner = this;
                    win.ShowDialog();
                }
                RefreshAddonBadges();
            }
            finally
            {
                if (AddonLoadingRingRotate != null) AddonLoadingRingRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                if (AddonLoadingIconRotate != null) AddonLoadingIconRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                if (AddonLoadingProgress != null) AddonLoadingProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
                if (AddonLoadingOverlay != null) AddonLoadingOverlay.Visibility = Visibility.Collapsed;
                if (AddonHostBorder == null || AddonHostBorder.Visibility != Visibility.Visible)
                {
                    SetWebBrowsersVisible(true);
                }
                _isTransitioningAddon = false;
            }
        }

        private void OnOpenBarcodeSplitterClick(object sender, RoutedEventArgs e)
        {
            OpenAddonWithAccessGate(AddonModuleType.BarcodeSplitter, () => new BarcodeSplitterWindow(), BtnNavSplitter);
        }

        private void OnOpenFlowerRibbonClick(object sender, RoutedEventArgs e)
        {
            OpenAddonWithAccessGate(AddonModuleType.FlowerRibbon, () => new FlowerRibbonWindow(), BtnNavRibbon);
        }

        public void OpenTouchPadStudio()
        {
            OpenAddonWithAccessGate(AddonModuleType.QuickTouchPad, () => new QuickTouchPadWindow(), BtnNavTouch);
        }

        private void OnOpenQuickTouchPadClick(object sender, RoutedEventArgs e)
        {
            OpenAddonWithAccessGate(AddonModuleType.QuickTouchPad, () => new QuickTouchPadWindow(), BtnNavTouch);
        }

        private void OnOpenScanToPrintClick(object sender, RoutedEventArgs e)
        {
            OpenAddonWithAccessGate(AddonModuleType.ScanToPrint, () => new ScanToPrintWindow(), BtnNavScanPrint);
        }

        #endregion

        #endregion

        #endregion
    }
}
