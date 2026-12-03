using System;
using System.Threading.Tasks;
using System.Windows;
using BarcodePrint.Model.Addons;

namespace BarcodePrint.Services
{
    public interface IStoreLicenseService
    {
        event EventHandler<AddonModuleType> LicenseChanged;

        bool IsRunningAsMsixPackage { get; }
        LicenseSimulationMode SimulationMode { get; set; }

        /// <summary>
        /// 모듈의 현재 접근/체험/티켓 상태 조회 (UI 표시용, 체험 시작 기록 안 함)
        /// </summary>
        AddonLicenseState GetModuleState(AddonModuleType module);

        /// <summary>
        /// 모듈 창 진입 시 호출: 최초 진입이면 7일 체험을 개시하고 현재 상태 반환
        /// </summary>
        AddonLicenseState EnterModuleAndStartTrialIfNeeded(AddonModuleType module);

        /// <summary>
        /// 인쇄/저장 등 핵심 실행 1회 시 티켓 차감 시도
        /// </summary>
        bool TryConsumeTicket(AddonModuleType module, out AddonLicenseState updatedState);

        /// <summary>
        /// Microsoft Store 상품 가격/정보 동기화
        /// </summary>
        Task RefreshStoreProductsAsync();

        /// <summary>
        /// Microsoft Store 단품 인앱 결제 실행 (WPF Window 핸들 바인딩 포함)
        /// </summary>
        Task<(bool Success, string Message)> PurchaseAddonAsync(AddonModuleType module, Window ownerWindow);

        /// <summary>
        /// Microsoft Store 구매 내역 복원/동기화
        /// </summary>
        Task<(bool Success, string Message)> RestorePurchasesAsync();

        /// <summary>
        /// 로컬 QA/테스트용: 특정 모듈 또는 전체 체험 상태 초기화 / 시뮬레이션 구매 토글
        /// </summary>
        void ResetTrialForTesting(AddonModuleType? module = null);
        void SetSimulatedPurchaseForTesting(AddonModuleType module, bool purchased);
    }
}
