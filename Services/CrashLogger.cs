using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;

namespace BarcodePrint.Services
{
    /// <summary>
    /// 비정상 종료 및 화면 전환 실패 원인을 진단하기 위한 전역 파일 크래시 로거.
    /// 로그 저장 경로: %LocalAppData%\LabelMaster\Logs\crash_yyyyMMdd.log
    /// </summary>
    public static class CrashLogger
    {
        private static readonly object _sync = new object();
        private static int _isShowingAlert = 0;

        public static void ShowCrashAlert(string context, Exception ex, string rawFallback = null)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _isShowingAlert, 1, 0) != 0)
                return;

            try
            {
                string summary = rawFallback ?? "알 수 없는 오류";
                string innerMsg = "";
                if (ex != null)
                {
                    summary = $"{ex.GetType().Name}: {ex.Message}";
                    var root = ex;
                    while (root.InnerException != null) root = root.InnerException;
                    if (root != ex)
                    {
                        innerMsg = $"\n상세 원인: {root.GetType().Name}: {root.Message}";
                    }
                }

                string msg =
                    $"프로그램 실행 중 오류가 발생했습니다. [{context}]\n\n" +
                    $"{summary}{innerMsg}\n\n" +
                    $"진단 로그 파일이 저장되었습니다:\n{TodayLogPath}";

                MessageBox.Show(msg, "라벨마스터 비정상 종료 / 오류 안내", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch { }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _isShowingAlert, 0);
            }
        }

        public static string LogDirectory
        {
            get
            {
                // 1순위: 실행파일(LabelMaster.exe) 경로 하위 log 폴더
                try
                {
                    string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                    if (!string.IsNullOrWhiteSpace(exeDir) && Directory.Exists(exeDir))
                    {
                        string logDir = Path.Combine(exeDir, "log");
                        Directory.CreateDirectory(logDir);
                        string probe = Path.Combine(logDir, ".log_write_test");
                        File.WriteAllText(probe, "");
                        File.Delete(probe);
                        return logDir;
                    }
                }
                catch { }

                // 2순위 (Program Files 등 쓰기 권한 제한 시): LocalAppData\LabelMaster\log
                try
                {
                    string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (!string.IsNullOrWhiteSpace(baseDir))
                    {
                        string dir = Path.Combine(baseDir, "LabelMaster", "log");
                        Directory.CreateDirectory(dir);
                        return dir;
                    }
                }
                catch { }

                return Path.GetTempPath();
            }
        }

        public static string TodayLogPath => Path.Combine(LogDirectory, $"crash_{DateTime.Now:yyyyMMdd}.log");

        public static void LogInfo(string context, string message)
        {
            WriteEntry("INFO", context, message, null);
        }

        public static void LogException(string context, Exception ex, string extraInfo = null)
        {
            WriteEntry("ERROR", context, extraInfo, ex);
        }

        public static void LogFatal(string context, object exceptionObject, bool isTerminating)
        {
            var ex = exceptionObject as Exception;
            string extra = $"IsTerminating={isTerminating}" + (ex == null && exceptionObject != null ? $" | Raw={exceptionObject}" : "");
            WriteEntry("FATAL", context, extra, ex);
        }

        private static void WriteEntry(string level, string context, string message, Exception ex)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("======================================================================");
                sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] [{context}]");
                sb.AppendLine($"OS: {Environment.OSVersion} | 64BitOS={Environment.Is64BitOperatingSystem} | 64BitProc={Environment.Is64BitProcess} | CLR={Environment.Version}");
                try
                {
                    var ver = Assembly.GetExecutingAssembly().GetName().Version;
                    sb.AppendLine($"AppVersion: {ver} | BaseDir: {AppDomain.CurrentDomain.BaseDirectory}");
                }
                catch { }
                try
                {
                    sb.AppendLine($"WorkArea: {SystemParameters.WorkArea.Width:0}x{SystemParameters.WorkArea.Height:0} | PrimaryScreen: {SystemParameters.PrimaryScreenWidth:0}x{SystemParameters.PrimaryScreenHeight:0}");
                }
                catch { }

                if (!string.IsNullOrWhiteSpace(message))
                {
                    sb.AppendLine($"Info: {message}");
                }

                if (ex != null)
                {
                    int depth = 0;
                    var cur = ex;
                    while (cur != null && depth < 10)
                    {
                        string prefix = depth == 0 ? "Exception" : $"InnerException[{depth}]";
                        sb.AppendLine($"{prefix}: {cur.GetType().FullName}: {cur.Message}");
                        sb.AppendLine($"HResult: 0x{cur.HResult:X8} | Source: {cur.Source}");
                        if (!string.IsNullOrWhiteSpace(cur.StackTrace))
                        {
                            sb.AppendLine("StackTrace:");
                            sb.AppendLine(cur.StackTrace);
                        }
                        cur = cur.InnerException;
                        depth++;
                    }
                }

                string path = TodayLogPath;
                lock (_sync)
                {
                    File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
                }
                System.Diagnostics.Debug.WriteLine(sb.ToString());
            }
            catch
            {
                // 로깅 실패로 인해 2차 크래시가 발생하지 않도록 방어
            }
        }
    }
}
