using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using BarcodePrint.Services;

namespace BarcodePrint.Model.Addons
{
    /// <summary>
    /// 3대 애드온 스튜디오에서 공통으로 사용하는 프린터 탐색 및 TSPL / GDI+ 출력 헬퍼
    /// </summary>
    public static class AddonPrintHelper
    {
        public static List<string> GetAvailablePrinters()
        {
            var result = new List<string>();
            try
            {
                var online = PrinterOnlineDetector.GetOnlinePrinters(labelPrintersOnly: false);
                if (online != null)
                {
                    foreach (var p in online)
                    {
                        if (!string.IsNullOrWhiteSpace(p.Name) && !result.Contains(p.Name))
                            result.Add(p.Name);
                    }
                }
            }
            catch { }

            try
            {
                foreach (string p in PrinterSettings.InstalledPrinters)
                {
                    if (!string.IsNullOrWhiteSpace(p) && !result.Contains(p))
                        result.Add(p);
                }
            }
            catch { }

            // 드라이버 없이 Windows 블루투스 페어링으로 생성된 가상 COM(SPP) 프린터도 선택 가능하도록 포함
            try
            {
                var btPrinters = UsbPrinterHelper.GetDriverlessBluetoothComPrinters();
                foreach (var bt in btPrinters)
                {
                    if (!string.IsNullOrWhiteSpace(bt.Name) && !result.Contains(bt.Name))
                        result.Add(bt.Name);
                }
            }
            catch { }

            return result;
        }

