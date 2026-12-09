using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BarcodePrint.Model;

namespace BarcodePrint.WpfView
{
    /// <summary>
    /// 실제 온라인 상태인 프린터를 검색하고 즉시 연결하는 다이얼로그 (불필요한 마법사 단계 제거)
    /// </summary>
    public partial class PrinterSetupWizardDialog : Window
    {
        private List<OnlinePrinterItem> _onlinePrinters = new List<OnlinePrinterItem>();

        public PrinterSetupWizardDialog()
        {
            InitializeComponent();
            Loaded += (s, e) => LoadPrinters();
            Activated += (s, e) =>
            {
                // 사용자가 외부에서 프린터 전원을 켜거나 케이블을 꽂고 돌아왔을 때 자동 갱신
                if (_onlinePrinters == null || _onlinePrinters.Count == 0)
                {
                    LoadPrinters();
                }
            };
        }

        private void LoadPrinters()
        {
            CboPrinters.Items.Clear();

            var settings = AppSettings.Default;
            string lastSelected = settings.LastSelectedPrinterName ?? "";

            // 캐시 무효화 후 최신 하드웨어 상태 실시간 탐색
            UsbPrinterHelper.InvalidatePrinterCache();
            PrinterOnlineDetector.InvalidateCache();

            // "프린터 환경 설정"과 동일하게 시스템에 설치된 모든 Xprinter 지원 프린터 조회
            var allPrinters = UsbPrinterHelper.GetConnectedUsbPrinters();
            _onlinePrinters = new List<OnlinePrinterItem>();

            foreach (var p in allPrinters)
            {
                bool isOnline = false;
                if (p.Type.Equals("USB", StringComparison.OrdinalIgnoreCase))
                {
                    isOnline = BarcodePrint.Services.PrinterService.IsUsbPortConnected(p.PortName, p.Name);
                }
                else if (p.Type.Equals("LAN", StringComparison.OrdinalIgnoreCase))
                {
                    isOnline = PrinterOnlineDetector.IsLanPortReachable(p.PortName);
                }
                else if (p.Type.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase))
                {
                    isOnline = UsbPrinterHelper.IsBluetoothDeviceConnected(p.FriendlyName ?? p.Name, p.PortName);
                }

                _onlinePrinters.Add(new OnlinePrinterItem
                {
                    Name = p.Name,
                    PortName = p.PortName,
                    DriverName = p.FriendlyName,
                    ConnectionType = p.Type,
                    IsOnline = isOnline,
                    IsLabelPrinter = true
                });
            }

            if (_onlinePrinters.Count > 0)
            {
                TxtPrinterNotice.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_4fa0cced"], _onlinePrinters.Count);
                TxtPrinterNotice.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));

                int targetIdx = -1;
                for (int i = 0; i < _onlinePrinters.Count; i++)
                {
                    var item = _onlinePrinters[i];
                    string display = $"{item.Name} ({item.ConnectionType}: {item.PortName})";
                    var cboItem = new ComboBoxItem
                    {
                        Content = display,
                        Tag = item
                    };
                    CboPrinters.Items.Add(cboItem);

                    if (!string.IsNullOrEmpty(lastSelected) && item.Name.Equals(lastSelected, StringComparison.OrdinalIgnoreCase))
                    {
                        targetIdx = i;
                    }
                }

                if (targetIdx < 0)
                {
                    int firstOnlineIdx = _onlinePrinters.FindIndex(p => p.IsOnline);
                    targetIdx = firstOnlineIdx >= 0 ? firstOnlineIdx : 0;
                }

