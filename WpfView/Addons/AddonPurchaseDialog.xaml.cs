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
                TxtStatusChip.Text = "구매 완료";
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
                TxtBannerTitle.Text = "🟢 이미 영구 라이선스를 보유하고 계십니다.";
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
                TxtBannerDesc.Text = "모든 기능을 횟수와 기간 제한 없이 사용하실 수 있습니다.";
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
                BtnPurchase.IsEnabled = false;
                BtnPurchase.Content = "✓ 이미 보유 중인 기능입니다";
            }
            else if (state.Status == AddonLicenseStatus.DailyTicketExhausted)
            {
                TxtStatusChip.Text = $"체험 D-{state.RemainingTrialDays} · 오늘 0/3회";
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(255, 251, 235));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(253, 230, 138));
                TxtBannerTitle.Text = "⏳ 오늘 무료 체험 티켓(3회)을 모두 사용하셨습니다.";
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(146, 64, 14));
                TxtBannerDesc.Text = $"내일 자정(00:00)에 티켓 3회가 다시 충전됩니다. (남은 체험 기간: {state.RemainingTrialDays}일)\n기다리지 않고 지금 바로 영구 소장 구매하시면 무제한으로 즉시 출력할 수 있습니다.";
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
            }
            else if (state.Status == AddonLicenseStatus.TrialActive)
            {
                TxtStatusChip.Text = $"체험 D-{state.RemainingTrialDays} · {state.RemainingTicketsToday}/3회";
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254));
                TxtBannerTitle.Text = $"🎁 현재 7일 무료 체험 중입니다 (남은 일수: {state.RemainingTrialDays}일)";
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(30, 64, 175));
                TxtBannerDesc.Text = $"오늘 남은 무료 티켓: {state.RemainingTicketsToday}/{state.DailyTicketLimit}회. 영구 구매 시 티켓 제한과 체험 만료 없이 평생 사용 가능합니다.";
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235));
            }
            else
            {
                TxtStatusChip.Text = "체험 만료 · 잠김";
                BannerBorder.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
                BannerBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 202, 202));
                TxtBannerTitle.Text = state.Status == AddonLicenseStatus.ClockTampered
                    ? "🔒 시스템 시간 변경이 감지되어 체험이 제한되었습니다."
                    : "🔒 7일 무료 체험 기간이 종료되었습니다.";
                TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(153, 27, 27));
                TxtBannerDesc.Text = "체험 기간 만료 후에는 해당 스튜디오 진입이 차단됩니다.\nMicrosoft Store에서 단품으로 영구 잠금 해제하시면 바로 이어서 사용하실 수 있습니다.";
                TxtBannerDesc.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
            }
        }

        private async void OnPurchaseClick(object sender, RoutedEventArgs e)
        {
            BtnPurchase.IsEnabled = false;
            BtnPurchase.Content = "⏳ Microsoft Store 결제창 연결 중...";

            var (success, message) = await _licenseService.PurchaseAddonAsync(_moduleType, this);
            if (success)
            {
                PurchaseSucceeded = true;
                MessageBox.Show(message, "구매 완료", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            else
            {
                MessageBox.Show(message, "안내", MessageBoxButton.OK, MessageBoxImage.Information);
                BtnPurchase.IsEnabled = true;
                BtnPurchase.Content = "🛒 Microsoft Store에서 영구 구매하기";
                BindModuleInfo();
            }
        }

        private async void OnRestoreClick(object sender, RoutedEventArgs e)
        {
            BtnRestore.IsEnabled = false;
            var (success, message) = await _licenseService.RestorePurchasesAsync();
            BtnRestore.IsEnabled = true;
            MessageBox.Show(message, success ? "동기화 완료" : "안내", MessageBoxButton.OK, MessageBoxImage.Information);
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
