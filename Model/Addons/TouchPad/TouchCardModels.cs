using System;
using System.Collections.Generic;
using System.IO;
using Argon;

namespace BarcodePrint.Model.Addons.TouchPad
{
    public sealed class TouchCardItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Category { get; set; } = "일반";
        public string CardTitle { get; set; } = "새 터치 카드";
        public string CardColorHex { get; set; } = "#2563EB";
        public double PaperWidthMm { get; set; } = 50.0;
        public double PaperHeightMm { get; set; } = 30.0;
        public int DefaultCopies { get; set; } = 1;

        public string PrintHeader { get; set; } = "";
        public string PrintBody { get; set; } = "";
        public string PrintFooter { get; set; } = "";
        public string BarcodeValue { get; set; } = "";
        public string LinkedLbmPath { get; set; } = "";

        /// <summary>
        /// 카드별 전용 출력 프린터 이름 (비어 있으면 상단 기본 프린터 사용)
        /// </summary>
        public string TargetPrinterName { get; set; } = "";
    }

    /// <summary>
    /// 터치 패드용 프린터별 개별 인쇄 설정 프로필 (다중 프린터 환경 지원)
    /// </summary>
    public sealed class TouchPrinterProfile
    {
        public string PrinterName { get; set; } = "";
        public int Dpi { get; set; } = 0; // 0: 자동 감지, 203, 300
        public bool IsContinuous { get; set; } = false;
        public bool? UseThermalRibbon { get; set; } = null; // null: 프린터 기본, true: 열전사, false: 감열
        public bool? UseCutter { get; set; } = null; // null: 프린터 기본, true: 커팅, false: 미사용
        public double OffsetXMm { get; set; } = 0.0;
        public double OffsetYMm { get; set; } = 0.0;
    }

    public sealed class TouchPadData
    {
        public string SerialDateKey { get; set; } = "";
        public int DailySerialCounter { get; set; } = 0;
        public List<string> Categories { get; set; } = new List<string>();
        public List<TouchCardItem> Cards { get; set; } = new List<TouchCardItem>();
        public Dictionary<string, TouchPrinterProfile> PrinterProfiles { get; set; } = new Dictionary<string, TouchPrinterProfile>(StringComparer.OrdinalIgnoreCase);
    }

    public static class TouchPadBoardStore
    {
        private static string BoardFilePath =>
            Path.Combine(AppDataPathHelper.WritableInfoDirectory, "touchpad_boards.json");

        public static TouchPadData Load()
        {
            try
            {
                if (File.Exists(BoardFilePath))
                {
                    string json = File.ReadAllText(BoardFilePath);
                    var data = JsonConvert.DeserializeObject<TouchPadData>(json);
                    if (data != null && data.Cards != null)
                    {
                        EnsureCategoriesSynced(data);
                        return data;
                    }
                }
            }
            catch { }

            var def = CreateDefaultData();
            EnsureCategoriesSynced(def);
            Save(def);
            return def;
        }

        public static void EnsureCategoriesSynced(TouchPadData data)
        {
            if (data == null) return;
            if (data.Categories == null) data.Categories = new List<string>();
            if (data.Cards == null) data.Cards = new List<TouchCardItem>();

            var cleaned = new List<string>();
            foreach (var c in data.Categories)
            {
                string trimmed = c?.Trim();
                if (!string.IsNullOrEmpty(trimmed) && trimmed != "전체" && !cleaned.Contains(trimmed))
                {
                    cleaned.Add(trimmed);
                }
            }

            foreach (var card in data.Cards)
            {
                string cat = string.IsNullOrWhiteSpace(card.Category) ? "일반" : card.Category.Trim();
                card.Category = cat;
                if (cat != "전체" && !cleaned.Contains(cat))
                {
                    cleaned.Add(cat);
                }
            }

            if (cleaned.Count == 0)
            {
                cleaned.Add("카페·식품");
                cleaned.Add("물류·포장");
                cleaned.Add("매장·안내");
            }

            data.Categories = cleaned;
        }

        public static void Save(TouchPadData data)
        {
            try
            {
                EnsureCategoriesSynced(data);
                string dir = Path.GetDirectoryName(BoardFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(BoardFilePath, JsonConvert.SerializeObject(data, Formatting.Indented));
            }
            catch { }
        }

        public static int PeekNextDailySerial(TouchPadData data)
        {
            if (data == null) return 1;
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (data.SerialDateKey != today) return 1;
            return data.DailySerialCounter + 1;
        }

        public static int NextDailySerial(TouchPadData data)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (data.SerialDateKey != today)
            {
                data.SerialDateKey = today;
                data.DailySerialCounter = 0;
            }
            data.DailySerialCounter++;
            Save(data);
            return data.DailySerialCounter;
        }

        public static TouchPadData CreateDefaultData()
        {
            return new TouchPadData
            {
                SerialDateKey = DateTime.Now.ToString("yyyy-MM-dd"),
                DailySerialCounter = 0,
                Cards = new List<TouchCardItem>
                {
                    new TouchCardItem
                    {
                        Category = "카페·식품",
                        CardTitle = "당일 제조 · 소비기한 +3일",
                        CardColorHex = "#059669",
                        PrintHeader = "신선 당일 제조",
                        PrintBody = "제조일: {{오늘}} {{현재시간}}\n소비기한: {{+3일}} 까지",
                        PrintFooter = "냉장보관 (0~10℃)",
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = "카페·식품",
                        CardTitle = "아이스 아메리카노 (픽업)",
                        CardColorHex = "#2563EB",
                        PrintHeader = "주문번호 #{{일련번호}}",
                        PrintBody = "아이스 아메리카노 (ICE)\n제조시간: {{현재시간}}",
                        PrintFooter = "맛있게 드세요!",
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = "카페·식품",
                        CardTitle = "유통기한 +7일 (냉동)",
                        CardColorHex = "#0284C7",
                        PrintHeader = "소분·보관 라벨",
                        PrintBody = "소분일: {{오늘}}\n만료일: {{+7일}}",
                        PrintFooter = "냉동보관 (-18℃ 이하)",
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = "물류·포장",
                        CardTitle = "취급주의 / 파손주의",
                        CardColorHex = "#DC2626",
                        PrintHeader = "⚠️ 파손 주의 ⚠️",
                        PrintBody = "유리·정밀제품 포함\n던지거나 밟지 마세요!",
                        PrintFooter = "출고일: {{오늘}}",
                        PaperWidthMm = 60, PaperHeightMm = 40
                    },
                    new TouchCardItem
                    {
                        Category = "물류·포장",
                        CardTitle = "합포장 / 부분배송",
                        CardColorHex = "#D97706",
                        PrintHeader = "📦 합포장 확인",
                        PrintBody = "여러 박스로 분리 배송됩니다.\n검수번호: {{일련번호}}",
                        PrintFooter = "{{오늘}} {{현재시간}}",
                        PaperWidthMm = 60, PaperHeightMm = 40
                    },
                    new TouchCardItem
                    {
                        Category = "물류·포장",
                        CardTitle = "개봉 시 교환/반품 불가",
                        CardColorHex = "#7C3AED",
                        PrintHeader = "SEAL · 봉인 라벨",
                        PrintBody = "스티커 훼손 및 개봉 시\n교환·반품이 불가합니다.",
                        PrintFooter = "검수완료 {{오늘}}",
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = "매장·안내",
                        CardTitle = "검수 완료 스티커",
                        CardColorHex = "#0D9488",
                        PrintHeader = "QUALITY CHECK OK",
                        PrintBody = "검수일자: {{오늘}}\n일련번호: #{{일련번호}}",
                        PrintFooter = "정상 출고 승인",
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = "매장·안내",
                        CardTitle = "와이파이 안내 QR",
                        CardColorHex = "#4F46E5",
                        PrintHeader = "FREE Wi-Fi",
                        PrintBody = "매장 무료 와이파이\nQR코드를 스캔하세요",
                        BarcodeValue = "WIFI:T:WPA;S:StoreGuest;P:12345678;;",
                        PaperWidthMm = 50, PaperHeightMm = 40
                    }
                }
            };
        }
    }
}
