using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using BarcodePrint.Services;
using BarcodePrint.ViewModel;

namespace BarcodePrint.WpfView
{
    public partial class TroubleshootingGuideWindow : Window
    {
        private class GuideCardItem
        {
            public string Icon { get; set; }
            public Brush BadgeBg { get; set; }
            public string Title { get; set; }
            public string Steps { get; set; }
        }

        public TroubleshootingGuideWindow()
        {
            InitializeComponent();
            LoadGuideItems();
        }

        private void LoadGuideItems()
        {
            var loc = LocalizationService.Instance;
            var entries = new[]
            {
                ("🔌", "#DBEAFE", "TsItem1Title", "TsItem1Steps"),
                ("📶", "#E0E7FF", "TsItem2Title", "TsItem2Steps"),
                ("📏", "#FEF3C7", "TsItem3Title", "TsItem3Steps"),
                ("📊", "#DCFCE7", "TsItem4Title", "TsItem4Steps"),
                ("🖨️", "#FEE2E2", "TsItem5Title", "TsItem5Steps"),
                ("📄", "#F1F5F9", "TsItem6Title", "TsItem6Steps"),
            };

            var items = new List<GuideCardItem>(entries.Length);
            foreach (var (icon, bgHex, titleKey, stepsKey) in entries)
            {
                items.Add(new GuideCardItem
                {
                    Icon = icon,
                    BadgeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex)),
                    Title = loc[titleKey],
                    Steps = loc[stepsKey]
                });
            }

            GuideItemsControl.ItemsSource = items;
        }

        private void OnOpenPrinterSettingsClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = new MainViewModel();
                var win = new PrinterSettingsWindow
                {
                    DataContext = vm,
                    Owner = this
                };
                win.ShowDialog();
                vm.StopRealtimeStatusMonitoring();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "LabelMaster", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        public static void ShowPrintErrorWithGuidePrompt(string errorDetail, Window owner = null)
        {
            try
            {
                var app = Application.Current;
                if (app != null && !app.Dispatcher.CheckAccess())
                {
                    app.Dispatcher.BeginInvoke(new Action(() => ShowPrintErrorWithGuidePrompt(errorDetail, owner)));
                    return;
                }

                Window resolvedOwner = owner;
                if (resolvedOwner == null && app != null)
                {
                    foreach (Window w in app.Windows)
                    {
                        if (w != null && w.IsVisible && w.IsActive)
                        {
                            resolvedOwner = w;
                            break;
                        }
                    }
                    if (resolvedOwner == null && app.MainWindow != null && app.MainWindow.IsVisible)
                    {
                        resolvedOwner = app.MainWindow;
                    }
                }

                var loc = LocalizationService.Instance;
                string title = loc["TsErrorPromptTitle"];
                string safeDetail = string.IsNullOrWhiteSpace(errorDetail) ? "-" : errorDetail.Trim();
                string message = string.Format(loc["TsErrorPromptBodyFmt"], safeDetail);

                MessageBoxResult res = resolvedOwner != null
                    ? MessageBox.Show(resolvedOwner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Error)
                    : MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Error);

                if (res == MessageBoxResult.Yes)
                {
                    var guide = new TroubleshootingGuideWindow();
                    if (resolvedOwner != null && resolvedOwner.IsVisible)
                    {
                        guide.Owner = resolvedOwner;
                    }
                    guide.ShowDialog();
                }
            }
            catch { }
        }
    }
}