                CboPrinters.SelectedIndex = targetIdx;
            }
            else
            {
                TxtPrinterNotice.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_99719cc8"];
                TxtPrinterNotice.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));

                var emptyItem = new ComboBoxItem
                {
                    Content = "(설치된 라벨 프린터 없음 - 드라이버 확인 후 새로고침)",
                    Tag = null,
                    IsEnabled = false
                };
                CboPrinters.Items.Add(emptyItem);
                CboPrinters.SelectedIndex = 0;

                TxtSelectedPrinterPort.Text = BarcodePrint.Services.LocalizationService.Instance["UI_f64912d2"];
                TxtSelectedPrinterStatus.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_f6bc098a"];
                TxtSelectedPrinterStatus.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            }
        }

        private OnlinePrinterItem GetSelectedPrinterItem()
        {
            if (CboPrinters.SelectedItem is ComboBoxItem cboItem && cboItem.Tag is OnlinePrinterItem item)
            {
                return item;
            }
            return null;
        }

        public string GetSelectedPrinterName()
        {
            var item = GetSelectedPrinterItem();
            if (item != null) return item.Name;
            return "";
        }

        private void OnPrinterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = GetSelectedPrinterItem();
            if (item != null)
            {
                string portDisplay = FormatCompactPort(item.PortName, item.ConnectionType);
                string driverDisplay = !string.IsNullOrEmpty(item.DriverName) ? $" | 드라이버: {item.DriverName}" : "";
                TxtSelectedPrinterPort.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_120cbce1"], portDisplay, driverDisplay);
                TxtSelectedPrinterStatus.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_f92d6ad7"];
                TxtSelectedPrinterStatus.Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                TxtPrinterNotice.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_e57f5fb0"], item.Name, item.ConnectionType, portDisplay);
                TxtPrinterNotice.Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235));
            }
            else
            {
                TxtSelectedPrinterPort.Text = BarcodePrint.Services.LocalizationService.Instance["UI_f64912d2"];
                TxtSelectedPrinterStatus.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_46137898"];
                TxtSelectedPrinterStatus.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
            }
        }

        /// <summary>
        /// 창을 닫지 않고 선택한 프린터로 즉시 연결 설정 적용
        /// </summary>
        private void OnApplyConnectClick(object sender, RoutedEventArgs e)
        {
            string selected = GetSelectedPrinterName();
            if (string.IsNullOrEmpty(selected))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_84a3febf"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var settings = AppSettings.Default;
            settings.LastSelectedPrinterName = selected;
            settings.Save();

            MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_bff7686a"], selected), BarcodePrint.Services.LocalizationService.Instance["Loc_6d04fc39"], MessageBoxButton.OK, MessageBoxImage.Information);

            OnPrinterSelectionChanged(null, null);
        }

        private string FormatCompactPort(string portName, string connType)
        {
            if (string.IsNullOrWhiteSpace(portName) || portName == "-")
            {
                return !string.IsNullOrEmpty(connType) && connType != "UNKNOWN" ? $"({connType})" : "-";
            }

            string clean = portName.Trim();

            // WSD 포트 (예: WSD-72b83aa8-db38-4c06-b3a7-4b0207bdab8b) -> 간략화
            if (clean.StartsWith("WSD", StringComparison.OrdinalIgnoreCase))
            {
                return $"WSD ({connType})";
            }

            // TCP/IP IP_ 포트 (예: IP_192.168.0.100) -> 192.168.0.100 (LAN)
            if (clean.StartsWith("IP_", StringComparison.OrdinalIgnoreCase))
            {
                return $"{clean.Substring(3)} ({connType})";
            }

            // 16자 이상 긴 포트명 축약
            if (clean.Length > 16)
            {
                return $"{clean.Substring(0, 13)}... ({connType})";
            }

            return $"{clean} ({connType})";
        }

        private void OnRefreshPrintersClick(object sender, RoutedEventArgs e)
        {
            LoadPrinters();
        }

        private bool SendDirectTsplCommand(string cmd, out string err)
        {
            err = "";
            string printerName = GetSelectedPrinterName();
            if (string.IsNullOrEmpty(printerName))
            {
                err = "프린터가 선택되지 않았습니다.";
                return false;
            }

            var item = GetSelectedPrinterItem();
            var cachedPrinters = new List<UsbPrinterInfo>();
            if (item != null)
            {
                cachedPrinters.Add(new UsbPrinterInfo
                {
                    Name = item.Name,
                    FriendlyName = item.Name.Replace("[블루투스]", "").Trim(),
                    PortName = item.PortName,
                    Type = item.ConnectionType,
                    Address = item.PortName
                });
            }

            var svc = new BarcodePrint.Services.PrinterService();
            return svc.SendTsplRawCommand(printerName, cmd, cachedPrinters, out err);
        }

        private bool EnsurePrinterForAction(string actionName, out string printerName)
        {
            printerName = GetSelectedPrinterName();
            if (string.IsNullOrEmpty(printerName))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_5083d2a1"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var item = GetSelectedPrinterItem();
            if (item != null && !item.IsOnline)
            {
                string onlineHint = "";
                var onlinePrinters = _onlinePrinters.Where(p => p.IsOnline).ToList();
                if (onlinePrinters.Count > 0)
                {
                    onlineHint = $"\n\n💡 현재 PC에 정상 온라인(전원 켜짐/연결됨)인 프린터:\n▶ {string.Join("\n▶ ", onlinePrinters.Select(p => p.Name))}";
                }

                var res = MessageBox.Show(
                    $"⚠️ 현재 선택된 프린터 [{printerName}]는 전원이 꺼져 있거나 오프라인 상태입니다.\n\n" +
                    "프린터 전원을 켜고 USB 케이블이 제대로 꽂혀 있는지 확인해주세요." +
                    onlineHint + "\n\n그래도 명령 전송을 시도하시겠습니까?",
                    $"{actionName} - 프린터 오프라인 경고",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                return res == MessageBoxResult.Yes;
            }

            return true;
        }

        private void OnQuickTestFeedClick(object sender, RoutedEventArgs e)
        {
            if (!EnsurePrinterForAction("연결테스트", out string printerName)) return;

            try
            {
                bool ok = SendDirectTsplCommand("FORMFEED\r\n", out string err);
                if (ok)
                {
                    MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_24ecab42"], printerName), BarcodePrint.Services.LocalizationService.Instance["Loc_36175d05"], MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_6de3104c"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_23f2e619"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnQuickCalibrateClick(object sender, RoutedEventArgs e)
        {
            if (!EnsurePrinterForAction("용지센싱", out string printerName)) return;

            try
            {
                // 안드로이드 TsplImageBuilder 표준 센서 보정: GAP 2mm 설정 -> CLS -> GAPDETECT 단일 수행 (중복 AUTODETECT 및 HOME 제거)
                string cmd = "GAP 2 mm,0 mm\r\nCLS\r\nGAPDETECT\r\n";
                bool ok = SendDirectTsplCommand(cmd, out string err);
                if (ok)
                {
                    MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2510955a"], printerName), BarcodePrint.Services.LocalizationService.Instance["Loc_e49c128f"], MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_3f4f8610"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_dfe8cfa3"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnQuickSelfTestClick(object sender, RoutedEventArgs e)
        {
            if (!EnsurePrinterForAction("셀프 테스트", out string printerName)) return;

            var res = MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2f21f8b8"], printerName), BarcodePrint.Services.LocalizationService.Instance["Loc_d8493a55"], MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return;

            try
            {
                bool ok = SendDirectTsplCommand("SELFTEST\r\n", out string err);
                if (ok)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_d080b269"], BarcodePrint.Services.LocalizationService.Instance["Loc_4ed1c7b4"], MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_b5d55fb1"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_ba9d7434"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void OnQuickPrinterInfoClick(object sender, RoutedEventArgs e)
        {
            if (!EnsurePrinterForAction("정보조회", out string printerName)) return;

            var prevCursor = System.Windows.Input.Mouse.OverrideCursor;
            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
            try
            {
                var item = GetSelectedPrinterItem();
                var svc = new BarcodePrint.Services.PrinterService();
                // 전체 프린터 목록 전수조사(GetVerifiedPrinters)를 건너뛰고 선택된 포트 정보 직접 주입으로 즉시 조회 (초고속)
                var cachedPrinters = new System.Collections.Generic.List<BarcodePrint.Model.UsbPrinterInfo>();
                if (item != null)
                {
                    cachedPrinters.Add(new BarcodePrint.Model.UsbPrinterInfo
                    {
                        Name = printerName,
                        PortName = item.PortName,
                        Type = item.ConnectionType
                    });
                }
                var details = await System.Threading.Tasks.Task.Run(() => svc.GetPrinterHardwareDetails(printerName, cachedPrinters));

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[🖨️ {printerName} 하드웨어 상세 정보]");
                if (item != null)
                {
                    sb.AppendLine($"• 포트: {item.PortName} ({item.ConnectionType})");
                    sb.AppendLine($"• 드라이버: {item.DriverName}");
                }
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

        private void OnConnectClick(object sender, RoutedEventArgs e)
        {
            string selected = GetSelectedPrinterName();
            if (string.IsNullOrEmpty(selected))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_28c960db"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var settings = AppSettings.Default;
            settings.LastSelectedPrinterName = selected;
            settings.Save();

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
