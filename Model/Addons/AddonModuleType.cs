using System;
using System.Collections.Generic;

namespace BarcodePrint.Model.Addons
{
    /// <summary>
    /// Microsoft Store 단품 인앱 결제(IAP) 대상 추가 기능 모듈 구분
    /// </summary>
    public enum AddonModuleType
    {
        BarcodeSplitter = 0,
        FlowerRibbon = 1,
        QuickTouchPad = 2,
        ScanToPrint = 3
    }

    /// <summary>
    /// 모듈별 라이선스 및 무료 체험 상태
    /// </summary>
    public enum AddonLicenseStatus
    {
        Purchased = 0,              // 단품 구매 완료 (무제한)
        TrialActive = 1,            // 7일 무료 체험 중 & 오늘 티켓 잔여 있음
        DailyTicketExhausted = 2,   // 7일 무료 체험 중이나 오늘 3회 티켓 모두 소진
        TrialExpired = 3,           // 7일 무료 체험 만료 (접근 차단)
        ClockTampered = 4           // 시스템 시계 조작 감지 (접근 차단)
    }

    /// <summary>
    /// 테스트/QA용 라이선스 시뮬레이션 모드
    /// </summary>
    public enum LicenseSimulationMode
    {
        None = 0,
        ForcePurchased = 1,
        ForceTrialActive = 2,
        ForceDailyExhausted = 3,
        ForceTrialExpired = 4
    }

    /// <summary>
    /// 각 단품 애드온 모듈의 메타데이터 및 Microsoft Store Add-on ID 매핑
    /// </summary>
    public sealed class AddonModuleMetadata
    {
        public AddonModuleType ModuleType { get; set; }
        public string StoreAddonKey { get; set; }
        public string StoreProductId { get; set; }
        public string Icon { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Description { get; set; }
        public string AccentColorHex { get; set; }
        public string AccentBgHex { get; set; }
        public string DefaultPriceText { get; set; }
        public string[] Highlights { get; set; }

        private static readonly Dictionary<AddonModuleType, AddonModuleMetadata> _catalog =
            new Dictionary<AddonModuleType, AddonModuleMetadata>
            {
                [AddonModuleType.BarcodeSplitter] = new AddonModuleMetadata
                {
                    ModuleType = AddonModuleType.BarcodeSplitter,
                    StoreAddonKey = "addon_barcode_splitter",
                    // Partner Center Add-on 생성 후 발급되는 12자리 Store ID로 교체 가능
                    StoreProductId = "9N_BARCODE_SPLITTER",
                    Icon = "📦",
                    Title = "쇼핑몰 A4 바코드 분할기",
                    Subtitle = "쿠팡·아마존 FBA·이베이 낱장 분리",
                    Description = "A4 1장에 여러 개가 묶여 나온 바코드 PDF를 자동 인식·분할하여 감열 라벨프린터로 1장씩 연속 출력합니다.",
                    AccentColorHex = "#2563EB",
                    AccentBgHex = "#EFF6FF",
                    DefaultPriceText = "₩19,900 (영구 소장)",
                    Highlights = new[]
                    {
                        "쿠팡(40/24/18칸), 아마존 FBA(44/30/27칸) 등 10종 표준 규격 내장",
                        "바코드·여백 자동 감지 및 마우스 드래그 실시간 경계 미세조정",
                        "빈 칸(백지) 자동 제외, 유통기한/일련번호 오버레이 및 다중 PDF 저장"
                    }
                },
                [AddonModuleType.FlowerRibbon] = new AddonModuleMetadata
                {
                    ModuleType = AddonModuleType.FlowerRibbon,
                    StoreAddonKey = "addon_flower_ribbon",
                    StoreProductId = "9N_FLOWER_RIBBON",
                    Icon = "🌸",
                    Title = "꽃집 화환·근조 리본 스튜디오",
                    Subtitle = "좌/우 리본 쌍(Pair) 세로쓰기 전용",
                    Description = "경조사어와 보내는 이를 입력하면 초장축 리본 비율에 맞춰 글자 크기·자간을 자동 배분하고 좌/우 세트를 연속 인쇄합니다.",
                    AccentColorHex = "#DB2777",
                    AccentBgHex = "#FDF2F8",
                    DefaultPriceText = "₩24,900 (영구 소장)",
                    Highlights = new[]
                    {
                        "좌측(보내는 이) · 우측(경조사어) 한 쌍 동시 편집 및 실시간 미리보기",
                        "상단 꽂이·하단 레이스 여백 제외 구간 Auto-Fit 세로쓰기 & 장평 자동 맞춤",
                        "축발전(祝發展)·근조(謹弔) 등 경조사 한자/한글 원클릭 상용구 사전 내장"
                    }
                },
                [AddonModuleType.QuickTouchPad] = new AddonModuleMetadata
                {
                    ModuleType = AddonModuleType.QuickTouchPad,
                    StoreAddonKey = "addon_quick_touchpad",
                    StoreProductId = "9N_QUICK_TOUCHPAD",
                    Icon = "⚡",
                    Title = "원클릭 터치 출력 패드",
                    Subtitle = "카드·버튼 터치 즉시 0.1초 고속 출력",
                    Description = "자주 쓰는 문구·유통기한·기존 .lbm 서식을 컬러 카드 버튼으로 등록해 두고 터치 한 번으로 팝업 없이 즉시 출력합니다.",
                    AccentColorHex = "#059669",
                    AccentBgHex = "#ECFDF5",
                    DefaultPriceText = "₩14,900 (영구 소장)",
                    Highlights = new[]
                    {
                        "매장 POS·주방·물류 검수대 최적화 대형 컬러 카드 그리드(3×3 ~ 5×4)",
                        "{{오늘}}, {{+3일}}, {{+1개월}}, {{일련번호}} 실시간 동적 변수 자동 치환",
                        "간편 텍스트/바코드 카드 생성 및 기존 .lbm 템플릿 파일 원클릭 연결"
                    }
                },
                [AddonModuleType.ScanToPrint] = new AddonModuleMetadata
                {
                    ModuleType = AddonModuleType.ScanToPrint,
                    StoreAddonKey = "addon_scan_to_print",
                    StoreProductId = "9N_SCAN_TO_PRINT",
                    Icon = "📡",
                    Title = "퀵 스캔 출력",
                    Subtitle = "바코드 스캔 0.5초 자동 출력 · 엑셀 조회 매칭",
                    Description = "바코드 스캐너로 스캔하는 즉시 동일 바코드를 복제 출력하거나, 연동된 엑셀 상품표에서 품명·가격·규격을 조회해 라벨을 자동 발행합니다.",
                    AccentColorHex = "#7C3AED",
                    AccentBgHex = "#F5F3FF",
                    DefaultPriceText = "₩19,900 (영구 소장)",
                    Highlights = new[]
                    {
                        "즉시 복제 출력 (CODE128·EAN13·QR·CODE39) 및 1회 스캔당 다중 매수 지원",
                        "엑셀 상품 데이터 O(1) 고속 조회 매칭 (상품명·규격·가격 자동 인쇄)",
                        "입력 포커스 자동 고정, 중복 스캔 경고 및 실시간 스캔 이력 엑셀 저장"
                    }
                }
            };

        public static AddonModuleMetadata Get(AddonModuleType type)
        {
            return _catalog[type];
        }

        public static IEnumerable<AddonModuleMetadata> GetAll()
        {
            return _catalog.Values;
        }
    }
}
