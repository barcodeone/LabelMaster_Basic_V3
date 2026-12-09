using System.Windows;
using System.Windows.Input;
using BarcodePrint.ViewModel;

namespace BarcodePrint.WpfView
{
    public partial class BluetoothDiscoveryDialog : Window
    {
        public BluetoothDiscoveryViewModel ViewModel { get; }

        public BluetoothDiscoveryDialog()
        {
            InitializeComponent();
            ViewModel = new BluetoothDiscoveryViewModel();
            DataContext = ViewModel;

            ViewModel.RequestClose += ok =>
            {
                try { DialogResult = ok; }
                catch { Close(); }
            };

            Loaded += (s, e) =>
            {
                if (ViewModel.ScanCommand.CanExecute(null))
                {
                    ViewModel.ScanCommand.Execute(null);
                }
            };
        }

        private void OnDeviceListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ViewModel.PairCommand.CanExecute(null))
            {
                ViewModel.PairCommand.Execute(null);
            }
        }
    }
}
