using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BarcodePrint.Model.Addons;
using BarcodePrint.Services;

namespace BarcodePrint.WpfView.Addons
{
    public partial class AddonPurchaseDialog : Window
    {
        private readonly AddonModuleType _moduleType;
        private readonly IStoreLicenseService _licenseService = StoreLicenseService.Instance;

        public bool PurchaseSucceeded { get; private set; }

        public AddonPurchaseDialog(AddonModuleType moduleType)
        {
            _moduleType = moduleType;
            InitializeComponent();
            BindModuleInfo();
        }

        private void BindModuleInfo()
        {
            var meta = AddonModuleMetadata.Get(_moduleType);
            var state = _licenseService.GetModuleState(_moduleType);

            TxtModuleIcon.Text = meta.Icon;
            TxtModuleTitle.Text = meta.Title;
            TxtModuleSubtitle.Text = meta.Subtitle;
            TxtDescription.Text = meta.Description;
            TxtPrice.Text = string.IsNullOrEmpty(state.StoreDisplayPrice) ? meta.DefaultPriceText : state.StoreDisplayPrice;

            try
            {
                IconBadgeBorder.Background = (SolidColorBrush)new BrushConverter().ConvertFromString(meta.AccentBgHex);
            }
            catch { }

            HighlightsPanel.Children.Clear();
            foreach (string item in meta.Highlights)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                row.Children.Add(new TextBlock
                {
                    Text = "✓",
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                    Margin = new Thickness(0, 0, 8, 0)
                });
                row.Children.Add(new TextBlock
                {
                    Text = item,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 390
                });
                HighlightsPanel.Children.Add(row);
            }

            if (state.Status == AddonLicenseStatus.Purchased)
            {
                TxtStatusChip.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_7665e6db"];
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
                TxtBannerTitle.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_5cc1f97d"];
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
                TxtBannerDesc.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_d3591602"];
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
                BtnPurchase.IsEnabled = false;
                BtnPurchase.Content = BarcodePrint.Services.LocalizationService.Instance["Loc_53cc9bb4"];
            }
            else if (state.Status == AddonLicenseStatus.DailyTicketExhausted)
            {
                TxtStatusChip.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_87b03ca8"], state.RemainingTrialDays);
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(255, 251, 235));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(253, 230, 138));
                TxtBannerTitle.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_15958fbf"];
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(146, 64, 14));
                TxtBannerDesc.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_a1837156"], state.RemainingTrialDays);
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
            }
            else if (state.Status == AddonLicenseStatus.TrialActive)
            {
                TxtStatusChip.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_552a0ba1"], state.RemainingTrialDays, state.RemainingTicketsToday);
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254));
                TxtBannerTitle.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c8faca64"], state.RemainingTrialDays);
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(30, 64, 175));
                TxtBannerDesc.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_bded3015"], state.RemainingTicketsToday, state.DailyTicketLimit);
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235));
            }
            else
            {
                TxtStatusChip.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_61597d10"];
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 202, 202));
                TxtBannerTitle.Text = state.Status == AddonLicenseStatus.ClockTampered
                    ? "🔒 시스템 시간 변경이 감지되어 체험이 제한되었습니다."
                    : "🔒 7일 무료 체험 기간이 종료되었습니다.";
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(153, 27, 27));
                TxtBannerDesc.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_d2f8196b"];
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
            }
        }

        private async void OnPurchaseClick(object sender, RoutedEventArgs e)
        {
            BtnPurchase.IsEnabled = false;
            BtnPurchase.Content = BarcodePrint.Services.LocalizationService.Instance["Loc_33cda942"];

            var (success, message) = await _licenseService.PurchaseAddonAsync(_moduleType, this);
            if (success)
            {
                PurchaseSucceeded = true;
                MessageBox.Show(message, BarcodePrint.Services.LocalizationService.Instance["Loc_7665e6db"], MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            else
            {
                MessageBox.Show(message, BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Information);
                BtnPurchase.IsEnabled = true;
                BtnPurchase.Content = BarcodePrint.Services.LocalizationService.Instance["UI_9ccd61d9"];
                BindModuleInfo();
            }
        }

        private async void OnRestoreClick(object sender, RoutedEventArgs e)
        {
            BtnRestore.IsEnabled = false;
            var (success, message) = await _licenseService.RestorePurchasesAsync();
            BtnRestore.IsEnabled = true;
            MessageBox.Show(message, success ? BarcodePrint.Services.LocalizationService.Instance["Loc_6865fdda"] : BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Information);
            BindModuleInfo();
            if (_licenseService.GetModuleState(_moduleType).IsPurchased)
            {
                PurchaseSucceeded = true;
                DialogResult = true;
                Close();
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
