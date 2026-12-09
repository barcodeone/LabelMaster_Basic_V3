using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using BarcodePrint.WpfView;

namespace BarcodePrint.View
{
    internal static class Program
    {
        // DPI Awareness 설정
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        // Win32 네이티브 크래시(SEH: 0xC0000005 AccessViolation 등) 최후 방어 훅
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int UnhandledExceptionFilterDelegate(IntPtr exceptionInfo);

        [DllImport("kernel32.dll")]
        private static extern IntPtr SetUnhandledExceptionFilter(UnhandledExceptionFilterDelegate lpTopLevelExceptionFilter);

        [StructLayout(LayoutKind.Sequential)]
        private struct EXCEPTION_POINTERS
        {
            public IntPtr ExceptionRecord;
            public IntPtr ContextRecord;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EXCEPTION_RECORD
        {
            public uint ExceptionCode;
            public uint ExceptionFlags;
            public IntPtr ExceptionRecord;
            public IntPtr ExceptionAddress;
            public uint NumberParameters;
        }

        // GC 수집 방지용 정적 델리게이트 참조
        private static UnhandledExceptionFilterDelegate _nativeCrashFilter;

        private static void InstallNativeCrashHook()
        {
            try
            {
                _nativeCrashFilter = (IntPtr pExceptionInfo) =>
                {
                    try
                    {
                        uint code = 0;
                        IntPtr addr = IntPtr.Zero;
                        if (pExceptionInfo != IntPtr.Zero)
                        {
                            var ep = Marshal.PtrToStructure<EXCEPTION_POINTERS>(pExceptionInfo);
                            if (ep.ExceptionRecord != IntPtr.Zero)
                            {
                                var rec = Marshal.PtrToStructure<EXCEPTION_RECORD>(ep.ExceptionRecord);
                                code = rec.ExceptionCode;
                                addr = rec.ExceptionAddress;
                            }
                        }

                        string detail = $"Native SEH Crash | Code=0x{code:X8} | Address=0x{addr.ToInt64():X} | Stack:\n{Environment.StackTrace}";
                        BarcodePrint.Services.CrashLogger.LogFatal("NativeUnhandledExceptionFilter", detail, isTerminating: true);
                        BarcodePrint.Services.CrashLogger.ShowCrashAlert("네이티브 치명적 오류", null, $"예외 코드: 0x{code:X8} (주소: 0x{addr.ToInt64():X})");
                    }
                    catch { }
                    return 0; // EXCEPTION_CONTINUE_SEARCH (Windows 이벤트 뷰어에도 기록 유지)
                };
                SetUnhandledExceptionFilter(_nativeCrashFilter);
            }
            catch { }
        }

        /// <summary>
        /// Windows 태블릿/터치 PC의 MenuDropAlignment=true(우측 기준 펼침) 설정을
        /// 좌측 기준(false)으로 보정하여 상단 메뉴가 항상 메뉴 왼쪽선에 맞춰 열리도록 유지
        /// </summary>
        private static void EnforceLeftAlignedMenuPopup()
        {
            try
            {
                var field = typeof(SystemParameters).GetField("_menuDropAlignment", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Action apply = () =>
                {
                    if (SystemParameters.MenuDropAlignment && field != null)
                    {
                        field.SetValue(null, false);
                    }
                };
                apply();
                SystemParameters.StaticPropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(SystemParameters.MenuDropAlignment))
                    {
                        apply();
                    }
                };
            }
            catch { }
        }

        /// <summary>
        /// 해당 애플리케이션의 주 진입점입니다.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // Windows Vista 이상에서 DPI Awareness 활성화
            if (Environment.OSVersion.Version.Major >= 6)
            {
                SetProcessDPIAware();
            }

            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                InstallNativeCrashHook();

                // 일부 PC(구형 GPU 드라이버 / 원격데스크톱 / 다중 모니터)의 WPF Direct3D9 무음 크래시(0xc0000005) 원천 차단
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

