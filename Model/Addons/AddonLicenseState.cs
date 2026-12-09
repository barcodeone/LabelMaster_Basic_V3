using System;

namespace BarcodePrint.Model.Addons
{
    /// <summary>
    /// 특정 애드온 모듈의 현재 라이선스/체험/일일 티켓 상태 스냅샷
    /// </summary>
    public sealed class AddonLicenseState
    {
        public const int TRIAL_DURATION_DAYS = 7;
        public const int DAILY_FREE_TICKETS = 3;

        public AddonModuleType ModuleType { get; set; }
        public AddonLicenseStatus Status { get; set; }
        public bool IsPurchased { get; set; }
        public bool HasTrialStarted { get; set; }
        public DateTime? FirstStartedUtc { get; set; }
        public DateTime? TrialEndsUtc { get; set; }
        public int RemainingTrialDays { get; set; }
        public int RemainingTicketsToday { get; set; }
        public int UsedTicketsToday { get; set; }
        public int DailyTicketLimit => DAILY_FREE_TICKETS;
        public string StoreDisplayPrice { get; set; }
        public bool IsStoreProductAvailable { get; set; }

        /// <summary>
        /// 모듈 전용 창(Window) 진입 가능 여부 (7일 만료 또는 시계 조작 시 차단)
        /// </summary>
        public bool CanOpenModule =>
            Status == AddonLicenseStatus.Purchased ||
            Status == AddonLicenseStatus.TrialActive ||
            Status == AddonLicenseStatus.DailyTicketExhausted;

        /// <summary>
        /// 실제 출력/저장 실행 가능 여부
        /// </summary>
        public bool CanExecuteAction =>
            Status == AddonLicenseStatus.Purchased ||
            (Status == AddonLicenseStatus.TrialActive && RemainingTicketsToday > 0);

        /// <summary>
        /// 대시보드 카드/사이드바에 표시할 짧은 배지 텍스트
        /// </summary>
        public string ShortBadgeText
        {
            get
            {
                switch (Status)
                {
                    case AddonLicenseStatus.Purchased:
                        return "PRO";
                    case AddonLicenseStatus.TrialActive:
                        return HasTrialStarted ? $"체험 D-{RemainingTrialDays} ({RemainingTicketsToday}/3)" : "7일 무료체험";
                    case AddonLicenseStatus.DailyTicketExhausted:
                        return $"오늘 소진 (0/3)";
                    case AddonLicenseStatus.ClockTampered:
                        return "🔒 시계확인";
                    case AddonLicenseStatus.TrialExpired:
                    default:
                        return "🔒 만료됨";
                }
            }
        }

        /// <summary>
        /// 창 상단 상태바에 표시할 상세 안내 문구
        /// </summary>
        public string HeaderBannerText
        {
            get
            {
                var loc = BarcodePrint.Services.LocalizationService.Instance;
                switch (Status)
                {
                    case AddonLicenseStatus.Purchased:
                        return loc["LicenseFull"];
                    case AddonLicenseStatus.TrialActive:
                        return string.Format(loc["LicenseTrialFmt"], RemainingTrialDays, RemainingTicketsToday, DAILY_FREE_TICKETS);
                    case AddonLicenseStatus.DailyTicketExhausted:
                        return loc["LicenseExhausted"];
                    case AddonLicenseStatus.ClockTampered:
                        return loc["LicenseClockTampered"];
                    case AddonLicenseStatus.TrialExpired:
                    default:
                        return loc["LicenseExpired"];
                }
            }
        }
    }
}
