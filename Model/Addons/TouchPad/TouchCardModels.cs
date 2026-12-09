using System;
using System.Collections.Generic;
using System.IO;
using Argon;

namespace BarcodePrint.Model.Addons.TouchPad
{
    public sealed class TouchCardItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Category { get; set; } = BarcodePrint.Services.LocalizationService.Instance["TouchCatGeneral"];
        public string CardTitle { get; set; } = BarcodePrint.Services.LocalizationService.Instance["TouchNewCardDefaultTitle"];
        public string CardColorHex { get; set; } = "#2563EB";
        public double PaperWidthMm { get; set; } = 50.0;
        public double PaperHeightMm { get; set; } = 30.0;
        public int DefaultCopies { get; set; } = 1;

        public string PrintHeader { get; set; } = "";
        public string PrintBody { get; set; } = "";
        public string PrintFooter { get; set; } = "";
        public string BarcodeValue { get; set; } = "";
        public string BarcodeFormatType { get; set; } = ""; // "", "BARCODE", "QR"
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
        public string DateFormat { get; set; } = "yyyy-MM-dd";
        public string TimeFormat { get; set; } = "HH:mm";
        public int SerialDigits { get; set; } = 3;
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

        private static readonly Dictionary<string, string> DefaultKoreanTextKeys = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "일반", "TouchCatGeneral" },
            { "새 터치 카드", "TouchNewCardDefaultTitle" },
            { "카페·식품", "TouchCatCafe" },
            { "물류·포장", "TouchCatLogistics" },
            { "매장·안내", "TouchCatStore" },

            { "당일 제조 · 소비기한 +3일", "TouchSample1Title" },
            { "신선 당일 제조", "TouchSample1Header" },
            { "제조일: {{오늘}} {{현재시간}}\n소비기한: {{+3일}} 까지", "TouchSample1Body" },
            { "냉장보관 (0~10℃)", "TouchSample1Footer" },

            { "아이스 아메리카노 (픽업)", "TouchSample2Title" },
            { "주문번호 #{{일련번호}}", "TouchSample2Header" },
            { "아이스 아메리카노 (ICE)\n제조시간: {{현재시간}}", "TouchSample2Body" },
            { "맛있게 드세요!", "TouchSample2Footer" },

            { "유통기한 +7일 (냉동)", "TouchSample3Title" },
            { "소분·보관 라벨", "TouchSample3Header" },
            { "소분일: {{오늘}}\n만료일: {{+7일}}", "TouchSample3Body" },
            { "냉동보관 (-18℃ 이하)", "TouchSample3Footer" },

            { "취급주의 / 파손주의", "TouchSample4Title" },
            { "⚠️ 파손 주의 ⚠️", "TouchSample4Header" },
            { "유리·정밀제품 포함\n던지거나 밟지 마세요!", "TouchSample4Body" },
            { "출고일: {{오늘}}", "TouchSample4Footer" },

            { "합포장 / 부분배송", "TouchSample5Title" },
            { "📦 합포장 확인", "TouchSample5Header" },
            { "여러 박스로 분리 배송됩니다.\n검수번호: {{일련번호}}", "TouchSample5Body" },

            { "개봉 시 교환/반품 불가", "TouchSample6Title" },
            { "SEAL · 봉인 라벨", "TouchSample6Header" },
            { "스티커 훼손 및 개봉 시\n교환·반품이 불가합니다.", "TouchSample6Body" },
            { "검수완료 {{오늘}}", "TouchSample6Footer" },

            { "검수 완료 스티커", "TouchSample7Title" },
            { "검수일자: {{오늘}}\n일련번호: #{{일련번호}}", "TouchSample7Body" },
            { "정상 출고 승인", "TouchSample7Footer" },

            { "와이파이 안내 QR", "TouchSample8Title" },
            { "매장 무료 와이파이\nQR코드를 스캔하세요", "TouchSample8Body" }
        };

        /// <summary>
        /// 기존 저장 데이터에 포함된 기본 한국어 카테고리/샘플 카드 문구 및 매크로 토큰을 현재 언어팩으로 변환합니다.
        /// 사용자가 직접 수정한 커스텀 문구는 그대로 유지합니다.
        /// </summary>
        public static string TranslateDefaultText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            var loc = BarcodePrint.Services.LocalizationService.Instance;
            string result = text;

            if (DefaultKoreanTextKeys.TryGetValue(text, out string key))
            {
                result = loc[key];
            }
            else
            {
                const string copySuffix = " (복사)";
                if (text.EndsWith(copySuffix, StringComparison.Ordinal))
                {
                    string baseText = text.Substring(0, text.Length - copySuffix.Length);
                    if (DefaultKoreanTextKeys.TryGetValue(baseText, out string baseKey))
                    {
                        result = $"{loc[baseKey]} {loc["TouchCardCopySuffix"]}";
                    }
                    else
                    {
                        result = $"{baseText} {loc["TouchCardCopySuffix"]}";
                    }
                }
            }

            // 비한국어 환경에서는 한국어 매크로 토큰을 공용 영문 토큰으로 자동 변환
            string lang = (loc.CurrentLanguageCode ?? "ko").ToLowerInvariant();
            if (!lang.StartsWith("ko"))
            {
                result = result
                    .Replace("{{오늘}}", "{{TODAY}}")
                    .Replace("{{현재시간}}", "{{TIME}}")
                    .Replace("{{일련번호}}", "{{COUNT}}")
                    .Replace("{{SERIAL}}", "{{COUNT}}")
                    .Replace("{{요일}}", "{{WEEKDAY}}")
                    .Replace("{{+1개월}}", "{{+1M}}")
                    .Replace("{{+6개월}}", "{{+6M}}")
                    .Replace("{{+1년}}", "{{+1Y}}");
                result = System.Text.RegularExpressions.Regex.Replace(result, @"\{\{\+(\d+)일\}\}", "{{+$1D}}");
            }

            return result;
        }

        public static TouchPadData CreateDefaultData()
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            return new TouchPadData
            {
                SerialDateKey = DateTime.Now.ToString("yyyy-MM-dd"),
                DailySerialCounter = 0,
                Cards = new List<TouchCardItem>
                {
                    new TouchCardItem
                    {
                        Category = loc["TouchCatCafe"],
                        CardTitle = loc["TouchSample1Title"],
                        CardColorHex = "#059669",
                        PrintHeader = loc["TouchSample1Header"],
                        PrintBody = loc["TouchSample1Body"],
                        PrintFooter = loc["TouchSample1Footer"],
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = loc["TouchCatCafe"],
                        CardTitle = loc["TouchSample2Title"],
                        CardColorHex = "#2563EB",
                        PrintHeader = loc["TouchSample2Header"],
                        PrintBody = loc["TouchSample2Body"],
                        PrintFooter = loc["TouchSample2Footer"],
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = loc["TouchCatCafe"],
                        CardTitle = loc["TouchSample3Title"],
                        CardColorHex = "#0284C7",
                        PrintHeader = loc["TouchSample3Header"],
                        PrintBody = loc["TouchSample3Body"],
                        PrintFooter = loc["TouchSample3Footer"],
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = loc["TouchCatLogistics"],
                        CardTitle = loc["TouchSample4Title"],
                        CardColorHex = "#DC2626",
                        PrintHeader = loc["TouchSample4Header"],
                        PrintBody = loc["TouchSample4Body"],
                        PrintFooter = loc["TouchSample4Footer"],
                        PaperWidthMm = 60, PaperHeightMm = 40
                    },
                    new TouchCardItem
                    {
                        Category = loc["TouchCatLogistics"],
                        CardTitle = loc["TouchSample5Title"],
                        CardColorHex = "#D97706",
                        PrintHeader = loc["TouchSample5Header"],
                        PrintBody = loc["TouchSample5Body"],
                        PrintFooter = "{{오늘}} {{현재시간}}",
                        PaperWidthMm = 60, PaperHeightMm = 40
                    },
                    new TouchCardItem
                    {
                        Category = loc["TouchCatLogistics"],
                        CardTitle = loc["TouchSample6Title"],
                        CardColorHex = "#7C3AED",
                        PrintHeader = loc["TouchSample6Header"],
                        PrintBody = loc["TouchSample6Body"],
                        PrintFooter = loc["TouchSample6Footer"],
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = loc["TouchCatStore"],
                        CardTitle = loc["TouchSample7Title"],
                        CardColorHex = "#0D9488",
                        PrintHeader = "QUALITY CHECK OK",
                        PrintBody = loc["TouchSample7Body"],
                        PrintFooter = loc["TouchSample7Footer"],
                        PaperWidthMm = 50, PaperHeightMm = 30
                    },
                    new TouchCardItem
                    {
                        Category = loc["TouchCatStore"],
                        CardTitle = loc["TouchSample8Title"],
                        CardColorHex = "#4F46E5",
                        PrintHeader = "FREE Wi-Fi",
                        PrintBody = loc["TouchSample8Body"],
                        BarcodeValue = "WIFI:T:WPA;S:StoreGuest;P:12345678;;",
                        PaperWidthMm = 50, PaperHeightMm = 40
                    }
                }
            };
        }
    }
}