        public static bool IsXprinterName(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return false;
            return printerName.IndexOf("xprinter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   printerName.IndexOf("xp-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   printerName.IndexOf("xp ", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string GetWindowsDefaultPrinterName()
        {
            try
            {
                var ps = new PrinterSettings();
                return ps.PrinterName ?? "";
            }
            catch
            {
                return "";
            }
        }

        /// <summary>
        /// 프로그램 실행 시 자동 연결 프린터 결정:
        /// 1) 첫 실행이 아닌 경우: 마지막 연결된 프린터가 목록에 있으면 자동 선택
        /// 2) 첫 실행(또는 마지막 프린터 미존재):
        ///    - Windows 기본 프린터가 Xprinter이면 해당 프린터 자동 연결
        ///    - 아니라면 설치된 Xprinter 대수 확인: 1대면 자동 연결, 2대 이상이면 준비(온라인) 상태인 프린터 자동 연결
        /// </summary>
        public static string ResolvePreferredPrinter(List<string> printers)
        {
            if (printers == null || printers.Count == 0) return "";

            // 1. 첫 실행이 아닌 경우: 마지막 연결된 프린터 우선 선택
            string saved = AppSettings.Default.LastSelectedPrinterName ?? "";
            if (!string.IsNullOrWhiteSpace(saved))
            {
                var matched = printers.FirstOrDefault(p => p.Equals(saved, StringComparison.OrdinalIgnoreCase));
                if (matched != null) return matched;
            }

            // 2. 첫 실행(또는 마지막 프린터 제거됨): Windows 기본 프린터가 Xprinter인지 확인
            string winDefault = GetWindowsDefaultPrinterName();
            if (!string.IsNullOrWhiteSpace(winDefault) && IsXprinterName(winDefault))
            {
                var defaultMatch = printers.FirstOrDefault(p => p.Equals(winDefault, StringComparison.OrdinalIgnoreCase));
                if (defaultMatch != null) return defaultMatch;
            }

            // 3. 기본 프린터가 Xprinter가 아닌 경우: 설치된 Xprinter 대수 확인
            var xprinters = printers.Where(IsXprinterName).ToList();
            if (xprinters.Count == 1)
            {
                return xprinters[0];
            }
            if (xprinters.Count > 1)
            {
                // 2대 이상 설치된 경우 각 프린터의 상태를 조회하여 준비(온라인) 상태인 프린터를 자동 연결
                foreach (var xp in xprinters)
                {
                    try
                    {
                        if (PrinterOnlineDetector.CheckIsPrinterOnline(xp))
                        {
                            return xp;
                        }
                    }
                    catch { }
                }
                return xprinters[0];
            }

            // 4. Xprinter가 없는 경우 기존 라벨 프린터 키워드 또는 첫 번째 프린터 폴백
            var fallbackLabel = printers.FirstOrDefault(p =>
                p.IndexOf("4B", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("Label", StringComparison.OrdinalIgnoreCase) >= 0);

            return fallbackLabel ?? printers[0];
        }

        public static void SavePreferredPrinter(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return;
            try
            {
                if (!string.Equals(AppSettings.Default.LastSelectedPrinterName, printerName, StringComparison.Ordinal))
                {
                    AppSettings.Default.LastSelectedPrinterName = printerName;
                    AppSettings.Default.Save();
                }
            }
            catch { }
        }

        public static int GetTargetPrinterDpi(string printerName)
        {
            try
            {
                int manualDpi = AppSettings.Default?.PrinterDpi ?? 0;
                if (manualDpi == 203 || manualDpi == 300) return manualDpi;

                int resolved = PrinterService.ResolvePrinterDpi(printerName);
                if (resolved >= 150 && resolved <= 1200) return resolved;
            }
            catch { }

            if (PRINT_INFO_CLASS.PrinterInfo.printer_DPI >= 150)
                return (int)PRINT_INFO_CLASS.PrinterInfo.printer_DPI;

            return 203;
        }

        /// <summary>
        /// 단일 라벨 Bitmap을 TSPL 명령으로 직접 전송(우선)하거나 Windows GDI+ PrintDocument로 출력합니다.
        /// useRibbon / useCutter가 null이면 AppSettings.Default의 전역 설정을 자동 상속합니다.
        /// </summary>
        public static bool PrintLabelBitmap(
            string printerName,
            Bitmap bitmap,
            double paperWidthMm,
            double paperHeightMm,
            int copies,
            bool isContinuous,
            bool? useRibbon,
            bool? useCutter,
            bool preferTsplDirect,
            out string errorMessage)
        {
            errorMessage = "";
            if (string.IsNullOrWhiteSpace(printerName))
            {
                errorMessage = "출력할 프린터를 선택해 주세요.";
                return false;
            }
            if (bitmap == null)
            {
                errorMessage = "출력할 이미지가 비어 있습니다.";
                return false;
            }

            int safeCopies = Math.Max(1, copies);
            var settings = AppSettings.Default;
            bool effectiveRibbon = useRibbon ?? settings.IsRibbon;
            string postAction = useCutter.HasValue
                ? (useCutter.Value ? "CUTTER" : "NONE")
                : (settings.PostPrintAction ?? "DEFAULT");

            if (preferTsplDirect)
            {
                try
                {
                    var svc = new PrinterService();
                    var cachedPrinters = new List<UsbPrinterInfo>();
                    try
                    {
                        cachedPrinters = svc.GetVerifiedPrinters(new List<string>());
                    }
                    catch { }

                    // 전역 PRINT_INFO_CLASS 백업 후 임시 적용
                    int prevWInt = PRINT_INFO_CLASS.PrinterInfo.Paper_Width;
                    int prevHInt = PRINT_INFO_CLASS.PrinterInfo.Paper_Height;
                    double prevW = PRINT_INFO_CLASS.PrinterInfo.Paper_Width_Mm;
                    double prevH = PRINT_INFO_CLASS.PrinterInfo.Paper_Height_Mm;
                    string prevType = PRINT_INFO_CLASS.PrinterInfo.PaperType;
                    bool prevRibbon = PRINT_INFO_CLASS.PrinterInfo.bRibbon;
                    int prevOffX = PRINT_INFO_CLASS.PrinterInfo.offset_X;
                    int prevOffY = PRINT_INFO_CLASS.PrinterInfo.offset_Y;
                    float prevDpi = PRINT_INFO_CLASS.PrinterInfo.printer_DPI;
                    int prevGap = PRINT_INFO_CLASS.PrinterInfo.nGAP;
                    double prevBlineOff = PRINT_INFO_CLASS.PrinterInfo.BlineOffset;
                    int prevSpeed = PRINT_INFO_CLASS.PrinterInfo.nPrintSpeed;
                    int prevDark = PRINT_INFO_CLASS.PrinterInfo.nDarkness;

                    try
                    {
                        int targetDpi = GetTargetPrinterDpi(printerName);
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Width = (int)Math.Round(paperWidthMm);
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Height = (int)Math.Round(paperHeightMm);
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Width_Mm = paperWidthMm;
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Height_Mm = paperHeightMm;

                        if (isContinuous)
                        {
                            PRINT_INFO_CLASS.PrinterInfo.PaperType = PAPER_TYPE.CONTINEUS;
                        }
                        else
                        {
                            string pt = settings.PaperType ?? "GAP";
                            bool isBline = pt == "BLINE" || string.Equals(pt, "BLACK_MARK", StringComparison.OrdinalIgnoreCase);
                            PRINT_INFO_CLASS.PrinterInfo.PaperType = isBline
                                ? PAPER_TYPE.BLINE
                                : (pt == "CONTINUOUS" ? PAPER_TYPE.CONTINEUS : PAPER_TYPE.GAP);
                        }

                        PRINT_INFO_CLASS.PrinterInfo.bRibbon = effectiveRibbon;
                        PRINT_INFO_CLASS.PrinterInfo.offset_X = settings.PrinterOffsetX;
                        PRINT_INFO_CLASS.PrinterInfo.offset_Y = settings.PrinterOffsetY;
                        PRINT_INFO_CLASS.PrinterInfo.printer_DPI = targetDpi;
                        PRINT_INFO_CLASS.PrinterInfo.nGAP = Math.Max(0, settings.GapHeight);
                        PRINT_INFO_CLASS.PrinterInfo.BlineOffset = settings.BlineOffset;
                        PRINT_INFO_CLASS.PrinterInfo.nPrintSpeed = Math.Max(2, Math.Min(8, settings.PrintSpeed));
                        PRINT_INFO_CLASS.PrinterInfo.nDarkness = Math.Max(1, Math.Min(15, settings.PrintDarkness));

                        string postCmd = BuildAddonPostPrintCommands(
                            postAction,
                            settings.PostPrintOffset,
                            settings.LimitFeedMm,
                            paperHeightMm,
                            isContinuous,
                            settings.PostPrintCutTrigger,
                            settings.PostPrintCutInterval,
                            safeCopies);
                        byte[] tsplBytes = PrintManager.ConvertBitmapToTSPL_(bitmap, safeCopies, postCmd);

                        if (svc.SendLabelPrintBytes(printerName, tsplBytes, cachedPrinters, out string tsplErr))
                        {
                            return true;
                        }
                        errorMessage = tsplErr;
                    }
                    finally
                    {
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Width = prevWInt;
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Height = prevHInt;
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Width_Mm = prevW;
                        PRINT_INFO_CLASS.PrinterInfo.Paper_Height_Mm = prevH;
                        PRINT_INFO_CLASS.PrinterInfo.PaperType = prevType;
                        PRINT_INFO_CLASS.PrinterInfo.bRibbon = prevRibbon;
                        PRINT_INFO_CLASS.PrinterInfo.offset_X = prevOffX;
                        PRINT_INFO_CLASS.PrinterInfo.offset_Y = prevOffY;
                        PRINT_INFO_CLASS.PrinterInfo.printer_DPI = prevDpi;
                        PRINT_INFO_CLASS.PrinterInfo.nGAP = prevGap;
                        PRINT_INFO_CLASS.PrinterInfo.BlineOffset = prevBlineOff;
                        PRINT_INFO_CLASS.PrinterInfo.nPrintSpeed = prevSpeed;
                        PRINT_INFO_CLASS.PrinterInfo.nDarkness = prevDark;
                    }
                }
                catch (Exception ex)
                {
                    errorMessage = ex.Message;
                }
            }

            // Fallback: Windows 표준 스풀러 GDI+ PrintDocument 출력
            try
            {
                string cleanName = printerName.Replace("[블루투스]", "").Replace("[네트워크]", "").Trim();
                using (var printDoc = new PrintDocument())
                {
                    printDoc.PrinterSettings.PrinterName = cleanName;
                    printDoc.PrinterSettings.Copies = (short)Math.Min(short.MaxValue, safeCopies);
                    printDoc.PrintController = new StandardPrintController();

                    int wHundredths = Math.Max(40, (int)Math.Round(paperWidthMm / 25.4 * 100.0));
                    int hHundredths = Math.Max(40, (int)Math.Round(paperHeightMm / 25.4 * 100.0));
                    printDoc.DefaultPageSettings.PaperSize = new PaperSize("CustomLabel", wHundredths, hHundredths);
                    printDoc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

                    printDoc.PrintPage += (s, ev) =>
                    {
                        ev.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        ev.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                        ev.Graphics.DrawImage(bitmap, ev.PageBounds);
                        ev.HasMorePages = false;
                    };

                    printDoc.Print();
                    errorMessage = "";
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMessage = string.IsNullOrEmpty(errorMessage) ? ex.Message : $"{errorMessage} / GDI+ Fallback 실패: {ex.Message}";
                return false;
            }
        }

        public static string BuildAddonPostPrintCommands(
            string postPrintAction,
            int postPrintOffset,
            double limitFeedMm,
            double paperHeightMm = 0,
            bool isContinuous = false,
            string cutTrigger = "EVERY_PAGE",
            int cutInterval = 1,
            int copies = 1)
        {
            var sb = new System.Text.StringBuilder();
            if (postPrintOffset != 0) sb.Append($"OFFSET {postPrintOffset} mm\r\n");
            double effectiveLimit = limitFeedMm > 0 ? Math.Min(1700.0, limitFeedMm) : 0;
            if (isContinuous || paperHeightMm > 250)
            {
                effectiveLimit = Math.Max(effectiveLimit, Math.Min(1700.0, Math.Max(paperHeightMm + 50, 1700.0)));
            }
            if (effectiveLimit > 0)
            {
                sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "LIMITFEED {0:F1} mm\r\n", effectiveLimit));
            }
            switch (postPrintAction)
            {
                case "CUTTER":
                    sb.Append("SET PEEL OFF\r\nSET TEAR OFF\r\n");
                    switch (cutTrigger)
                    {
                        case "AFTER_COPIES": sb.Append($"SET CUTTER {Math.Max(1, copies)}\r\n"); break;
                        case "AFTER_JOB": sb.Append("SET CUTTER BATCH\r\n"); break;
                        case "CUSTOM_INTERVAL": sb.Append($"SET CUTTER {Math.Max(1, cutInterval)}\r\n"); break;
                        default: sb.Append("SET CUTTER 1\r\n"); break;
                    }
                    sb.Append("SET BACK ON\r\n");
                    break;
                case "TEAR":
                    sb.Append("SET CUTTER OFF\r\nSET PEEL OFF\r\nSET TEAR ON\r\n");
                    break;
                case "PEEL":
                    sb.Append("SET CUTTER OFF\r\nSET TEAR OFF\r\nSET PEEL ON\r\n");
                    break;
                case "NONE":
                    sb.Append("SET CUTTER OFF\r\nSET TEAR OFF\r\nSET PEEL OFF\r\n");
                    break;
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        public static string OpenPrinterSettingsDialog(System.Windows.FrameworkElement anchorElement, string currentPrinterName)
        {
            try
            {
                System.Windows.Window owner = (anchorElement != null ? System.Windows.Window.GetWindow(anchorElement) : null)
                    ?? System.Windows.Application.Current?.MainWindow;
                System.Windows.Window validOwner = (owner != null && owner.IsLoaded && owner.IsVisible) ? owner : null;

                var vm = new BarcodePrint.ViewModel.MainViewModel();
                if (!string.IsNullOrWhiteSpace(currentPrinterName))
                {
                    if (vm.AvailablePrinters != null && !vm.AvailablePrinters.Contains(currentPrinterName))
                    {
                        vm.AvailablePrinters.Add(currentPrinterName);
                    }
                    vm.SelectedPrinterName = currentPrinterName;
                    vm.TargetPrinterName = currentPrinterName;
                }

                var win = new BarcodePrint.WpfView.PrinterSettingsWindow
                {
                    DataContext = vm,
                    Owner = validOwner
                };
                win.ShowDialog();
                vm.StopRealtimeStatusMonitoring();

                return !string.IsNullOrWhiteSpace(AppSettings.Default.LastSelectedPrinterName)
                    ? AppSettings.Default.LastSelectedPrinterName
                    : vm.SelectedPrinterName;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    string.Format(LocalizationService.Instance["Loc_08de9673"], ex.Message),
                    "LabelMaster",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return null;
            }
        }
    }
}
