using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using BarcodePrint.Model;

namespace BarcodePrint.Services
{
    public class PrinterService : IPrinterService
    {
        private static readonly Guid UsbPrintGuid = new Guid("28D78FAD-5A12-11D1-AE5B-0000F803A8C2");

        #region Win32 API Imports for USB Direct Communication
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr h, uint f);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr e, ref Guid g, uint i, ref SP_DEVICE_INTERFACE_DATA d);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, uint size, ref uint req, ref SP_DEVINFO_DATA devInfo);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, uint size, ref uint req, IntPtr devInfo);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }
        #endregion

        #region Win32 Spooler API Imports for Status
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PRINTER_DEFAULTS
        {
            public IntPtr pDatatype;
            public IntPtr pDevMode;
            public uint DesiredAccess;
        }

        [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, ref PRINTER_DEFAULTS pDefault);

        [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GetPrinter(IntPtr hPrinter, int Level, IntPtr pPrinter, int cbBuf, ref int pcbNeeded);

        [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr hPrinter);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PRINTER_INFO_2
        {
            public string pServerName;
            public string pPrinterName;
            public string pShareName;
            public string pPortName;
            public string pDriverName;
            public string pComment;
            public string pLocation;
            public IntPtr pDevMode;
            public string pSepFile;
            public string pPrintProcessor;
            public string pDatatype;
            public string pParameters;
            public IntPtr pSecurityDescriptor;
            public uint Attributes;
            public uint Priority;
            public uint DefaultPriority;
            public uint StartTime;
            public uint UntilTime;
            public uint Status;
            public uint cJobs;
            public uint AveragePPM;
        }
        #endregion

        public List<UsbPrinterInfo> GetVerifiedPrinters(List<string> authenticatedSerials)
        {
            try
            {
                // LabelMaster Basic v2는 모든 Xprinter 라벨 프린터를 시리얼 제한 없이 지원하므로
                // 암호화 시리얼 필터(authenticatedSerials)로 인해 실제 연결된 프린터가 배제되지 않도록 전체 조회
                return UsbPrinterHelper.GetConnectedUsbPrinters(null, null) ?? new List<UsbPrinterInfo>();
            }
            catch (Exception ex)
            {
                PrinterSerialLogger.LogError("프린터 목록 조회 실패", ex);
                return new List<UsbPrinterInfo>();
            }
        }

        public string GetEffectivePrinterPort(UsbPrinterInfo printer, string printerName = null)
        {
            string pName = printerName ?? printer?.Name ?? "";
            bool isBt = pName.StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase) ||
                        pName.StartsWith("[BT]", StringComparison.OrdinalIgnoreCase) ||
                        pName.Contains("블루투스") ||
                        (printer != null && printer.Type.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase));
            bool isLan = pName.StartsWith("[네트워크]", StringComparison.OrdinalIgnoreCase) ||
                         (printer != null && printer.Type.Equals("LAN", StringComparison.OrdinalIgnoreCase));

            if (isBt)
            {
                // 0) 드라이버리스 [BT] 장치명 또는 PortName에 COMx가 명시되어 있으면 최우선 반환
                if (printer != null && !string.IsNullOrEmpty(printer.PortName) && Regex.IsMatch(printer.PortName, @"^COM\d+$", RegexOptions.IgnoreCase))
                {
                    return printer.PortName.ToUpperInvariant();
                }
                var comInName = Regex.Match(pName, @"\b(COM\d+)\b", RegexOptions.IgnoreCase);
                if (comInName.Success)
                {
                    string matchedCom = comInName.Groups[1].Value.ToUpperInvariant();
                    if (printer != null) printer.PortName = matchedCom;
                    return matchedCom;
                }

                // 1) 장치명 또는 MAC으로 레지스트리/WMI에서 실제 하드웨어 COM 포트 최우선 역조회 (오염된 캐시 자동 교정)
                string rawDevName = printer?.FriendlyName ?? pName;
                string cleanDevName = rawDevName.Replace("[블루투스]", "").Replace("[BT]", "").Trim();
                string resolved = UsbPrinterHelper.GetBluetoothPortForDeviceName(cleanDevName);
                if (string.IsNullOrEmpty(resolved) && cleanDevName != rawDevName)
                {
                    resolved = UsbPrinterHelper.GetBluetoothPortForDeviceName(rawDevName);
                }
                if (!string.IsNullOrEmpty(resolved))
                {
                    if (printer != null) printer.PortName = resolved;
                    return resolved;
                }

                if (printer != null && !string.IsNullOrEmpty(printer.Address) && !printer.Address.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                {
                    string macPort = UsbPrinterHelper.FindComPortForBluetoothMac(printer.Address);
                    if (!string.IsNullOrEmpty(macPort))
                    {
                        printer.PortName = macPort;
                        return macPort;
                    }
                }

                // 2) 역조회가 안 될 때만 printer.PortName 사용
                if (printer != null && !string.IsNullOrEmpty(printer.PortName) && !printer.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(printer.PortName, @"COM\d+", RegexOptions.IgnoreCase))
                {
                    return printer.PortName;
                }

                // 3) AppSettings에 저장/선택된 BluetoothPortName 확인 (현재 시스템에 실제로 존재하는 포트일 때만 반영)
                var st = AppSettings.Default;
                if (st != null && !string.IsNullOrEmpty(st.BluetoothPortName) && Regex.IsMatch(st.BluetoothPortName, @"COM\d+", RegexOptions.IgnoreCase))
                {
                    string configuredPort = Regex.Match(st.BluetoothPortName, @"COM\d+", RegexOptions.IgnoreCase).Value.ToUpper();
                    var available = UsbPrinterHelper.GetAvailableComPorts();
                    if (available.Contains(configuredPort, StringComparer.OrdinalIgnoreCase))
                    {
                        if (printer != null) printer.PortName = configuredPort;
                        return configuredPort;
                    }
                }

                // 4) pName 또는 printer.Address 자체에 COM 포트 번호가 포함된 경우
                var m = Regex.Match(pName, @"COM\d+", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string pPort = m.Value.ToUpper();
                    if (printer != null) printer.PortName = pPort;
                    return pPort;
                }
                if (printer != null && !string.IsNullOrEmpty(printer.Address))
                {
                    var mAddr = Regex.Match(printer.Address, @"COM\d+", RegexOptions.IgnoreCase);
                    if (mAddr.Success)
                    {
                        string addrPort = mAddr.Value.ToUpper();
                        printer.PortName = addrPort;
                        return addrPort;
                    }
                }

                // 포트가 없으면 빈 문자열 반환 (절대 다른 장치의 포트로 오접속하지 않음)
                return "";
            }
            if (isLan)
            {
                if (printer != null && !string.IsNullOrEmpty(printer.PortName) && !printer.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
                {
                    return printer.PortName;
                }
                var st = AppSettings.Default;
                return $"{st?.TcpPrinterIp ?? "192.168.0.50"}:{st?.TcpPrinterPort ?? 9100}";
            }

            if (!string.IsNullOrEmpty(printer?.PortName) && !printer.PortName.Equals("USB001", StringComparison.OrdinalIgnoreCase))
            {
                return printer.PortName;
            }

            if (!string.IsNullOrEmpty(pName))
            {
                string spoolerPort = GetSpoolerPrinterPort(pName);
                if (!string.IsNullOrEmpty(spoolerPort))
                {
                    if (printer != null) printer.PortName = spoolerPort;
                    return spoolerPort;
                }
            }

            return (!string.IsNullOrEmpty(printer?.PortName)) ? printer.PortName : "USB001";
        }

        public static string GetSpoolerPrinterPort(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return null;
            IntPtr hPrinter = IntPtr.Zero;
            PRINTER_DEFAULTS defaults = new PRINTER_DEFAULTS { DesiredAccess = 0x00000008 };
            try
            {
                if (!OpenPrinter(printerName, out hPrinter, ref defaults)) return null;
                int pcbNeeded = 0;
                GetPrinter(hPrinter, 2, IntPtr.Zero, 0, ref pcbNeeded);
                if (pcbNeeded <= 0) return null;

                IntPtr pPrinter = Marshal.AllocHGlobal(pcbNeeded);
                try
                {
                    if (GetPrinter(hPrinter, 2, pPrinter, pcbNeeded, ref pcbNeeded))
                    {
                        var pInfo = Marshal.PtrToStructure<PRINTER_INFO_2>(pPrinter);
                        if (!string.IsNullOrWhiteSpace(pInfo.pPortName))
                        {
                            return pInfo.pPortName.Trim();
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pPrinter);
                }
            }
            catch { }
            finally
            {
                if (hPrinter != IntPtr.Zero) ClosePrinter(hPrinter);
            }
            return null;
        }

        /// <summary>
        /// 백그라운드 상태 감지 (포트 점유/블로킹을 유발하지 않는 경량 상태 점검)
        /// </summary>
        public void CheckRealtimePrinterStatus(string printerName, List<UsbPrinterInfo> cachedPrinters, out string badgeText, out string badgeColor)
        {
            if (string.IsNullOrEmpty(printerName))
            {
                badgeText = "🔴 프린터 미선택";
                badgeColor = "#D32F2F";
                return;
            }

            var info = cachedPrinters?.FirstOrDefault(p => p.Name.Equals(printerName, StringComparison.OrdinalIgnoreCase));
            if (info != null && (!info.IsPaired || printerName.Contains("(페어링 필요)")))
            {
                badgeText = "🟠 미페어링 (페어링 필요)";
                badgeColor = "#F59E0B";
                return;
            }

            bool isBt = printerName.StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase) ||
                        printerName.Contains("블루투스") ||
                        (info != null && info.Type.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase));
            bool isLan = printerName.StartsWith("[네트워크]", StringComparison.OrdinalIgnoreCase) ||
                         (info != null && info.Type.Equals("LAN", StringComparison.OrdinalIgnoreCase));

            string connType = isBt ? "Bluetooth" : (isLan ? "LAN" : "USB");
            string portName = GetEffectivePrinterPort(info, printerName);

            try
            {
                // 1) 블루투스 프린터: 주기적 백그라운드 타이머에서 실제 RFCOMM 시리얼 포트를 Open/Close 하면 드라이버 병목 및 딜레이가 발생하므로,
                //    할당된 가상 COM 포트의 시스템 존재 여부로 즉시 판별
                if (isBt)
                {
                    string cleanPort = Regex.Match(portName ?? "", @"COM\d+", RegexOptions.IgnoreCase).Value;
                    if (!string.IsNullOrEmpty(cleanPort) && UsbPrinterHelper.GetAvailableComPorts().Contains(cleanPort, StringComparer.OrdinalIgnoreCase))
                    {
                        badgeText = "🟢 정상 준비 (Ready)";
                        badgeColor = "#22C55E";
                    }
                    else
                    {
                        badgeText = "🔴 오프라인 (블루투스 미연결 / 전원 꺼짐)";
                        badgeColor = "#DC2626";
                    }
                    return;
                }

                // 2) 네트워크(LAN) 프린터: 9100 포트에 TSPL 바이트를 매번 송신하지 않고 빠른 ARP 또는 WMI 온라인 여부로 경량 확인
                if (isLan)
                {
                    string ip = Regex.Match(portName ?? "", @"(\d{1,3}\.){3}\d{1,3}").Value;
                    if (!string.IsNullOrEmpty(ip))
                    {
                        string mac = UsbPrinterHelper.GetMacAddressFromIp(ip);
                        if (!string.IsNullOrEmpty(mac) && mac != "-")
                        {
                            badgeText = "🟢 정상 준비 (Ready)";
                            badgeColor = "#22C55E";
                            return;
                        }
                    }
                    if (PrinterOnlineDetector.CheckIsPrinterOnline(printerName))
                    {
                        badgeText = "🟢 정상 준비 (Ready)";
                        badgeColor = "#22C55E";
                        return;
                    }
                    badgeText = "🔴 오프라인 (네트워크 응답 없음 / 전원 꺼짐)";
                    badgeColor = "#DC2626";
                    return;
                }

                // 3) USB 프린터: 실제 물리적 포트 연결 여부를 SetupAPI로 즉시 확인
                string realPort = GetSpoolerPrinterPort(printerName);
                if (!string.IsNullOrEmpty(realPort))
                {
                    portName = realPort;
                    if (info != null) info.PortName = realPort;
                }

                if (!HasConnectedUsbPrinters() || !IsUsbPortConnected(portName, printerName))
                {
                    badgeText = LocalizationService.Instance["PrinterBadgeUsbOffline"];
                    badgeColor = "#DC2626";
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"실시간 상태 조회 예외: {ex.Message}");
            }

            // 2. 폴백: Windows Spooler API 기반 상태 확인
            IntPtr hPrinter = IntPtr.Zero;
            PRINTER_DEFAULTS defaults = new PRINTER_DEFAULTS { DesiredAccess = 0x00000008 /* PRINTER_ACCESS_USE */ };

            try
            {
                if (!OpenPrinter(printerName, out hPrinter, ref defaults))
                {
                    badgeText = LocalizationService.Instance["PrinterBadgeNoDevice"];
                    badgeColor = "#D32F2F";
                    return;
                }

                int pcbNeeded = 0;
                GetPrinter(hPrinter, 2, IntPtr.Zero, 0, ref pcbNeeded);
                if (pcbNeeded <= 0)
                {
                    badgeText = LocalizationService.Instance["PrinterBadgeReady"];
                    badgeColor = "#22C55E";
                    return;
                }

                IntPtr pPrinter = Marshal.AllocHGlobal(pcbNeeded);
                try
                {
                    if (GetPrinter(hPrinter, 2, pPrinter, pcbNeeded, ref pcbNeeded))
                    {
                        var pInfo = Marshal.PtrToStructure<PRINTER_INFO_2>(pPrinter);
                        uint status = pInfo.Status;
                        bool isWorkOffline = (pInfo.Attributes & 0x00000400) != 0;

                        if (!string.IsNullOrEmpty(pInfo.pPortName))
                        {
                            portName = pInfo.pPortName.Trim();
                            if (info != null) info.PortName = portName;
                        }

                        bool isUsbPhysicallyOnline = (connType == "USB") && IsUsbPortConnected(portName, printerName);

                        // USB 프린터인데 실제 물리적 USB 포트가 연결되지 않은 경우 즉시 오프라인 처리
                        if (connType == "USB" && !isUsbPhysicallyOnline)
                        {
                            badgeText = LocalizationService.Instance["PrinterBadgeUsbOffline"];
                            badgeColor = "#DC2626";
                            return;
                        }

                        // 물리적으로 USB 전원이 켜져 연결된 상태라면 Windows 스풀러의 지연된 WorkOffline/Offline 플래그를 무시하고 즉시 온라인 복구
                        if (isWorkOffline && !isUsbPhysicallyOnline)
                        {
                            badgeText = "🔴 오프라인 (WorkOffline)";
                            badgeColor = "#D32F2F";
                            return;
                        }

                        if (status == 0 || (isUsbPhysicallyOnline && (status & ~0x00000080u) == 0))
                        {
                            badgeText = "🟢 정상 준비 (Ready)";
                            badgeColor = "#22C55E";
                            return;
                        }

                        List<string> statusList = new List<string>();
                        if ((status & 0x00000001) != 0) statusList.Add("일시 중지됨");
                        if ((status & 0x00000002) != 0) statusList.Add("오류");
                        if ((status & 0x00000008) != 0) statusList.Add("용지 걸림");
                        if ((status & 0x00000010) != 0) statusList.Add("용지 없음");
                        if ((status & 0x00000080) != 0 && !isUsbPhysicallyOnline) statusList.Add("오프라인");
                        if ((status & 0x00000200) != 0) statusList.Add("바쁨 (Busy)");
                        if ((status & 0x00000400) != 0) statusList.Add("인쇄 중");
                        if ((status & 0x00100000) != 0) statusList.Add("사용자 조치 필요");
                        if ((status & 0x00400000) != 0) statusList.Add("커버 열림");

                        if (statusList.Count > 0)
                        {
                            badgeText = ((status & 0x00000010) != 0 || ((status & 0x00000080) != 0 && !isUsbPhysicallyOnline) ? "🔴 " : "🟡 ") + string.Join(", ", statusList);
                            badgeColor = ((status & 0x00000010) != 0 || ((status & 0x00000080) != 0 && !isUsbPhysicallyOnline)) ? "#EF4444" : "#F59E0B";
                        }
                        else
                        {
                            badgeText = "🟢 정상 준비 (Ready)";
                            badgeColor = "#22C55E";
                        }
                    }
                    else
                    {
                        badgeText = "🟢 정상 준비 (Ready)";
                        badgeColor = "#22C55E";
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pPrinter);
                }
            }
            catch
            {
                badgeText = "🟢 정상 준비 (Ready)";
                badgeColor = "#22C55E";
            }
            finally
            {
                if (hPrinter != IntPtr.Zero) ClosePrinter(hPrinter);
            }
        }

        public bool SendLabelPrintBytes(string printerName, byte[] tsplBytes, List<UsbPrinterInfo> cachedPrinters, out string errorMessage)
        {
            errorMessage = "";
            try
            {
                var info = cachedPrinters?.FirstOrDefault(p => p.Name.Equals(printerName, StringComparison.OrdinalIgnoreCase));
                string portName = GetEffectivePrinterPort(info, printerName);

                bool isBt = (printerName ?? "").StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase) ||
                            (printerName ?? "").StartsWith("[BT]", StringComparison.OrdinalIgnoreCase) ||
                            (printerName ?? "").Contains("블루투스") ||
                            (info != null && info.Type.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase));
                bool isDriverlessBt = (printerName ?? "").StartsWith("[BT]", StringComparison.OrdinalIgnoreCase) ||
                                      (printerName ?? "").StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase);
                bool isLan = (printerName ?? "").StartsWith("[네트워크]", StringComparison.OrdinalIgnoreCase) ||
                             (info != null && info.Type.Equals("LAN", StringComparison.OrdinalIgnoreCase));

                // 0차 시도: 드라이버리스 블루투스(COMx) 직접 전송 (스풀러 대기/오류 없이 즉시 전송)
                if (isDriverlessBt && !string.IsNullOrEmpty(portName) && Regex.IsMatch(portName, @"COM\d+", RegexOptions.IgnoreCase))
                {
                    string btCom = Regex.Match(portName, @"COM\d+", RegexOptions.IgnoreCase).Value.ToUpper();
                    try
                    {
                        using (var nativeStream = NativeSerialStream.Open(btCom))
                        {
                            if (nativeStream.IsOpen)
                            {
                                nativeStream.Write(tsplBytes, 0, tsplBytes.Length);
                                return true;
                            }
                        }
                    }
                    catch { }

                    try
                    {
                        using (var sp = new System.IO.Ports.SerialPort(btCom, 9600, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One))
                        {
                            sp.ReadTimeout = 3000;
                            sp.WriteTimeout = 3000;
                            sp.DtrEnable = true;
                            sp.RtsEnable = true;
                            sp.Handshake = System.IO.Ports.Handshake.None;
                            sp.Open();
                            sp.Write(tsplBytes, 0, tsplBytes.Length);
                            try { sp.BaseStream.Flush(); } catch { }
                            return true;
                        }
                    }
                    catch (Exception ex)
                    {
                        errorMessage = string.Format(LocalizationService.Instance["BtSerialSendFailedFmt"], btCom, ex.Message);
                        return false;
                    }
                }

                // 0차 시도: USB Direct (CreateFile) 또는 LAN TCP(9100) 직접 전송 (스풀러 대기/오프라인 플래그 우회)
                if (!isBt && !isLan && IsUsbPortConnected(portName, printerName))
                {
                    string usbPath = ResolveUsbPath(portName);
                    if (!string.IsNullOrEmpty(usbPath) && SendBytesUsbDirect(usbPath, tsplBytes))
                    {
                        return true;
                    }
                }
                else if (isLan)
                {
                    string ip = Regex.Match(portName ?? "", @"(\d{1,3}\.){3}\d{1,3}").Value;
                    if (!string.IsNullOrEmpty(ip) && SendBytesLanDirect(ip, 9100, tsplBytes))
                    {
                        return true;
                    }
                }

                // 1차 시도: Windows Print Spooler RAW 전송
                bool spoolerSuccess = PrinterHelper.SendBytesToPrinter(printerName, tsplBytes);
                if (spoolerSuccess)
                {
                    return true;
                }

                // 2차 시도: TSPL SDK 직렬 통신 폴백
                IntPtr pHandle = TSPLPrint.InitPrinter(printerName);
                if (pHandle != IntPtr.Zero)
                {
                    try
                    {
                        TSPLPrint.OpenPort(pHandle, portName);
                        int writeRes = TSPLPrint.WriteData(pHandle, tsplBytes, tsplBytes.Length);
                        TSPLPrint.ClosePort(pHandle);

                        if (writeRes > 0)
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        TSPLPrint.ReleasePrinter(pHandle);
                    }
                }

                // 3차 시도: 블루투스 가상 COM 포트(BthModem) NativeSerialStream 및 SerialPort 직접 전송 폴백
                if (!string.IsNullOrEmpty(portName) && Regex.IsMatch(portName, @"COM\d+", RegexOptions.IgnoreCase))
                {
                    string comPort = Regex.Match(portName, @"COM\d+", RegexOptions.IgnoreCase).Value.ToUpper();
                    string nativeErrMsg = null;
                    try
                    {
                        using (var nativeStream = NativeSerialStream.Open(comPort))
                        {
                            if (nativeStream.IsOpen)
                            {
                                nativeStream.Write(tsplBytes, 0, tsplBytes.Length);
                                return true;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        nativeErrMsg = ex.Message;
                        PrinterSerialLogger.WriteCommLog("BT-ERR", $"NativeSerialStream 전송 예외 ({comPort}): {ex.Message}");
                    }

                    try
                    {
                        using (var sp = new System.IO.Ports.SerialPort(comPort, 9600, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One))
                        {
                            sp.ReadTimeout = 3000;
                            sp.WriteTimeout = 3000;
                            sp.DtrEnable = true;
                            sp.RtsEnable = true;
                            sp.Handshake = System.IO.Ports.Handshake.None;
                            sp.Open();
                            sp.Write(tsplBytes, 0, tsplBytes.Length);
                            try { sp.BaseStream.Flush(); } catch { }
                            return true;
                        }
                    }
                    catch (Exception ex)
                    {
                        PrinterSerialLogger.WriteCommLog("BT-ERR", $"SerialPort 전송 예외 ({comPort}): {ex.Message}");
                        errorMessage = string.Format(LocalizationService.Instance["BtSerialSendFailedFmt"], comPort, ex.Message) + (!string.IsNullOrEmpty(nativeErrMsg) ? $" (Pipe: {nativeErrMsg})" : "");
                        return false;
                    }
                }

                errorMessage = "스풀러, TSPL SDK 및 직렬(COM) 포트 전송 모두 실패했습니다.";
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                PrinterSerialLogger.LogError("라벨 바이트 인쇄 오류", ex);
                return false;
            }
        }

        public bool SendTsplRawCommand(string printerName, string command, List<UsbPrinterInfo> cachedPrinters, out string errorMessage)
        {
            errorMessage = "";
            try
            {
                byte[] cmdBytes = System.Text.Encoding.Default.GetBytes(command);
                return SendLabelPrintBytes(printerName, cmdBytes, cachedPrinters, out errorMessage);
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// New_xPix TSPL 양방향 통신 기반 실시간 하드웨어 스펙 및 상세 정보 조회 (xPix 기준 100% 동일화)
        /// </summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _detectedPrinterDpiCache
            = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private static string NormalizePrinterCacheKey(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            return name
                .Replace("[블루투스]", "")
                .Replace("[네트워크]", "")
                .Replace("[USB]", "")
                .Replace("[BT]", "")
                .Replace("(페어링 필요)", "")
                .Replace("(가상포트 연결 필요)", "")
                .Replace("-", "")
                .Replace(" ", "")
                .Trim()
                .ToUpperInvariant();
        }

        private static int TryQueryPrinterDpiFromWmi(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return 0;
            try
            {
                string escaped = printerName.Replace("\\", "\\\\").Replace("'", "\\'");
                using (var searcher = new System.Management.ManagementObjectSearcher(
                    $"SELECT HorizontalResolution, VerticalResolution FROM Win32_Printer WHERE Name = '{escaped}'"))
                using (var results = searcher.Get())
                {
                    foreach (System.Management.ManagementObject obj in results)
                    {
                        int hRes = obj["HorizontalResolution"] != null ? Convert.ToInt32(obj["HorizontalResolution"]) : 0;
                        int vRes = obj["VerticalResolution"] != null ? Convert.ToInt32(obj["VerticalResolution"]) : 0;
                        int dpi = hRes >= 150 && hRes <= 1200 ? hRes : (vRes >= 150 && vRes <= 1200 ? vRes : 0);
                        if (dpi >= 150 && dpi <= 1200)
                            return dpi;
                    }
                }
            }
            catch { }
            return 0;
        }

        public static int ResolvePrinterDpi(string printerName, Dictionary<string, string> hardwareDetails = null)
        {
            int manualDpi = AppSettings.Default?.PrinterDpi ?? 0;
            if (manualDpi == 203 || manualDpi == 300)
            {
                return manualDpi;
            }

            string normKey = NormalizePrinterCacheKey(printerName);

            if (hardwareDetails != null)
            {
                if ((hardwareDetails.TryGetValue("해상도", out string dpiStr) || hardwareDetails.TryGetValue("DPI", out dpiStr)) &&
                    int.TryParse(Regex.Match(dpiStr ?? "", @"\d+").Value, out int parsed) &&
                    parsed >= 150 && parsed <= 1200)
                {
                    if (!string.IsNullOrWhiteSpace(printerName)) _detectedPrinterDpiCache[printerName] = parsed;
                    if (!string.IsNullOrWhiteSpace(normKey)) _detectedPrinterDpiCache[normKey] = parsed;
                    return parsed;
                }
            }

            if (!string.IsNullOrWhiteSpace(printerName))
            {
                if (_detectedPrinterDpiCache.TryGetValue(printerName, out int cachedDpi) && cachedDpi >= 150 && cachedDpi <= 1200)
                    return cachedDpi;

                if (!string.IsNullOrWhiteSpace(normKey) && _detectedPrinterDpiCache.TryGetValue(normKey, out int normCachedDpi) && normCachedDpi >= 150 && normCachedDpi <= 1200)
                    return normCachedDpi;

                // WMI(Win32_Printer)는 별도 프로세스 서비스 조회이므로 구형 드라이버 AccessViolationException 없이 안전하게 DPI 확인 가능
                int wmiDpi = TryQueryPrinterDpiFromWmi(printerName);
                if (wmiDpi >= 150 && wmiDpi <= 1200)
                {
                    _detectedPrinterDpiCache[printerName] = wmiDpi;
                    if (!string.IsNullOrWhiteSpace(normKey)) _detectedPrinterDpiCache[normKey] = wmiDpi;
                    return wmiDpi;
                }
            }

            // 이미 TSPL 양방향 통신 등으로 정상 인식된 전역 DPI(예: 300)가 있으면 203으로 덮어쓰지 않고 유지
            int globalDpi = (int)Math.Round(PRINT_INFO_CLASS.PrinterInfo.printer_DPI);
            if (globalDpi >= 150 && globalDpi <= 1200)
            {
                return globalDpi;
            }

            return 203;
        }

        public static void SyncGlobalPrinterDpi(string printerName, Dictionary<string, string> hardwareDetails = null)
        {
            int dpi = ResolvePrinterDpi(printerName, hardwareDetails);
            PRINT_INFO_CLASS.PrinterInfo.printer_DPI = dpi;
        }

        public Dictionary<string, string> GetPrinterHardwareDetails(string printerName, List<UsbPrinterInfo> cachedPrinters)
        {
            var rawDetails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(printerName))
            {
                var empty = new Dictionary<string, string>();
                empty["상태"] = "선택된 프린터 없음";
                return empty;
            }

            Func<string, string> norm = s => (s ?? "")
                .Replace("[블루투스]", "")
                .Replace("[네트워크]", "")
                .Replace("(페어링 필요)", "")
                .Replace("(가상포트 연결 필요)", "")
                .Replace("-", "")
                .Replace(" ", "")
                .Trim()
                .ToUpperInvariant();

            string targetKey = norm(printerName);
            var info = cachedPrinters?.FirstOrDefault(p => norm(p.Name).Equals(targetKey) || norm(p.FriendlyName).Equals(targetKey));

            if (info != null && (!info.IsPaired || info.Name.Contains("(페어링 필요)") || printerName.Contains("(페어링 필요)")))
            {
                var unp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                unp["MODEL"] = info.FriendlyName;
                unp["SERIAL"] = !string.IsNullOrEmpty(info.Serial) && info.Serial != "-" ? info.Serial : "-";
                unp["MAC"] = !string.IsNullOrEmpty(info.Serial) && info.Serial != "-" ? info.Serial : "-";
                unp["TYPE"] = "Bluetooth";
                unp["PORT"] = "미할당 (페어링 필요)";
                unp["상태"] = "⚠️ 미페어링 장치 (페어링 필요)";
                unp["STATUS"] = "⚠️ 미페어링 장치 ([⚡ 연결 및 점검] 버튼을 누르면 페어링이 진행됩니다)";
                return unp;
            }

            bool isBt = printerName.StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase) ||
                        printerName.Contains("블루투스") ||
                        (info != null && info.Type.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase));
            bool isLan = printerName.StartsWith("[네트워크]", StringComparison.OrdinalIgnoreCase) ||
                         (info != null && info.Type.Equals("LAN", StringComparison.OrdinalIgnoreCase));

            string connType = isBt ? "Bluetooth" : (isLan ? "LAN" : "USB");
            string portName = GetEffectivePrinterPort(info, printerName);
            string registeredSerial = info?.Serial ?? "-";

            // 블루투스인데 유효한 포트가 없는 경우 즉시 안내하고 통신 시도 차단
            if (isBt && (string.IsNullOrEmpty(portName) || !Regex.IsMatch(portName, @"COM\d+", RegexOptions.IgnoreCase)))
            {
                var noPort = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                noPort["MODEL"] = info?.FriendlyName ?? printerName;
                noPort["SERIAL"] = registeredSerial;
                noPort["MAC"] = registeredSerial;
                noPort["TYPE"] = "Bluetooth";
                noPort["PORT"] = "가상포트 미할당";
                noPort["상태"] = "⚠️ 가상 직렬(COM) 포트 미할당 (재검색 필요)";
                noPort["STATUS"] = "⚠️ 가상 직렬(COM) 포트가 할당되지 않았습니다. [블루투스 장치 검색]을 눌러 포트를 갱신하세요.";
                return noPort;
            }

            // 1. New_xPix 방식: USB/LAN/BT Direct 통신으로 TSPL GETSETTING$ 통합 쿼리 전송 및 실시간 응답 수신
            try
            {
                string rawTsplResponse = null;
                if (connType == "LAN")
                {
                    rawTsplResponse = QueryTsplHardwareInfoLan(portName);
                }
                else if (connType == "Bluetooth")
                {
                    rawTsplResponse = QueryTsplHardwareInfoBluetooth(portName);
                }
                else if (IsUsbPortConnected(portName, printerName))
                {
                    rawTsplResponse = QueryTsplHardwareInfoDirect(portName);
                }

                if (!string.IsNullOrEmpty(rawTsplResponse))
                {
                    ParseTsplResponse(rawTsplResponse, rawDetails);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TSPL Direct 질의 오류: {ex.Message}");
            }

            // 2. 실시간 상태 판정
            string liveStatus = null;
            if (rawDetails.Count > 0)
            {
                liveStatus = "정상 준비 (Ready)";
            }
            else
            {
                // 통신 응답이 없는 경우: 블루투스/네트워크는 즉시 오프라인 확정
                if (isBt)
                {
                    liveStatus = "오프라인 (블루투스 미연결 / 전원 꺼짐)";
                }
                else if (isLan)
                {
                    liveStatus = "오프라인 (네트워크 응답 없음 / 전원 꺼짐)";
                }
                else if (connType == "USB" && (!HasConnectedUsbPrinters() || !IsUsbPortConnected(portName)))
                {
                    liveStatus = "오프라인 (USB 케이블 미연결 / 전원 꺼짐)";
                }
                else
                {
                    try
                    {
                        liveStatus = QueryTsplLiveStatus(portName, connType);
                    }
                    catch { }
                }
            }

            bool isSpoolerOnline = false;
            if (string.IsNullOrEmpty(liveStatus) || liveStatus.Contains("오프라인"))
            {
                if (isBt || isLan)
                {
                    // 블루투스/LAN 장치 중 TSPL 미회신인 경우에도 가상 COM 포트 또는 WSD/IP 포트 유효성 확인
                    if (connType == "Bluetooth")
                    {
                        var availableComs = UsbPrinterHelper.GetAvailableComPorts();
                        if (availableComs.Contains(portName, StringComparer.OrdinalIgnoreCase))
                        {
                            isSpoolerOnline = true;
                            liveStatus = "정상 준비 (블루투스 직렬 모드)";
                        }
                        else
                        {
                            liveStatus = "오프라인 (통신 응답 없음)";
                        }
                    }
                    else
                    {
                        liveStatus = "오프라인 (통신 응답 없음)";
                    }
                }
                else if (connType == "USB" && !HasConnectedUsbPrinters())
                {
                    isSpoolerOnline = false;
                    liveStatus = "오프라인 (USB 케이블 미연결 / 전원 꺼짐)";
                }
                else
                {
                    try
                    {
                        IntPtr hPrinter = IntPtr.Zero;
                        PRINTER_DEFAULTS defaults = new PRINTER_DEFAULTS { DesiredAccess = 0x00000008 };
                        if (OpenPrinter(printerName, out hPrinter, ref defaults))
                        {
                            try
                            {
                                int pcbNeeded = 0;
                                GetPrinter(hPrinter, 2, IntPtr.Zero, 0, ref pcbNeeded);
                                if (pcbNeeded > 0)
                                {
                                    IntPtr pPrinter = Marshal.AllocHGlobal(pcbNeeded);
                                    try
                                    {
                                        if (GetPrinter(hPrinter, 2, pPrinter, pcbNeeded, ref pcbNeeded))
                                        {
                                            var pInfo = Marshal.PtrToStructure<PRINTER_INFO_2>(pPrinter);
                                            uint status = pInfo.Status;
                                            bool isWorkOffline = (pInfo.Attributes & 0x00000400) != 0;
                                            bool isUsbPhysicallyOnline = (connType == "USB") && IsUsbPortConnected(portName, printerName);

                                            if (connType == "USB" && !isUsbPhysicallyOnline && (isWorkOffline || (status & 0x00000080u) != 0 || (status & 0x00000002u) != 0))
                                            {
                                                liveStatus = "오프라인 (USB 케이블 미연결 / 전원 꺼짐)";
                                            }
                                            else if (isWorkOffline && !isUsbPhysicallyOnline)
                                            {
                                                liveStatus = "오프라인 (WorkOffline)";
                                            }
                                            else if (status == 0 || (isUsbPhysicallyOnline && (status & ~0x00000080u) == 0))
                                            {
                                                isSpoolerOnline = true;
                                                liveStatus = (rawDetails.Count > 0) ? "정상 준비 (Ready)" : "정상 준비 (스풀러 인쇄 모드)";
                                            }
                                            else
                                            {
                                                List<string> statusList = new List<string>();
                                                if ((status & 0x00000001) != 0) statusList.Add("일시 중지됨");
                                                if ((status & 0x00000002) != 0) statusList.Add("오류");
                                                if ((status & 0x00000008) != 0) statusList.Add("용지 걸림");
                                                if ((status & 0x00000010) != 0) statusList.Add("용지 없음");
                                                if ((status & 0x00000080) != 0 && !isUsbPhysicallyOnline) statusList.Add("오프라인");
                                                if ((status & 0x00000200) != 0) statusList.Add("바쁨 (Busy)");
                                                if ((status & 0x00000400) != 0) statusList.Add("인쇄 중");
                                                if ((status & 0x00100000) != 0) statusList.Add("사용자 조치 필요");
                                                if ((status & 0x00400000) != 0) statusList.Add("커버 열림");

                                                bool hasFatalError = ((status & 0x00000002) != 0) || (((status & 0x00000080) != 0) && !isUsbPhysicallyOnline);
                                                if (!hasFatalError && (!isWorkOffline || isUsbPhysicallyOnline))
                                                {
                                                    isSpoolerOnline = true;
                                                }

                                                liveStatus = statusList.Count > 0 
                                                    ? string.Join(", ", statusList) 
                                                    : ((rawDetails.Count > 0) ? "정상 준비 (Ready)" : (isSpoolerOnline ? "정상 준비 (스풀러 인쇄 모드)" : "오프라인 (응답 없음)"));
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        Marshal.FreeHGlobal(pPrinter);
                                    }
                                }
                            }
                            finally
                            {
                                ClosePrinter(hPrinter);
                            }
                        }
                    }
                    catch { }
                }
            }

            // 💡 [2차 안전 폴백]: WMI 및 OS 레벨에서 프린터 온라인 상태 보조 확인
            if (!isSpoolerOnline && rawDetails.Count == 0)
            {
                try
                {
                    if (PrinterOnlineDetector.CheckIsPrinterOnline(printerName))
                    {
                        isSpoolerOnline = true;
                        liveStatus = "정상 준비 (스풀러 인쇄 모드)";
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(liveStatus))
            {
                liveStatus = (rawDetails.Count > 0) ? "정상 준비 (Ready)" : (isSpoolerOnline ? "정상 준비 (스풀러 인쇄 모드)" : "오프라인 (통신 응답 없음)");
            }

            // 3. New_xPix 기준 정렬된 결과 Dictionary 생성
            var details = new Dictionary<string, string>();
            bool isSuccess = (rawDetails.Count > 0) || isSpoolerOnline;
            details["IS_SUCCESS"] = isSuccess ? "true" : "false";
            details["통신 모드"] = (rawDetails.Count > 0) ? "TSPL 양방향 모드" : "Windows 스풀러 인쇄 모드";

            // 해상도 (수동 설정 우선 → TSPL 응답 → Windows 드라이버 해상도 자동 조회 → 기본 203)
            int manualDpi = AppSettings.Default?.PrinterDpi ?? 0;
            if (manualDpi == 203 || manualDpi == 300)
            {
                details["해상도"] = $"{manualDpi} (수동)";
                PRINT_INFO_CLASS.PrinterInfo.printer_DPI = manualDpi;
            }
            else if (rawDetails.TryGetValue("DPI", out string dpiVal) &&
                int.TryParse(Regex.Match(dpiVal ?? "", @"\d+").Value, out int tsplDpi) &&
                tsplDpi >= 150 && tsplDpi <= 1200)
            {
                details["해상도"] = tsplDpi.ToString();
                _detectedPrinterDpiCache[printerName] = tsplDpi;
                string normCacheKey = NormalizePrinterCacheKey(printerName);
                if (!string.IsNullOrWhiteSpace(normCacheKey)) _detectedPrinterDpiCache[normCacheKey] = tsplDpi;
                PRINT_INFO_CLASS.PrinterInfo.printer_DPI = tsplDpi;
            }
            else
            {
                int driverDpi = ResolvePrinterDpi(printerName);
                details["해상도"] = driverDpi.ToString();
                PRINT_INFO_CLASS.PrinterInfo.printer_DPI = driverDpi;
            }

            // 모델명
            if (rawDetails.TryGetValue("MDL", out string mdlVal)) details["모델명"] = mdlVal;
            else details["모델명"] = printerName;

            // 시리얼
            if (rawDetails.TryGetValue("SER", out string serVal) && !string.IsNullOrWhiteSpace(serVal) && serVal != "-") details["시리얼"] = serVal;
            else details["시리얼"] = registeredSerial;

            // 펌웨어 (안드로이드/iOS/Mac 100% 동일 표시)
            if (rawDetails.TryGetValue("VER", out string verVal) && !string.IsNullOrWhiteSpace(verVal) && verVal != "-") 
            {
                details["펌웨어"] = verVal;
            }
            else 
            {
                // 블루투스 연결에서 펌웨어 미회신 시 원샷 단독 질의 실행 (~!V / ~!T)
                if (connType == "Bluetooth")
                {
                    string fbVer = QueryFirmwareVersionBluetoothFallback(portName);
                    if (!string.IsNullOrEmpty(fbVer) && fbVer != "-") details["펌웨어"] = fbVer;
                    else details["펌웨어"] = "-";
                }
                else
                {
                    details["펌웨어"] = "-";
                }
            }

            // 누적거리
            if (rawDetails.TryGetValue("MIL", out string milVal)) details["누적거리"] = milVal;
            else details["누적거리"] = "-";

            // 센서타입
            if (rawDetails.TryGetValue("SEN_T", out string senVal)) details["센서타입"] = senVal;
            else details["센서타입"] = "GAP";

            // 용지폭
            if (rawDetails.TryGetValue("W", out string wVal)) details["용지폭"] = wVal;
            else details["용지폭"] = "-";

            // 용지길이
            if (rawDetails.TryGetValue("H", out string hVal)) details["용지길이"] = hVal;
            else details["용지길이"] = "-";

            // 간격(Gap)
            if (rawDetails.TryGetValue("GAP", out string gapVal)) details["간격(Gap)"] = gapVal;
            else details["간격(Gap)"] = "-";

            // 표시(Bline)
            if (rawDetails.TryGetValue("BLN", out string blnVal)) details["표시(Bline)"] = blnVal;
            else details["표시(Bline)"] = "-";

            // 리본사용
            if (rawDetails.TryGetValue("RIB", out string ribVal)) details["리본사용"] = ribVal;
            else details["리본사용"] = "OFF";

            // 커터사용
            if (rawDetails.TryGetValue("CUT", out string cutVal)) details["커터사용"] = cutVal;
            else details["커터사용"] = "OFF";

            // 인쇄후작업
            if (rawDetails.TryGetValue("PMODE", out string pmodeVal)) details["인쇄후작업"] = pmodeVal;
            else details["인쇄후작업"] = "TEAR OFF";

            // 인쇄속도
            if (rawDetails.TryGetValue("SPD", out string spdVal)) details["인쇄속도"] = spdVal;
            else details["인쇄속도"] = "4";

            // 인쇄농도
            if (rawDetails.TryGetValue("DEN", out string denVal)) details["인쇄농도"] = denVal;
            else details["인쇄농도"] = "8";

            // 갭 감도(Gap Intensity)
            if (rawDetails.TryGetValue("GAP_INT", out string gapIntVal)) details["갭 감도"] = gapIntVal;

            // 블랙마크 감도(Bline Intensity)
            if (rawDetails.TryGetValue("BLN_INT", out string blnIntVal)) details["블랙마크 감도"] = blnIntVal;

            // 연속지 감도(Continuous Intensity)
            if (rawDetails.TryGetValue("CON_INT", out string conIntVal)) details["연속지 감도"] = conIntVal;

            // 용지 공급 오프셋(Offset)
            if (rawDetails.TryGetValue("OFF", out string offVal)) details["용지 공급 오프셋"] = offVal;

            // 최대 인쇄 거리(Limit Feed)
            if (rawDetails.TryGetValue("LIM_F", out string limVal)) details["최대 인쇄 거리"] = limVal;

            // 인쇄 기준점(Reference Point)
            if (rawDetails.TryGetValue("REFX", out string refX) && rawDetails.TryGetValue("REFY", out string refY))
                details["인쇄 기준점"] = $"X: {refX}, Y: {refY}";

            // 네트워크(LAN) 및 블루투스 장치 IP / MAC 주소 표시
            if (connType == "LAN")
            {
                var match = Regex.Match(portName, @"(\d{1,3}\.){3}\d{1,3}");
                string ip = match.Success ? match.Value : (!string.IsNullOrEmpty(info?.Address) ? info.Address : portName);
                details["IP 주소"] = ip;
                string mac = UsbPrinterHelper.GetMacAddressFromIp(ip);
                if (mac != "-") details["MAC 주소"] = mac;
                else if (!string.IsNullOrEmpty(registeredSerial) && registeredSerial.Contains(":")) details["MAC 주소"] = registeredSerial;
            }
            else if (connType == "Bluetooth")
            {
                details["COM 포트"] = portName;
                if (!string.IsNullOrEmpty(registeredSerial) && (registeredSerial.Contains(":") || registeredSerial.Contains("-")))
                {
                    details["MAC 주소"] = registeredSerial;
                }
            }

            // 연결 및 실시간 상태
            details["연결 포트"] = portName;
            details["연결 방식"] = connType;
            details["실시간 상태"] = liveStatus;

            return details;
        }

        private static readonly Dictionary<string, string> _portToPathMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _pathResolveLock = new object();

        [DllImport("cfgmgr32.dll", SetLastError = true)]
        private static extern uint CM_Get_Child(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll", SetLastError = true)]
        private static extern uint CM_Get_Sibling(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern uint CM_Get_Device_ID(uint dnDevInst, StringBuilder Buffer, int BufferLen, uint ulFlags);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetupDiGetDeviceInstanceId(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, StringBuilder DeviceInstanceId, int DeviceInstanceIdSize, out int RequiredSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public uint devInst;
            public IntPtr Reserved;
        }

        public static void InvalidateUsbCache()
        {
            _cachedUsbPrinterPaths = null;
            _lastUsbPathsCheckTime = DateTime.MinValue;
            lock (_pathResolveLock)
            {
                _portToPathMap.Clear();
            }
        }

        private static HashSet<string> _cachedPresentQueues = null;
        private static DateTime _lastPresentQueuesTime = DateTime.MinValue;
        private static readonly object _presentQueuesLock = new object();

        private static Dictionary<string, string> _cachedUsbPrintDevices = null; // Port -> Name
        private static DateTime _lastUsbPrintDevicesTime = DateTime.MinValue;
        private static readonly object _usbPrintDevicesLock = new object();

        /// <summary>
        /// 현재 Windows PnP 스택(Win32_PnPEntity)에서 Status == 'OK'인 활성 USBPRINT 하드웨어 장치 목록 조회 (Port -> DeviceName)
        /// </summary>
        public static Dictionary<string, string> GetActiveUsbPrintPortMap()
        {
            lock (_usbPrintDevicesLock)
            {
                if (_cachedUsbPrintDevices != null && (DateTime.Now - _lastUsbPrintDevicesTime).TotalSeconds < 1.0)
                {
                    return new Dictionary<string, string>(_cachedUsbPrintDevices, StringComparer.OrdinalIgnoreCase);
                }

                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using (var searcher = new System.Management.ManagementObjectSearcher(
                        "SELECT Name, DeviceID, Status FROM Win32_PnPEntity WHERE DeviceID LIKE 'USBPRINT%'"))
                    using (var collection = searcher.Get())
                    {
                        foreach (System.Management.ManagementObject obj in collection)
                        {
                            using (obj)
                            {
                                string status = obj["Status"]?.ToString() ?? "";
                                if (!status.Equals("OK", StringComparison.OrdinalIgnoreCase)) continue;

                                string name = obj["Name"]?.ToString() ?? "";
                                string devId = obj["DeviceID"]?.ToString() ?? "";

                                var match = Regex.Match(devId, @"(USB\d+)", RegexOptions.IgnoreCase);
                                if (match.Success)
                                {
                                    string port = match.Value.ToUpper();
                                    map[port] = name;
                                }
                            }
                        }
                    }
                }
                catch { }

                _cachedUsbPrintDevices = map;
                _lastUsbPrintDevicesTime = DateTime.Now;
                return new Dictionary<string, string>(map, StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Windows PnP 스택(Win32_PnPEntity)에서 현재 실제로 연결되어 켜져 있는(Present == True) PrintQueue 목록 조회
        /// </summary>
        public static HashSet<string> GetPresentPrintQueueNames()
        {
            lock (_presentQueuesLock)
            {
                if (_cachedPresentQueues != null && (DateTime.Now - _lastPresentQueuesTime).TotalSeconds < 1.0)
                {
                    return new HashSet<string>(_cachedPresentQueues, StringComparer.OrdinalIgnoreCase);
                }

                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using (var searcher = new System.Management.ManagementObjectSearcher(
                        "SELECT Name FROM Win32_PnPEntity WHERE PNPClass = 'PrintQueue' AND Present = True"))
                    using (var collection = searcher.Get())
                    {
                        foreach (System.Management.ManagementObject obj in collection)
                        {
                            using (obj)
                            {
                                string qName = obj["Name"]?.ToString();
                                if (!string.IsNullOrEmpty(qName))
                                {
                                    set.Add(qName.Trim());
                                }
                            }
                        }
                    }
                }
                catch { }

                _cachedPresentQueues = set;
                _lastPresentQueuesTime = DateTime.Now;
                return new HashSet<string>(set, StringComparer.OrdinalIgnoreCase);
            }
        }

        public static bool IsPrinterQueuePresent(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return false;
            var presentSet = GetPresentPrintQueueNames();
            if (presentSet.Contains(printerName)) return true;

            string cleanName = printerName.Replace("[블루투스]", "").Replace("[네트워크]", "").Trim();
            if (presentSet.Contains(cleanName)) return true;

            foreach (var q in presentSet)
            {
                if (q.IndexOf(cleanName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cleanName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsUsbPortConnected(string portName)
        {
            return IsUsbPortConnected(portName, null);
        }

        public static bool IsUsbPortConnected(string portName, string printerName)
        {
            if (string.IsNullOrWhiteSpace(portName)) return false;
            try
            {
                if (!portName.StartsWith("USB", StringComparison.OrdinalIgnoreCase)) return false;

                // 1순위: PnP 활성 USBPRINT 장치 포트 매핑 확인 (0.01초 초고속 하드웨어 직결 감지)
                var activeUsbMap = GetActiveUsbPrintPortMap();
                if (activeUsbMap.Count > 0)
                {
                    if (activeUsbMap.ContainsKey(portName.Trim()))
                    {
                        return true;
                    }

                    if (!string.IsNullOrEmpty(printerName))
                    {
                        string cleanTarget = printerName.Replace("[블루투스]", "").Replace("[네트워크]", "").Trim();
                        foreach (var kvp in activeUsbMap)
                        {
                            if (kvp.Value.IndexOf(cleanTarget, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                cleanTarget.IndexOf(kvp.Value, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                return true;
                            }
                        }
                    }

                    // 활성 USBPRINT 하드웨어가 시스템에 존재하는데 매칭되지 않는다면 확실한 오프라인!
                    return false;
                }

                // 2순위: 활성 USBPRINT를 WMI로 못 찾은 경우 SetupDi USB 경로 매핑 확인 (구형 OS 폴백)
                var activePaths = FindUsbPrinterPaths();
                if (activePaths != null && activePaths.Count > 0)
                {
                    string resolved = ResolveUsbPathCore(portName, allowFallbackToAnyUsb: false);
                    if (!string.IsNullOrEmpty(resolved)) return true;
                }

                // 물리적 USBPRINT 및 SetupDi USB 경로가 모두 없으면 USB 포트는 오프라인으로 판정
                // (PrintQueue 이름 부분 일치 폴백은 "XP-P423B(LAN)" 등 타 연결 프린터를 오탐하므로 사용하지 않음)
                return false;
            }
            catch
            {
                return false;
            }
        }

        private string ResolveUsbPath(string portName)
        {
            return ResolveUsbPathCore(portName, allowFallbackToAnyUsb: false);
        }

        private static string ResolveUsbPathCore(string portName, bool allowFallbackToAnyUsb)
        {
            if (string.IsNullOrEmpty(portName)) return null;
            portName = portName.Trim().ToUpper();

            var activePaths = FindUsbPrinterPaths();
            if (activePaths.Count == 0)
            {
                lock (_pathResolveLock)
                {
                    _portToPathMap.Clear();
                }
                return null;
            }

            lock (_pathResolveLock)
            {
                if (_portToPathMap.TryGetValue(portName, out string cachedPath) && !string.IsNullOrEmpty(cachedPath))
                {
                    if (activePaths.Any(p => string.Equals(p, cachedPath, StringComparison.OrdinalIgnoreCase)))
                    {
                        return cachedPath;
                    }
                    _portToPathMap.Remove(portName);
                }
            }

            // 1. 레지스트리에서 포트 이름과 매칭되는 고유 하드웨어 인스턴스 ID 찾기
            string targetInstanceId = FindInstanceIdByPortName(portName);

            Guid classGuid = UsbPrintGuid;
            IntPtr deviceInfoSet = SetupDiGetClassDevs(ref classGuid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (deviceInfoSet == (IntPtr)(-1))
            {
                return allowFallbackToAnyUsb && activePaths.Count > 0 ? activePaths[0] : null;
            }

            IntPtr detailDataBuffer = IntPtr.Zero;
            uint deviceIndex = 0;
            try
            {
                SP_DEVICE_INTERFACE_DATA ifaceData = new SP_DEVICE_INTERFACE_DATA();
                ifaceData.cbSize = Marshal.SizeOf(ifaceData);

                while (SetupDiEnumDeviceInterfaces(deviceInfoSet, IntPtr.Zero, ref classGuid, deviceIndex++, ref ifaceData))
                {
                    uint needed = 0;
                    SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref ifaceData, IntPtr.Zero, 0, ref needed, IntPtr.Zero);
                    if (needed == 0) continue;

                    detailDataBuffer = Marshal.AllocHGlobal((int)needed);
                    Marshal.WriteInt32(detailDataBuffer, (IntPtr.Size == 8) ? 8 : 6);

                    SP_DEVINFO_DATA devInfoData = new SP_DEVINFO_DATA();
                    devInfoData.cbSize = Marshal.SizeOf(devInfoData);

                    if (SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref ifaceData, detailDataBuffer, needed, ref needed, ref devInfoData))
                    {
                        IntPtr pPath = new IntPtr(detailDataBuffer.ToInt64() + 4);
                        string path = Marshal.PtrToStringAuto(pPath);
                        if (string.IsNullOrEmpty(path)) continue;

                        string deviceInstanceId = "";
                        StringBuilder sbId = new StringBuilder(260);
                        if (SetupDiGetDeviceInstanceId(deviceInfoSet, ref devInfoData, sbId, sbId.Capacity, out _))
                        {
                            deviceInstanceId = sbId.ToString().ToUpper();
                        }

                        // 0순위: deviceInstanceId 자체에 포트명(&USB257 등)이 포함되어 있는지 즉시 확인 (권한/레지스트리 불필요 초고속 매칭)
                        if (!string.IsNullOrEmpty(deviceInstanceId) &&
                            (deviceInstanceId.EndsWith("&" + portName, StringComparison.OrdinalIgnoreCase) ||
                             deviceInstanceId.IndexOf("&" + portName + "&", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             deviceInstanceId.IndexOf("&" + portName, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            lock (_pathResolveLock)
                            {
                                _portToPathMap[portName] = path;
                            }
                            return path;
                        }

                        // 본체의 ParentIdPrefix 가져오기
                        string devicePrefix = GetDeviceParentPrefix(deviceInstanceId);

                        if (!string.IsNullOrEmpty(targetInstanceId))
                        {
                            string targetUpper = targetInstanceId.ToUpper();
                            bool idMatch = targetUpper.Contains(deviceInstanceId);
                            bool prefixMatch = !string.IsNullOrEmpty(devicePrefix) && targetUpper.Contains(devicePrefix.ToUpper());

                            if (idMatch || prefixMatch)
                            {
                                lock (_pathResolveLock)
                                {
                                    _portToPathMap[portName] = path;
                                }
                                return path;
                            }
                        }

                        // 2순위: 자식 노드 직접 탐색
                        uint childInst;
                        if (CM_Get_Child(out childInst, devInfoData.devInst, 0) == 0)
                        {
                            do
                            {
                                StringBuilder childIdSb = new StringBuilder(260);
                                if (CM_Get_Device_ID(childInst, childIdSb, childIdSb.Capacity, 0) == 0)
                                {
                                    string childId = childIdSb.ToString();
                                    string childPort = GetPortNameFromInstanceId(childId);

                                    if (string.IsNullOrEmpty(childPort))
                                    {
                                        var portInId = Regex.Match(childId, @"(USB\d+)$", RegexOptions.IgnoreCase);
                                        if (portInId.Success) childPort = portInId.Value.ToUpper();
                                    }

                                    if (!string.IsNullOrEmpty(childPort) && childPort.Equals(portName, StringComparison.OrdinalIgnoreCase))
                                    {
                                        lock (_pathResolveLock)
                                        {
                                            _portToPathMap[portName] = path;
                                        }
                                        return path;
                                    }
                                }
                            } while (CM_Get_Sibling(out childInst, childInst, 0) == 0);
                        }
                    }
                    Marshal.FreeHGlobal(detailDataBuffer);
                    detailDataBuffer = IntPtr.Zero;
                }
            }
            finally
            {
                if (detailDataBuffer != IntPtr.Zero) Marshal.FreeHGlobal(detailDataBuffer);
                SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }

            if (allowFallbackToAnyUsb && (string.IsNullOrEmpty(portName) || portName == "USB"))
            {
                return activePaths.Count > 0 ? activePaths[0] : null;
            }
            return null;
        }

        private static string GetDeviceParentPrefix(string instanceId)
        {
            try
            {
                string[] parts = instanceId.Split('\\');
                if (parts.Length < 3) return null;
                string regPath = $@"SYSTEM\CurrentControlSet\Enum\{parts[0]}\{parts[1]}\{parts[2]}";
                using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(regPath))
                {
                    return key?.GetValue("ParentIdPrefix") as string;
                }
            }
            catch { return null; }
        }

        private static string GetPortNameFromInstanceId(string instanceId)
        {
            try
            {
                string[] parts = instanceId.Split('\\');
                if (parts.Length < 2) return null;
                string path = $@"SYSTEM\CurrentControlSet\Enum\USBPRINT\{parts[0]}\{parts[1]}\Device Parameters";
                using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path))
                {
                    return key?.GetValue("PortName") as string;
                }
            }
            catch { return null; }
        }

        private static string FindInstanceIdByPortName(string portName)
        {
            try
            {
                using (var usbPrintKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USBPRINT"))
                {
                    if (usbPrintKey == null) return null;
                    foreach (var hardwareId in usbPrintKey.GetSubKeyNames())
                    {
                        using (var hardwareKey = usbPrintKey.OpenSubKey(hardwareId))
                        {
                            if (hardwareKey == null) continue;
                            foreach (var instanceId in hardwareKey.GetSubKeyNames())
                            {
                                if (instanceId.EndsWith("&" + portName, StringComparison.OrdinalIgnoreCase) ||
                                    instanceId.IndexOf("&" + portName + "&", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    instanceId.IndexOf("&" + portName, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    return $"{hardwareId}\\{instanceId}";
                                }

                                using (var instanceKey = hardwareKey.OpenSubKey(instanceId + @"\Device Parameters"))
                                {
                                    if (instanceKey == null) continue;
                                    var pName = instanceKey.GetValue("PortName") as string;
                                    if (!string.IsNullOrEmpty(pName) && pName.Equals(portName, StringComparison.OrdinalIgnoreCase))
                                    {
                                        return $"{hardwareId}\\{instanceId}";
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static List<string> _cachedUsbPrinterPaths;
        private static DateTime _lastUsbPathsCheckTime = DateTime.MinValue;

        public static bool HasConnectedUsbPrinters()
        {
            try
            {
                if (GetActiveUsbPrintPortMap().Count > 0) return true;
                if (FindUsbPrinterPaths().Count > 0) return true;
                var queues = GetPresentPrintQueueNames();
                return queues.Any(q => UsbPrinterHelper.IsXprinterDevice(q, q));
            }
            catch
            {
                return false;
            }
        }

        public static List<string> FindUsbPrinterPaths()
        {
            if (_cachedUsbPrinterPaths != null && (DateTime.Now - _lastUsbPathsCheckTime).TotalSeconds < 1.0)
            {
                return new List<string>(_cachedUsbPrinterPaths);
            }

            var paths = new List<string>();
            Guid classGuid = UsbPrintGuid;
            IntPtr devInfoSet = SetupDiGetClassDevs(ref classGuid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (devInfoSet == (IntPtr)(-1)) return paths;

            try
            {
                SP_DEVICE_INTERFACE_DATA ifaceData = new SP_DEVICE_INTERFACE_DATA();
                ifaceData.cbSize = Marshal.SizeOf(ifaceData);
                uint index = 0;

                while (SetupDiEnumDeviceInterfaces(devInfoSet, IntPtr.Zero, ref classGuid, index++, ref ifaceData))
                {
                    uint needed = 0;
                    SetupDiGetDeviceInterfaceDetail(devInfoSet, ref ifaceData, IntPtr.Zero, 0, ref needed, IntPtr.Zero);
                    if (needed == 0) continue;

                    IntPtr detailBuffer = Marshal.AllocHGlobal((int)needed);
                    try
                    {
                        Marshal.WriteInt32(detailBuffer, (IntPtr.Size == 8) ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(devInfoSet, ref ifaceData, detailBuffer, needed, ref needed, IntPtr.Zero))
                        {
                            IntPtr pPath = new IntPtr(detailBuffer.ToInt64() + 4);
                            string path = Marshal.PtrToStringAuto(pPath);
                            if (!string.IsNullOrEmpty(path))
                            {
                                paths.Add(path);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuffer);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfoSet);
            }

            _cachedUsbPrinterPaths = paths;
            _lastUsbPathsCheckTime = DateTime.Now;
            return new List<string>(paths);
        }

        private string QueryTsplHardwareInfoDirect(string portName)
        {
            string usbPath = ResolveUsbPath(portName);
            if (string.IsNullOrEmpty(usbPath)) return null;

            // New_xPix 정밀 표준 TSPL 쿼리 세트 (센서 감도 및 오프셋/기준점 포함 21개 전체 항목 통합 질의)
            string queryCmd = 
                "OUT \"DPI=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"DPI\");" +
                "\"|MDL=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"MODEL\");" +
                "\"|SER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"SERIAL\");" +
                "\"|VER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"VERSION\");" +
                "\"|MIL=\";GETSETTING$(\"SYSTEM\",\"RECORD\",\"MILAGE\");" +
                "\"|SEN_T=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"SENSOR TYPE\");" +
                "\"|W=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PAPER WIDTH\");" +
                "\"|H=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PAPER SIZE\");" +
                "\"|GAP=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"GAP SIZE\");" +
                "\"|BLN=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"BLINE SIZE\");" +
                "\"|RIB=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"RIBBON\");" +
                "\"|CUT=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"CUTTER\");" +
                "\"|PMODE=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PRINT MODE\");" +
                "\"|SPD=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"SPEED\");" +
                "\"|DEN=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"DENSITY\");" +
                "\"|GAP_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"GAP INTENSION\");" +
                "\"|BLN_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"BLINE INTENSION\");" +
                "\"|CON_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"CONTINUOUS INTENSION\");" +
                "\"|OFF=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"OFFSET\");" +
                "\"|LIM_F=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"LIMIT FEED\");" +
                "\"|REFX=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"REFERENCE X\");" +
                "\"|REFY=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"REFERENCE Y\");\"|END|\"\r\n";

            byte[] cmdBytes = Encoding.ASCII.GetBytes(queryCmd);

            // 1차 시도
            string response = SendAndReceiveUsbDirect(usbPath, cmdBytes);
            if (!string.IsNullOrEmpty(response) && (response.Contains("|END|") || response.Contains("DEN=") || response.Contains("W=")))
            {
                return response;
            }

            // 2차 재시도 (응답 누락 시 350ms 대기 후 재시도)
            Thread.Sleep(350);
            return SendAndReceiveUsbDirect(usbPath, cmdBytes);
        }

        private bool SendBytesUsbDirect(string usbPath, byte[] bytes)
        {
            if (string.IsNullOrEmpty(usbPath) || bytes == null || bytes.Length == 0) return false;
            try
            {
                IntPtr handle = CreateFile(usbPath, 0xC0000000, 0x07, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (handle == new IntPtr(-1) || handle == IntPtr.Zero) return false;

                using (var safeHandle = new SafeFileHandle(handle, true))
                using (var fs = new FileStream(safeHandle, FileAccess.ReadWrite, 4096, true))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush();
                    return true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SendBytesUsbDirect 오류: {ex.Message}");
                return false;
            }
        }

        private bool SendBytesLanDirect(string ip, int port, byte[] bytes)
        {
            if (string.IsNullOrEmpty(ip) || bytes == null || bytes.Length == 0) return false;
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    socket.NoDelay = true;
                    socket.SendTimeout = 3000;
                    var ar = socket.BeginConnect(ip, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(1500, false))
                    {
                        try { socket.Close(); } catch { }
                        return false;
                    }
                    socket.EndConnect(ar);
                    using (var stream = new NetworkStream(socket, false))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush();
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SendBytesLanDirect 오류: {ex.Message}");
                return false;
            }
        }

        private string SendAndReceiveUsbDirect(string usbPath, byte[] cmdBytes)
        {
            try
            {
                IntPtr handle = CreateFile(usbPath, 0xC0000000, 0x07, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (handle == new IntPtr(-1) || handle == IntPtr.Zero) return null;

                using (var safeHandle = new SafeFileHandle(handle, true))
                using (var fs = new FileStream(safeHandle, FileAccess.ReadWrite, 4096, true))
                {
                    fs.Write(cmdBytes, 0, cmdBytes.Length);
                    fs.Flush();

                    Thread.Sleep(50);

                    List<byte> accumulated = new List<byte>();
                    byte[] buf = new byte[4096];
                    DateTime startTime = DateTime.Now;

                    while ((DateTime.Now - startTime).TotalMilliseconds < 1500)
                    {
                        var readTask = fs.ReadAsync(buf, 0, buf.Length);
                        if (readTask.Wait(120))
                        {
                            int r = readTask.Result;
                            if (r > 0)
                            {
                                byte[] slice = new byte[r];
                                Array.Copy(buf, 0, slice, 0, r);
                                accumulated.AddRange(slice);

                                string curText = Encoding.ASCII.GetString(accumulated.ToArray());
                                // 전체 쿼리의 최종 마커인 |END| 또는 마지막 항목(DEN)까지 모두 들어왔으면 즉시 수신 완료
                                if (curText.Contains("|END|") || (curText.Contains("DEN=") && (curText.EndsWith("\n") || curText.EndsWith("\r") || curText.EndsWith("|"))))
                                {
                                    break;
                                }
                            }
                            else
                            {
                                string curText = Encoding.ASCII.GetString(accumulated.ToArray());
                                if (curText.Contains("|END|") || (curText.Contains("DEN=") && curText.Length > 80)) break;
                                Thread.Sleep(10);
                            }
                        }
                        else
                        {
                            string curText = Encoding.ASCII.GetString(accumulated.ToArray());
                            if (curText.Contains("|END|") || (curText.Contains("DEN=") && curText.Length > 80)) break;
                        }
                    }

                    if (accumulated.Count > 0)
                    {
                        string res = Encoding.ASCII.GetString(accumulated.ToArray());
                        return res;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SendAndReceiveUsbDirect Error: {ex.Message}");
            }
            return null;
        }

        private string QueryTsplHardwareInfoLan(string portName)
        {
            try
            {
                string ip = Regex.Match(portName ?? "", @"(\d{1,3}\.){3}\d{1,3}").Value;
                if (string.IsNullOrEmpty(ip)) return null;

                PrinterSerialLogger.WriteCommLog("LAN-QUERY", $"[{ip}:9100] 네트워크 프린터 하드웨어 스펙 질의 시작");

                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    socket.NoDelay = true;
                    socket.SendTimeout = 1500;
                    socket.ReceiveTimeout = 2500;

                    var ar = socket.BeginConnect(ip, 9100, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(1500, false))
                    {
                        try { socket.Close(); } catch { }
                        PrinterSerialLogger.WriteCommLog("LAN-WARN", $"[{ip}:9100] 연결 타임아웃 (1.5초 초과)");
                        return null;
                    }
                    socket.EndConnect(ar);

                    using (var stream = new NetworkStream(socket, false))
                    {
                        string queryCmd = 
                            "OUT \"DPI=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"DPI\");" +
                            "\"|MDL=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"MODEL\");" +
                            "\"|SER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"SERIAL\");" +
                            "\"|VER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"VERSION\");" +
                            "\"|MIL=\";GETSETTING$(\"SYSTEM\",\"RECORD\",\"MILAGE\");" +
                            "\"|SEN_T=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"SENSOR TYPE\");" +
                            "\"|W=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PAPER WIDTH\");" +
                            "\"|H=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PAPER SIZE\");" +
                            "\"|GAP=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"GAP SIZE\");" +
                            "\"|BLN=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"BLINE SIZE\");" +
                            "\"|GAP_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"GAP INTENSION\");" +
                            "\"|BLN_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"BLINE INTENSION\");" +
                            "\"|CON_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"CONTINUOUS INTENSION\");" +
                            "\"|OFF=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"OFFSET\");" +
                            "\"|LIM_F=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"LIMIT FEED\");" +
                            "\"|REFX=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"REFERENCE X\");" +
                            "\"|REFY=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"REFERENCE Y\");" +
                            "\"|RIB=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"RIBBON\");" +
                            "\"|CUT=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"CUTTER\");" +
                            "\"|PMODE=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PRINT MODE\");" +
                            "\"|SPD=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"SPEED\");" +
                            "\"|DEN=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"DENSITY\");\"|\"\r\n";

                        byte[] cmd = Encoding.ASCII.GetBytes(queryCmd);
                        stream.Write(cmd, 0, cmd.Length);
                        stream.Flush();

                        Thread.Sleep(150);

                        List<byte> acc = new List<byte>();
                        byte[] buffer = new byte[4096];
                        DateTime st = DateTime.Now;
                        while ((DateTime.Now - st).TotalMilliseconds < 2500)
                        {
                            if (stream.DataAvailable)
                            {
                                int bytesRead = stream.Read(buffer, 0, buffer.Length);
                                if (bytesRead > 0)
                                {
                                    byte[] sl = new byte[bytesRead];
                                    Array.Copy(buffer, 0, sl, 0, bytesRead);
                                    acc.AddRange(sl);
                                    string cur = Encoding.ASCII.GetString(acc.ToArray());
                                    if (cur.Contains("DEN=") && (cur.EndsWith("\n") || cur.EndsWith("\r") || cur.EndsWith("|"))) break;
                                }
                            }
                            else
                            {
                                string cur = Encoding.ASCII.GetString(acc.ToArray());
                                if (cur.Contains("DEN=") && cur.Length > 80) break;
                                Thread.Sleep(40);
                            }
                        }

                        if (acc.Count > 0)
                        {
                            string res = Encoding.ASCII.GetString(acc.ToArray());
                            PrinterSerialLogger.WriteCommLog("LAN-RX", $"[{ip}:9100] 응답 수신 ({acc.Count} bytes): '{res}'");
                            return res;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                PrinterSerialLogger.WriteCommLog("LAN-ERR", $"[{portName}] 네트워크 통신 예외: {ex.Message}");
            }
            return null;
        }

        private string QueryTsplHardwareInfoBluetooth(string portName)
        {
            string cleanPort = Regex.Match(portName ?? "", @"COM\d+", RegexOptions.IgnoreCase).Value;
            if (string.IsNullOrEmpty(cleanPort))
            {
                PrinterSerialLogger.WriteCommLog("BT-ERR", $"유효하지 않은 COM 포트명: '{portName}'");
                return null;
            }

            PrinterSerialLogger.WriteCommLog("BT-INFO", $"====== [{cleanPort}] 블루투스 하드웨어 스펙 질의 시작 ======");

            // 1단계: Windows Bluetooth 가상 COM 포트(BthModem - FILE_TYPE_PIPE)를 완벽 지원하는 NativeSerialStream 사용
            try
            {
                PrinterSerialLogger.WriteCommLog("BT-OPEN", $"[{cleanPort}] NativeSerialStream.Open() 시도...");
                using (var nativeStream = NativeSerialStream.Open(cleanPort))
                {
                    PrinterSerialLogger.WriteCommLog("BT-OPEN", $"[{cleanPort}] NativeSerialStream.Open() 성공! (IsOpen: {nativeStream.IsOpen})");

                    // 블루투스 RFCOMM 버퍼 안정화 대기
                    Thread.Sleep(200);

                    // 1) 빠른 펌웨어 질의 (~!T, ~!V)
                    string fastVer = null;
                    try
                    {
                        string tResp = nativeStream.QueryTsplCommand("~!T\r\n", 1500);
                        if (!string.IsNullOrEmpty(tResp))
                        {
                            var vFind = Regex.Match(tResp, @"V\d+(\.\d+)+", RegexOptions.IgnoreCase);
                            if (vFind.Success) fastVer = vFind.Value;
                            else if (!tResp.Contains("!")) fastVer = tResp;
                        }

                        if (string.IsNullOrEmpty(fastVer))
                        {
                            string vResp = nativeStream.QueryTsplCommand("~!V\r\n", 1500);
                            if (!string.IsNullOrEmpty(vResp) && !vResp.Contains("!")) fastVer = vResp;
                        }
                    }
                    catch (Exception exFast)
                    {
                        PrinterSerialLogger.WriteCommLog("BT-ERR", $"[{cleanPort}] 빠른 펌웨어 질의 예외: {exFast.Message}");
                    }

                    // 2) 안드로이드/iOS/Mac 표준 GETSETTING$ 전체 하드웨어 스펙 통합 질의
                    string queryCmd = 
                        "OUT \"DPI=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"DPI\");" +
                        "\"|MDL=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"MODEL\");" +
                        "\"|SER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"SERIAL\");" +
                        "\"|VER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"VERSION\");" +
                        "\"|MIL=\";GETSETTING$(\"SYSTEM\",\"RECORD\",\"MILAGE\");" +
                        "\"|SEN_T=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"SENSOR TYPE\");" +
                        "\"|W=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PAPER WIDTH\");" +
                        "\"|H=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PAPER SIZE\");" +
                        "\"|GAP=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"GAP SIZE\");" +
                        "\"|BLN=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"BLINE SIZE\");" +
                        "\"|GAP_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"GAP INTENSION\");" +
                        "\"|BLN_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"BLINE INTENSION\");" +
                        "\"|CON_INT=\";GETSETTING$(\"CONFIG\",\"SENSOR\",\"CONTINUOUS INTENSION\");" +
                        "\"|OFF=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"OFFSET\");" +
                        "\"|LIM_F=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"LIMIT FEED\");" +
                        "\"|REFX=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"REFERENCE X\");" +
                        "\"|REFY=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"REFERENCE Y\");" +
                        "\"|RIB=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"RIBBON\");" +
                        "\"|CUT=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"CUTTER\");" +
                        "\"|PMODE=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"PRINT MODE\");" +
                        "\"|SPD=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"SPEED\");" +
                        "\"|DEN=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"DENSITY\");\"|\"\r\n";

                    string fullResponse = nativeStream.QueryTsplCommand(queryCmd, 2500) ?? "";

                    // 빠른 질의로 얻은 펌웨어 버전 반영
                    if (!string.IsNullOrEmpty(fastVer) && (!fullResponse.Contains("VER=") || Regex.IsMatch(fullResponse, @"VER=\s*\|") || Regex.IsMatch(fullResponse, @"VER=\s*$")))
                    {
                        fullResponse += $"|VER={fastVer}|";
                        PrinterSerialLogger.WriteCommLog("BT-INFO", $"[{cleanPort}] 빠른 펌웨어 질의 버전({fastVer})을 통합 응답에 결합 완료");
                    }

                    if (!string.IsNullOrEmpty(fullResponse))
                    {
                        PrinterSerialLogger.WriteCommLog("BT-SUCCESS", $"[{cleanPort}] 블루투스 네이티브 통신 성공! 응답 길이: {fullResponse.Length}");
                        return fullResponse;
                    }
                    else
                    {
                        PrinterSerialLogger.WriteCommLog("BT-WARN", $"[{cleanPort}] NativeSerialStream 응답 없음 (0바이트)");
                    }
                }
            }
            catch (Exception exNative)
            {
                PrinterSerialLogger.WriteCommLog("BT-ERR", $"[{cleanPort}] NativeSerialStream 실패: {exNative.Message}");
                // 파이프 단절(블루투스 미연결 / 전원 꺼짐)인 경우 .NET SerialPort로 재시도해도 불필요한 지연만 발생하므로 즉시 종료
                if (exNative.Message.Contains("파이프") || exNative.Message.Contains("pipe") || exNative.Message.Contains("프로세스"))
                {
                    return null;
                }
            }

            // 2단계: Fallback (.NET SerialPort - 하위 호환성)
            int[] baudRates = new int[] { 9600, 115200 };
            foreach (int baud in baudRates)
            {
                try
                {
                    PrinterSerialLogger.WriteCommLog("BT-OPEN", $"[{cleanPort}] SerialPort.Open() 시도 (Baud: {baud})...");
                    using (var serial = new System.IO.Ports.SerialPort(cleanPort, baud, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One))
                    {
                        serial.ReadTimeout = 2500;
                        serial.WriteTimeout = 1500;
                        serial.DtrEnable = true;
                        serial.RtsEnable = true;
                        serial.Open();

                        PrinterSerialLogger.WriteCommLog("BT-OPEN", $"[{cleanPort}] SerialPort.Open() 성공! (IsOpen: {serial.IsOpen})");
                        Thread.Sleep(200);

                        string queryCmd = 
                            "OUT \"DPI=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"DPI\");" +
                            "\"|MDL=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"MODEL\");" +
                            "\"|SER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"SERIAL\");" +
                            "\"|VER=\";GETSETTING$(\"SYSTEM\",\"INFORMATION\",\"VERSION\");" +
                            "\"|MIL=\";GETSETTING$(\"SYSTEM\",\"RECORD\",\"MILAGE\");" +
                            "\"|DEN=\";GETSETTING$(\"CONFIG\",\"TSPL\",\"DENSITY\");\"|\"\r\n";

                        byte[] cmd = Encoding.ASCII.GetBytes(queryCmd);
                        serial.Write(cmd, 0, cmd.Length);
                        Thread.Sleep(250);

                        if (serial.BytesToRead > 0)
                        {
                            byte[] buffer = new byte[2048];
                            int r = serial.Read(buffer, 0, buffer.Length);
                            string resp = Encoding.ASCII.GetString(buffer, 0, r);
                            if (!string.IsNullOrEmpty(resp)) return resp;
                        }
                    }
                }
                catch (Exception ex)
                {
                    PrinterSerialLogger.WriteCommLog("BT-ERR", $"[{cleanPort}] SerialPort Baud {baud} 실패: {ex.Message}");
                }
            }

            PrinterSerialLogger.WriteCommLog("BT-FAIL", $"[{cleanPort}] 블루투스 TSPL 하드웨어 스펙 직접 질의 실패 (모든 시도 종료)");
            return null;
        }

        private void ParseTsplResponse(string raw, Dictionary<string, string> details)
        {
            if (string.IsNullOrEmpty(raw)) return;

            int dpiIdx = raw.IndexOf("DPI=");
            if (dpiIdx >= 0) raw = raw.Substring(dpiIdx);

            double dpi = 203.0;
            var parts = raw.Split('|');
            foreach (var part in parts)
            {
                if (string.IsNullOrWhiteSpace(part) || !part.Contains('=')) continue;
                var kv = part.Split('=');
                if (kv.Length < 2) continue;

                string k = kv[0].Trim().ToUpper();
                string v = kv[1].Trim().Replace("\"", "");

                try
                {
                    switch (k)
                    {
                        case "DPI":
                            var dpiMatch = Regex.Match(v, @"\d+");
                            if (dpiMatch.Success && double.TryParse(dpiMatch.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double parsedDpi) && parsedDpi > 0)
                            {
                                dpi = parsedDpi;
                                details["DPI"] = $"{parsedDpi}";
                            }
                            else details["DPI"] = v;
                            break;
                        case "MDL":
                            details["MDL"] = v;
                            break;
                        case "SER":
                            details["SER"] = v;
                            break;
                        case "VER":
                            details["VER"] = v;
                            break;
                        case "MIL":
                            var milMatch = Regex.Match(v, @"\d+(\.\d+)?");
                            if (milMatch.Success && double.TryParse(milMatch.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double milDots))
                                details["MIL"] = $"{Math.Round(milDots * 25.4 / dpi / 1000.0, 2)} m";
                            else
                                details["MIL"] = v;
                            break;
                        case "SEN_T":
                            if (v == "0" || v.ToUpper().Contains("GAP")) details["SEN_T"] = "GAP";
                            else if (v == "1" || v.ToUpper().Contains("BLACK") || v.ToUpper().Contains("BLINE")) details["SEN_T"] = "BLACK MARK";
                            else if (v == "2" || v.ToUpper().Contains("CONT")) details["SEN_T"] = "CONTINUOUS";
                            else details["SEN_T"] = v;
                            break;
                        case "W":
                            var wMatch = Regex.Match(v, @"\d+(\.\d+)?");
                            if (wMatch.Success && double.TryParse(wMatch.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double wDots))
                                details["W"] = $"{Math.Round(wDots * 25.4 / dpi, 1)} mm";
                            else
                                details["W"] = v;
                            break;
                        case "H":
                            var hMatch = Regex.Match(v, @"\d+(\.\d+)?");
                            if (hMatch.Success && double.TryParse(hMatch.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double hDots))
                                details["H"] = $"{Math.Round(hDots * 25.4 / dpi, 1)} mm";
                            else
                                details["H"] = v;
                            break;
                        case "GAP":
                            var gMatch = Regex.Match(v, @"\d+(\.\d+)?");
                            if (gMatch.Success && double.TryParse(gMatch.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double gDots))
                                details["GAP"] = $"{Math.Round(gDots * 25.4 / dpi, 1)} mm";
                            else
                                details["GAP"] = v;
                            break;
                        case "BLN":
                            var bMatch = Regex.Match(v, @"\d+(\.\d+)?");
                            if (bMatch.Success && double.TryParse(bMatch.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double blnDots))
                                details["BLN"] = $"{Math.Round(blnDots * 25.4 / dpi, 1)} mm";
                            else
                                details["BLN"] = v;
                            break;
                        case "RIB":
                            details["RIB"] = (v == "1" || v.ToUpper().Contains("ON")) ? "ON" : "OFF";
                            break;
                        case "CUT":
                            details["CUT"] = (v == "1" || v.ToUpper().Contains("ON") || v.ToUpper().Contains("BATCH")) ? "ON" : "OFF";
                            break;
                        case "PMODE":
                            string pMode = v.ToUpper();
                            if (pMode.Contains("PEEL") || pMode == "1") details["PMODE"] = "PEELER";
                            else if (pMode.Contains("CUT") || pMode == "2") details["PMODE"] = "CUTTER";
                            else if (pMode.Contains("REWIND") || pMode == "3") details["PMODE"] = "REWINDER";
                            else details["PMODE"] = "TEAR OFF";
                            break;
                        case "SPD":
                            details["SPD"] = v;
                            break;
                        case "DEN":
                            details["DEN"] = v;
                            break;
                        case "GAP_INT":
                            var giMatch = Regex.Match(v, @"\d+");
                            if (giMatch.Success && int.TryParse(giMatch.Value, out int giVal))
                            {
                                if (giVal > 31)
                                {
                                    string s = giVal.ToString();
                                    if (s.Length > 1 && s[0] == s[1]) giVal = s[0] - '0';
                                    else giVal %= 10;
                                }
                                details["GAP_INT"] = giVal.ToString();
                            }
                            else details["GAP_INT"] = v;
                            break;
                        case "BLN_INT":
                            var biMatch = Regex.Match(v, @"\d+");
                            if (biMatch.Success && int.TryParse(biMatch.Value, out int biVal))
                            {
                                if (biVal > 31)
                                {
                                    string s = biVal.ToString();
                                    if (s.Length > 1 && s[0] == s[1]) biVal = s[0] - '0';
                                    else biVal %= 10;
                                }
                                details["BLN_INT"] = biVal.ToString();
                            }
                            else details["BLN_INT"] = v;
                            break;
                        case "CON_INT":
                            var ciMatch = Regex.Match(v, @"\d+");
                            if (ciMatch.Success && int.TryParse(ciMatch.Value, out int ciVal))
                            {
                                if (ciVal > 31)
                                {
                                    string s = ciVal.ToString();
                                    if (s.Length > 1 && s[0] == s[1]) ciVal = s[0] - '0';
                                    else ciVal %= 10;
                                }
                                details["CON_INT"] = ciVal.ToString();
                            }
                            else details["CON_INT"] = v;
                            break;
                        case "OFF":
                            details["OFF"] = (v.Contains("mm") || v.Contains("dot")) ? v : $"{v} mm";
                            break;
                        case "LIM_F":
                            if (v.ToLower().Contains("mm")) details["LIM_F"] = v;
                            else
                            {
                                var lfMatch = Regex.Match(v, @"\d+(\.\d+)?");
                                if (lfMatch.Success && double.TryParse(lfMatch.Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double lfDots))
                                {
                                    double mm = Math.Round((lfDots * 25.4 / dpi) * 10.0) / 10.0;
                                    details["LIM_F"] = $"{mm} mm";
                                }
                                else details["LIM_F"] = v;
                            }
                            break;
                        case "REFX":
                            details["REFX"] = v;
                            break;
                        case "REFY":
                            details["REFY"] = v;
                            break;
                    }
                }
                catch { }
            }

            // 펌웨어 버전 정규식 보정 (raw 문자열 전체에서 V1.0 등 버전 추출)
            if (!details.ContainsKey("VER") || string.IsNullOrWhiteSpace(details["VER"]) || details["VER"] == "-")
            {
                var vMatch = Regex.Match(raw, @"\bV\d+(\.\d+)+\b", RegexOptions.IgnoreCase);
                if (vMatch.Success)
                {
                    details["VER"] = vMatch.Value;
                }
            }
        }

        /// <summary>
        /// 블루투스 프린터 펌웨어 버전 단독 Fallback 질의 (~!V / ~!T) - 안드로이드/iOS/Mac 동일
        /// </summary>
        private string QueryFirmwareVersionBluetoothFallback(string portName)
        {
            try
            {
                string cleanPort = Regex.Match(portName ?? "", @"COM\d+", RegexOptions.IgnoreCase).Value;
                if (string.IsNullOrEmpty(cleanPort)) return null;

                PrinterSerialLogger.WriteCommLog("BT-FW-FB", $"[{cleanPort}] 단독 펌웨어 Fallback 질의 시도...");

                // 1) NativeSerialStream 시도 (BthModem 지원)
                try
                {
                    using (var nativeStream = NativeSerialStream.Open(cleanPort))
                    {
                        // 1-1) ~!V
                        string vResp = nativeStream.QueryTsplCommand("~!V\r\n", 1200);
                        if (!string.IsNullOrEmpty(vResp) && !vResp.Contains("!")) return vResp;

                        // 1-2) ~!T
                        string tResp = nativeStream.QueryTsplCommand("~!T\r\n", 1200);
                        if (!string.IsNullOrEmpty(tResp))
                        {
                            var m = Regex.Match(tResp, @"V\d+(\.\d+)+", RegexOptions.IgnoreCase);
                            if (m.Success) return m.Value;
                            if (!tResp.Contains("!")) return tResp;
                        }
                    }
                }
                catch (Exception exNative)
                {
                    PrinterSerialLogger.WriteCommLog("BT-FW-FB", $"[{cleanPort}] NativeSerialStream 질의 예외: {exNative.Message}");
                }

                // 2) SerialPort Fallback
                using (var serial = new System.IO.Ports.SerialPort(cleanPort, 9600, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One))
                {
                    serial.ReadTimeout = 1500;
                    serial.WriteTimeout = 1000;
                    serial.DtrEnable = true;
                    serial.RtsEnable = true;
                    serial.Open();

                    Thread.Sleep(150);

                    // 1) ~!V\r\n 질의 (TSPL 펌웨어 버전 번호 직접 질의)
                    serial.Write("~!V\r\n");
                    PrinterSerialLogger.WriteCommLog("BT-FW-FB", $"[{cleanPort}] TX: ~!V");
                    Thread.Sleep(150);
                    if (serial.BytesToRead > 0)
                    {
                        byte[] buf = new byte[256];
                        int r = serial.Read(buf, 0, buf.Length);
                        if (r > 0)
                        {
                            string s = Encoding.ASCII.GetString(buf, 0, r).Replace("\r", "").Replace("\n", "").Trim();
                            PrinterSerialLogger.WriteCommLog("BT-FW-FB", $"[{cleanPort}] RX (~!V): '{s}'");
                            if (!string.IsNullOrEmpty(s) && !s.Contains("!")) return s;
                        }
                    }

                    // 2) ~!T\r\n 질의 (안드로이드와 동일: 프린터 펌웨어 모델 및 버전 문자열 질의)
                    serial.DiscardInBuffer();
                    serial.Write("~!T\r\n");
                    PrinterSerialLogger.WriteCommLog("BT-FW-FB", $"[{cleanPort}] TX: ~!T");
                    Thread.Sleep(150);
                    if (serial.BytesToRead > 0)
                    {
                        byte[] buf = new byte[256];
                        int r = serial.Read(buf, 0, buf.Length);
                        if (r > 0)
                        {
                            string s = Encoding.ASCII.GetString(buf, 0, r).Replace("\r", "").Replace("\n", "").Trim();
                            PrinterSerialLogger.WriteCommLog("BT-FW-FB", $"[{cleanPort}] RX (~!T): '{s}'");
                            var m = Regex.Match(s, @"V\d+(\.\d+)+", RegexOptions.IgnoreCase);
                            if (m.Success) return m.Value;
                            if (!string.IsNullOrEmpty(s) && !s.Contains("!")) return s;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                PrinterSerialLogger.WriteCommLog("BT-FW-FB", $"단독 펌웨어 질의 예외: {ex.Message}");
            }
            return null;
        }

        /// <summary>
        /// New_xPix 정밀 진단 알고리즘: TSPL 바이너리 프레임 실시간 질의 및 하드웨어 센서 상태 판별
        /// </summary>
        private string QueryTsplLiveStatus(string portName, string connType)
        {
            if (string.IsNullOrEmpty(portName)) return null;

            try
            {
                if (connType == "LAN")
                {
                    return QueryTsplLiveStatusLan(portName);
                }
                else if (connType == "Bluetooth")
                {
                    return QueryTsplLiveStatusBluetooth(portName);
                }
                else
                {
                    return QueryTsplLiveStatusDirect(portName);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"QueryTsplLiveStatus 오류: {ex.Message}");
                return null;
            }
        }

        private string QueryTsplLiveStatusDirect(string portName)
        {
            string usbPath = ResolveUsbPath(portName);
            if (string.IsNullOrEmpty(usbPath)) return null;

            byte[] cmd1 = Encoding.ASCII.GetBytes("~!E\r\n\x1B!S");
            byte[] cmd2 = Encoding.ASCII.GetBytes("~!E\r\n\x1B!?");

            // 1차 시도: ESC ! S (8바이트/6바이트 정밀 프레임)
            string response = SendAndReceiveLiveStatusUsb(usbPath, cmd1);
            
            // 2차 시도 (응답 없음 시 300ms 후 ESC ! S 재시도)
            if (string.IsNullOrEmpty(response))
            {
                Thread.Sleep(300);
                response = SendAndReceiveLiveStatusUsb(usbPath, cmd1);
            }

            // 3차 시도 (Fallback: ESC ! ?)
            if (string.IsNullOrEmpty(response))
            {
                Thread.Sleep(200);
                response = SendAndReceiveLiveStatusUsb(usbPath, cmd2);
            }

            if (string.IsNullOrEmpty(response)) return null;

            return ParseTsplLiveStatusResponse(response);
        }

        private string SendAndReceiveLiveStatusUsb(string usbPath, byte[] cmdBytes, int maxWaitMs = 1500)
        {
            try
            {
                IntPtr handle = CreateFile(usbPath, 0xC0000000, 0x07, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (handle == new IntPtr(-1) || handle == IntPtr.Zero) return null;

                using (var safeHandle = new SafeFileHandle(handle, true))
                using (var fs = new FileStream(safeHandle, FileAccess.ReadWrite, 4096, true))
                {
                    fs.Write(cmdBytes, 0, cmdBytes.Length);
                    fs.Flush();

                    Thread.Sleep(Math.Min(80, maxWaitMs / 3));

                    List<byte> accumulated = new List<byte>();
                    byte[] buf = new byte[1024];
                    DateTime startTime = DateTime.Now;

                    while ((DateTime.Now - startTime).TotalMilliseconds < maxWaitMs)
                    {
                        var readTask = fs.ReadAsync(buf, 0, buf.Length);
                        if (readTask.Wait(Math.Min(200, maxWaitMs)))
                        {
                            int r = readTask.Result;
                            if (r > 0)
                            {
                                byte[] slice = new byte[r];
                                Array.Copy(buf, 0, slice, 0, r);
                                accumulated.AddRange(slice);

                                // 8바이트 표준 프레임(02 ... 03 0D 0A) 또는 6바이트 프레임 검출 시 즉각 종료
                                if (accumulated.Count >= 6)
                                {
                                    for (int i = 0; i <= accumulated.Count - 6; i++)
                                    {
                                        if (accumulated[i] == 0x02 && accumulated[i + 5] == 0x03)
                                        {
                                            char[] chars = new char[accumulated.Count];
                                            for (int c = 0; c < accumulated.Count; c++) chars[c] = (char)accumulated[c];
                                            return new string(chars);
                                        }
                                    }
                                }

                                Thread.Sleep(20);
                            }
                            else
                            {
                                if (accumulated.Count > 0) break;
                                Thread.Sleep(30);
                            }
                        }
                        else
                        {
                            if (accumulated.Count > 0) break;
                        }
                    }

                    if (accumulated.Count > 0)
                    {
                        char[] chars = new char[accumulated.Count];
                        for (int c = 0; c < accumulated.Count; c++) chars[c] = (char)accumulated[c];
                        return new string(chars);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SendAndReceiveLiveStatusUsb Error: {ex.Message}");
            }
            return null;
        }

        private string QueryTsplLiveStatusLan(string portName)
        {
            try
            {
                string ip = Regex.Match(portName ?? "", @"(\d{1,3}\.){3}\d{1,3}").Value;
                if (string.IsNullOrEmpty(ip)) return null;

                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    socket.NoDelay = true;
                    socket.SendTimeout = 1000;
                    socket.ReceiveTimeout = 1500;

                    var ar = socket.BeginConnect(ip, 9100, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(1000, false))
                    {
                        try { socket.Close(); } catch { }
                        return null;
                    }
                    socket.EndConnect(ar);

                    using (var stream = new NetworkStream(socket, false))
                    {
                        byte[] cmd = Encoding.ASCII.GetBytes("~!E\r\n\x1B!S");
                        stream.Write(cmd, 0, cmd.Length);
                        stream.Flush();

                        Thread.Sleep(80);

                        byte[] buffer = new byte[1024];
                        if (stream.DataAvailable || socket.Poll(1000000, SelectMode.SelectRead))
                        {
                            int bytesRead = stream.Read(buffer, 0, buffer.Length);
                            if (bytesRead > 0)
                            {
                                char[] chars = new char[bytesRead];
                                for (int i = 0; i < bytesRead; i++) chars[i] = (char)buffer[i];
                                return ParseTsplLiveStatusResponse(new string(chars));
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private string QueryTsplLiveStatusBluetooth(string portName)
        {
            try
            {
                string cleanPort = Regex.Match(portName ?? "", @"COM\d+", RegexOptions.IgnoreCase).Value;
                if (string.IsNullOrEmpty(cleanPort))
                {
                    var st = AppSettings.Default;
                    cleanPort = Regex.Match(st?.BluetoothPortName ?? "", @"COM\d+", RegexOptions.IgnoreCase).Value;
                }
                if (string.IsNullOrEmpty(cleanPort)) return null;

                // 1) Windows Bluetooth 가상 COM 포트(BthModem - FILE_TYPE_PIPE) NativeSerialStream 우선 시도
                try
                {
                    using (var nativeStream = NativeSerialStream.Open(cleanPort))
                    {
                        if (nativeStream.IsOpen)
                        {
                            string tResp = nativeStream.QueryTsplCommand("~!E\r\n\x1B!S", 1200);
                            if (!string.IsNullOrEmpty(tResp))
                            {
                                return ParseTsplLiveStatusResponse(tResp);
                            }
                        }
                    }
                }
                catch { }

                // 2) 일반 직렬 포트 폴백
                using (var serial = new System.IO.Ports.SerialPort(cleanPort, 9600, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One))
                {
                    serial.ReadTimeout = 1200;
                    serial.WriteTimeout = 1200;
                    serial.DtrEnable = true;
                    serial.RtsEnable = true;
                    serial.Handshake = System.IO.Ports.Handshake.None;
                    serial.Open();

                    byte[] cmd = Encoding.ASCII.GetBytes("~!E\r\n\x1B!S");
                    serial.Write(cmd, 0, cmd.Length);

                    Thread.Sleep(100);

                    byte[] buffer = new byte[1024];
                    int bytesRead = serial.Read(buffer, 0, buffer.Length);
                    if (bytesRead > 0)
                    {
                        char[] chars = new char[bytesRead];
                        for (int i = 0; i < bytesRead; i++) chars[i] = (char)buffer[i];
                        return ParseTsplLiveStatusResponse(new string(chars));
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// New_xPix 슬라이딩 윈도우 프레임 스캔 알고리즘 기반 상태 파싱
        /// </summary>
        private string ParseTsplLiveStatusResponse(string res)
        {
            if (string.IsNullOrEmpty(res)) return null;

            List<string> issues = new List<string>();
            string cleanFrame = null;

            for (int i = 0; i <= res.Length - 6; i++)
            {
                // 1. 8바이트 포맷 우선 검출 (STX + 4바이트 + ETX + CR + LF)
                if (i <= res.Length - 8 && res[i] == 0x02 && res[i + 5] == 0x03 && res[i + 6] == 0x0D && res[i + 7] == 0x0A)
                {
                    cleanFrame = res.Substring(i, 8);
                    break;
                }
                // 2. 6바이트 포맷 검출 (STX + 4바이트 + ETX)
                else if (res[i] == 0x02 && res[i + 5] == 0x03)
                {
                    cleanFrame = res.Substring(i, 6);
                    break;
                }
            }

            // 1. 프레임이 검출되면, 최우선적으로 신형 바이너리 응답 정밀 분석
            if (cleanFrame != null)
            {
                byte b1 = (byte)cleanFrame[1];
                byte b4 = (byte)cleanFrame[4];

                if (b1 == 0x60) issues.Add("일시 정지 (Pause)");
                if (b4 == 0x41) issues.Add("용지 없음 (Paper Empty)");
                else if (b4 == 0x42) issues.Add("용지 걸림 (Paper Jam)");
                else if (b4 == 0x60) issues.Add("헤드 열림 (Print Head Open)");
            }
            // 2. 쉼표(,)로 구분된 아스키 텍스트 응답 분석
            else if (res.Contains(","))
            {
                var parts = res.Split(',');
                if (parts.Length >= 2 && int.TryParse(parts[1].Trim(), out int statusVal))
                {
                    byte status = (byte)statusVal;
                    if (status != 0x00)
                    {
                        if ((status & 0x01) != 0) issues.Add("헤드 열림 (Head Open)");
                        if ((status & 0x02) != 0) issues.Add("용지 걸림 (Paper Jam)");
                        if ((status & 0x04) != 0) issues.Add("용지 없음 (Paper Empty)");
                        if ((status & 0x08) != 0) issues.Add("리본 없음 (No Ribbon)");
                        if ((status & 0x20) != 0) issues.Add("에러 발생 (Error)");
                    }
                }
            }
            // 3. 구형 1바이트 바이너리 비트마스크 분석
            else if (res.Length == 1 && res[0] != 'E')
            {
                byte status = (byte)res[0];
                if (status != 0x00)
                {
                    if ((status & 0x01) != 0) issues.Add("헤드 열림 (Head Open)");
                    if ((status & 0x02) != 0) issues.Add("용지 걸림 (Paper Jam)");
                    if ((status & 0x04) != 0) issues.Add("용지 없음 (Paper Empty)");
                    if ((status & 0x08) != 0) issues.Add("리본 없음 (No Ribbon)");
                    if ((status & 0x20) != 0) issues.Add("에러 발생 (Error)");
                }
            }

            if (issues.Count > 0)
            {
                return string.Join(", ", issues);
            }

            return "정상 준비 (Ready)";
        }
    }
}

