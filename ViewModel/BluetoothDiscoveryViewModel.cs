using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using BarcodePrint.Model;
using BarcodePrint.Services;

namespace BarcodePrint.ViewModel
{
    /// <summary>
    /// 주변 블루투스 장치 무선 검색 및 페어링 다이얼로그용 ViewModel
    /// </summary>
    public class BluetoothDiscoveryViewModel : ViewModelBase
    {
        private List<BluetoothDiscoveredDevice> _allDevices = new List<BluetoothDiscoveredDevice>();
        private BluetoothDiscoveredDevice _selectedDevice;
        private bool _isScanning;
        private bool _isPairing;
        private string _statusText = "";
        private string _pinText = "";
        private bool _showAllDevices;

        public ObservableCollection<BluetoothDiscoveredDevice> Devices { get; } = new ObservableCollection<BluetoothDiscoveredDevice>();

        public BluetoothDiscoveredDevice SelectedDevice
        {
            get => _selectedDevice;
            set
            {
                if (SetProperty(ref _selectedDevice, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public bool IsScanning
        {
            get => _isScanning;
            set
            {
                if (SetProperty(ref _isScanning, value))
                {
                    OnPropertyChanged(nameof(IsBusy));
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public bool IsPairing
        {
            get => _isPairing;
            set
            {
                if (SetProperty(ref _isPairing, value))
                {
                    OnPropertyChanged(nameof(IsBusy));
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public bool IsBusy => IsScanning || IsPairing;

        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        public string PinText
        {
            get => _pinText;
            set => SetProperty(ref _pinText, value);
        }

        public bool ShowAllDevices
        {
            get => _showAllDevices;
            set
            {
                if (SetProperty(ref _showAllDevices, value))
                {
                    ApplyFilter();
                }
            }
        }

        public string PairedDeviceName { get; private set; } = "";
        public string PairedPortName { get; private set; } = "";
        public string PairedMac12 { get; private set; } = "";

        public event Action<bool> RequestClose;

        public ICommand ScanCommand { get; }
        public ICommand PairCommand { get; }
        public ICommand CloseCommand { get; }

        public BluetoothDiscoveryViewModel()
        {
            ScanCommand = new RelayCommand(async _ => await ScanAsync(), _ => !IsBusy);
            PairCommand = new RelayCommand(
                async p =>
                {
                    if (p is BluetoothDiscoveredDevice d) SelectedDevice = d;
                    await PairAsync();
                },
                p => !IsBusy && ((p is BluetoothDiscoveredDevice) || SelectedDevice != null));
            CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(false));
        }

        private void ApplyFilter()
        {
            Devices.Clear();
            IEnumerable<BluetoothDiscoveredDevice> filtered = ShowAllDevices
                ? _allDevices
                : _allDevices.Where(d => d.IsPrinter);

            var list = filtered.ToList();
            if (list.Count == 0 && _allDevices.Count > 0)
            {
                list = _allDevices;
            }

            foreach (var item in list)
            {
                Devices.Add(item);
            }

            if (SelectedDevice == null || !Devices.Contains(SelectedDevice))
            {
                SelectedDevice = Devices.FirstOrDefault();
            }
        }

        public async Task ScanAsync()
        {
            if (IsBusy) return;
            var loc = LocalizationService.Instance;

            IsScanning = true;
            StatusText = loc["BtDiscScanning"];
            _allDevices.Clear();
            Devices.Clear();

            try
            {
                var (found, adapterAvailable) = await UsbPrinterHelper.DiscoverNearbyBluetoothDevicesAsync();
                if (!adapterAvailable)
                {
                    StatusText = loc["BtDiscNoAdapter"];
                    return;
                }

                if (found == null || found.Count == 0)
                {
                    StatusText = loc["BtDiscNoneFound"];
                    return;
                }

                _allDevices = found;
                int printerCount = _allDevices.Count(d => d.IsPrinter);
                StatusText = string.Format(loc["BtDiscFoundFmt"], _allDevices.Count, printerCount);
                ApplyFilter();
            }
            catch (Exception ex)
            {
                StatusText = string.Format(loc["BtDiscPairFailFmt"], ex.Message);
            }
            finally
            {
                IsScanning = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }

        public async Task PairAsync()
        {
            if (IsBusy) return;
            var loc = LocalizationService.Instance;
            var dev = SelectedDevice;

            if (dev == null)
            {
                StatusText = loc["BtDiscSelectFirst"];
                return;
            }

            if (dev.IsPaired && !string.IsNullOrEmpty(dev.ComPort))
            {
                PairedDeviceName = dev.Name;
                PairedPortName = dev.ComPort;
                PairedMac12 = dev.Mac12;
                StatusText = string.Format(loc["BtDiscAlreadyPairedFmt"], dev.Name, dev.ComPort);
                RequestClose?.Invoke(true);
                return;
            }

            IsPairing = true;
            StatusText = string.Format(loc["BtDiscPairingFmt"], dev.Name);

            try
            {
                var result = await UsbPrinterHelper.PairAndSetupBluetoothPrinterAsync(dev.Mac12, PinText);
                if (result.success)
                {
                    dev.IsPaired = true;
                    if (!string.IsNullOrEmpty(result.portName))
                    {
                        dev.ComPort = result.portName;
                        PairedDeviceName = dev.Name;
                        PairedPortName = result.portName;
                        PairedMac12 = dev.Mac12;
                        StatusText = string.Format(loc["BtDiscPairSuccessFmt"], dev.Name, result.portName);
                        RequestClose?.Invoke(true);
                    }
                    else
                    {
                        StatusText = string.Format(loc["BtDiscPairNoPortFmt"], dev.Name);
                    }
                }
                else
                {
                    StatusText = string.Format(loc["BtDiscPairFailFmt"], result.message);
                }
            }
            catch (Exception ex)
            {
                StatusText = string.Format(loc["BtDiscPairFailFmt"], ex.Message);
            }
            finally
            {
                IsPairing = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }
}