                var app = new System.Windows.Application
                {
                    ShutdownMode = ShutdownMode.OnMainWindowClose
                };
                BarcodePrint.Services.ThemeService.Instance.Initialize(app);
                EnforceLeftAlignedMenuPopup();
                app.Exit += (s, e) =>
                {
                    BarcodePrint.Model.PrinterOnlineDetector.IsAppExiting = true;
                    BarcodePrint.Model.UsbPrinterHelper.IsAppExiting = true;
                    BarcodePrint.Model.PrinterOnlineDetector.WaitForWmiCompletion(600);
                    Environment.Exit(0);
                };
                AppDomain.CurrentDomain.ProcessExit += (s, e) =>
                {
                    BarcodePrint.Model.PrinterOnlineDetector.IsAppExiting = true;
                    BarcodePrint.Model.UsbPrinterHelper.IsAppExiting = true;
                    BarcodePrint.Model.PrinterOnlineDetector.WaitForWmiCompletion(600);
                };
                app.DispatcherUnhandledException += (s, e) =>
                {
                    BarcodePrint.Services.CrashLogger.LogException("DispatcherUnhandledException", e.Exception);
                    BarcodePrint.Services.CrashLogger.ShowCrashAlert("UI 오류", e.Exception);
                    e.Handled = true; // 비정상 종료 방지
                };
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    BarcodePrint.Services.CrashLogger.LogFatal("AppDomain.UnhandledException", e.ExceptionObject, e.IsTerminating);
                    BarcodePrint.Services.CrashLogger.ShowCrashAlert("치명적 오류", e.ExceptionObject as Exception, e.ExceptionObject?.ToString());
                };
                TaskScheduler.UnobservedTaskException += (s, e) =>
                {
                    BarcodePrint.Services.CrashLogger.LogException("TaskScheduler.UnobservedTaskException", e.Exception);
                    e.SetObserved(); // 백그라운드 Task 미처리 예외로 인한 강제 종료 방지
                };

                // 0. 언어·테마·배율 설정 사전 적용 (스플래시 로딩 화면에도 즉시 반영)
                var preSettings = BarcodePrint.Model.AppSettings.Default;
                BarcodePrint.Services.LocalizationService.Instance.SetLanguage(preSettings.LanguageCode);
                BarcodePrint.Services.UiScaleService.Instance.SetScale(preSettings.UiScale);
                BarcodePrint.Services.ThemeService.Instance.SetThemeMode(preSettings.ThemeMode);

                // 1. 스플래시 로딩 윈도우 생성 및 표시
                var splashSw = System.Diagnostics.Stopwatch.StartNew();
                var splash = new SplashScreenWindow();
                splash.Show();
                splash.UpdateProgress(15, BarcodePrint.Services.LocalizationService.Instance["SplashInit1"]);

                StartWindow startWindow = null;

                Task.Run(() =>
                {
                    try
                    {
                        splash.UpdateProgress(60, BarcodePrint.Services.LocalizationService.Instance["SplashInit2"]);

                        // 3초 전환 애니메이션이 자연스럽게 완료될 때까지 대기
                        int elapsed = (int)splashSw.ElapsedMilliseconds;
                        if (elapsed < 2850)
                        {
                            System.Threading.Thread.Sleep(2850 - elapsed);
                        }
                        splash.UpdateProgress(100, BarcodePrint.Services.LocalizationService.Instance["SplashReady"]);
                        System.Threading.Thread.Sleep(150);

                        // 메인 UI 스레드에서 StartWindow 생성 및 즉시 표시
                        app.Dispatcher.Invoke(() =>
                        {
                            startWindow = new StartWindow();
                            app.MainWindow = startWindow;
                            startWindow.Show();
                            splash.Close();
                        });
                    }
                    catch (Exception ex)
                    {
                        BarcodePrint.Services.CrashLogger.LogException("SplashLoading", ex);
                        app.Dispatcher.Invoke(() =>
                        {
                            if (startWindow != null)
                            {
                                startWindow.Show();
                            }
                            splash.Close();
                        });
                    }
                });

                app.Run();
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                BarcodePrint.Services.CrashLogger.LogFatal("Program.Main", ex, isTerminating: true);
                try
                {
                    MessageBox.Show(
                        $"프로그램 실행 중 예기치 않은 오류가 발생했습니다.\n\n오류: {ex.Message}\n\n진단 로그 경로:\n{BarcodePrint.Services.CrashLogger.TodayLogPath}",
                        "라벨마스터 오류 안내",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
                catch { }
            }
        }
    }
}
