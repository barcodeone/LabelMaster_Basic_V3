using System;
using System.Collections.Generic;
using System.IO;
using Argon;

namespace BarcodePrint.Model.Addons.Ribbon
{
    public sealed class RibbonPhrasePreset
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Category { get; set; }
        public string DisplayLabel { get; set; }
        public string PhraseText { get; set; }
        public string MeaningHint { get; set; } = "";
        public bool IsCustom { get; set; } = false;

        [JsonIgnore]
        public string ComboDisplay => IsCustom
            ? $"★ {DisplayLabel}"
            : (string.IsNullOrWhiteSpace(MeaningHint) ? DisplayLabel : $"{DisplayLabel}  ·  {MeaningHint}");

        public static List<RibbonPhrasePreset> BuiltInPhrases => new List<RibbonPhrasePreset>
        {
            new RibbonPhrasePreset { Category = "개업·발전", DisplayLabel = "祝 發 展", PhraseText = "祝發展", MeaningHint = "축발전 · 개업·이전·창립 축하" },
            new RibbonPhrasePreset { Category = "개업·발전", DisplayLabel = "축 발 전", PhraseText = "축발전", MeaningHint = "개업·이전·창립 축하 (한글)" },
            new RibbonPhrasePreset { Category = "개업·발전", DisplayLabel = "祝 開 業", PhraseText = "祝開業", MeaningHint = "축개업 · 새 매장/사업 개업 축하" },
            new RibbonPhrasePreset { Category = "개업·발전", DisplayLabel = "祝 繁 榮", PhraseText = "祝繁榮", MeaningHint = "축번영 · 사업 번창과 번영 기원" },
            new RibbonPhrasePreset { Category = "개업·발전", DisplayLabel = "대박나세요", PhraseText = "대박나세요", MeaningHint = "개업·오픈 축하 (친근한 표현)" },

            new RibbonPhrasePreset { Category = "결혼·축하", DisplayLabel = "祝 結 婚", PhraseText = "祝結婚", MeaningHint = "축결혼 · 신랑 측 결혼 축하" },
            new RibbonPhrasePreset { Category = "결혼·축하", DisplayLabel = "축 결 혼", PhraseText = "축결혼", MeaningHint = "결혼 축하 (한글)" },
            new RibbonPhrasePreset { Category = "결혼·축하", DisplayLabel = "祝 華 婚", PhraseText = "祝華婚", MeaningHint = "축화혼 · 신부 측 결혼 축하" },
            new RibbonPhrasePreset { Category = "결혼·축하", DisplayLabel = "祝 榮 轉", PhraseText = "祝榮轉", MeaningHint = "축영전 · 승진·더 좋은 자리로 발령 축하" },
            new RibbonPhrasePreset { Category = "결혼·축하", DisplayLabel = "祝 就 任", PhraseText = "祝就任", MeaningHint = "축취임 · 대표·임원 취임 축하" },

            new RibbonPhrasePreset { Category = "근조·추모", DisplayLabel = "謹 弔", PhraseText = "謹弔", MeaningHint = "근조 · 장례·삼가 조의를 표함" },
            new RibbonPhrasePreset { Category = "근조·추모", DisplayLabel = "근 조", PhraseText = "근조", MeaningHint = "장례·조의 (한글)" },
            new RibbonPhrasePreset { Category = "근조·추모", DisplayLabel = "삼가 고인의 명복을 빕니다", PhraseText = "삼가고인의명복을빕니다", MeaningHint = "장례 조의 (한글 풀문구)" },
            new RibbonPhrasePreset { Category = "근조·추모", DisplayLabel = "삼가 故人의 冥福을 빕니다", PhraseText = "삼가故人의冥福을빕니다", MeaningHint = "삼가 고인의 명복을 빕니다 (한자 혼용)" },
            new RibbonPhrasePreset { Category = "근조·추모", DisplayLabel = "追 慕", PhraseText = "追慕", MeaningHint = "추모 · 고인을 그리며 기림" }
        };
    }

    public sealed class RibbonTemplatePreset
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public RibbonProjectModel Project { get; set; } = new RibbonProjectModel();
    }

    public sealed class RibbonProjectModel
    {
        public double RibbonWidthMm { get; set; } = 60.0;
        public double RibbonLengthMm { get; set; } = 1200.0;
        public double TopMarginMm { get; set; } = 150.0;
        public double BottomMarginMm { get; set; } = 100.0;
        public double SideMarginMm { get; set; } = 2.5;

        public string RightPhrase { get; set; } = "祝發展";
        public string LeftSenderMain { get; set; } = "(주)이엔드림 대표 홍길동";
        public string LeftSenderSub { get; set; } = "";
        public bool UseTwoColumnSender { get; set; } = false;

        public string FontFamilyName { get; set; } = "궁서";
        public bool IsBold { get; set; } = true;
        public double FontScaleRatio { get; set; } = 1.0;
        public double VerticalStretchRatio { get; set; } = 1.0;
        public double LetterSpacingRatio { get; set; } = 1.0;

        // 좌·우 리본 개별 폰트 크기/장평/자간 (null이면 기존 공용 값으로 자동 호환)
        public double? LeftFontScaleRatio { get; set; }
        public double? LeftVerticalStretchRatio { get; set; }
        public double? LeftLetterSpacingRatio { get; set; }

        public double? RightFontScaleRatio { get; set; }
        public double? RightVerticalStretchRatio { get; set; }
        public double? RightLetterSpacingRatio { get; set; }

        public double GetEffectiveFontScale(bool isRight)
        {
            double? v = isRight ? RightFontScaleRatio : LeftFontScaleRatio;
            return (v.HasValue && v.Value > 0) ? v.Value : (FontScaleRatio > 0 ? FontScaleRatio : 1.0);
        }

        public double GetEffectiveStretch(bool isRight)
        {
            double? v = isRight ? RightVerticalStretchRatio : LeftVerticalStretchRatio;
            return (v.HasValue && v.Value > 0) ? v.Value : (VerticalStretchRatio > 0 ? VerticalStretchRatio : 1.0);
        }

        public double GetEffectiveSpacing(bool isRight)
        {
            double? v = isRight ? RightLetterSpacingRatio : LeftLetterSpacingRatio;
            return (v.HasValue && v.Value > 0) ? v.Value : (LetterSpacingRatio > 0 ? LetterSpacingRatio : 1.0);
        }

        public bool UseThermalRibbon { get; set; } = true;
        public bool UseCutter { get; set; } = true;
        public int PairCopies { get; set; } = 1;
    }

    public sealed class RibbonSenderPreset
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string MainText { get; set; } = "";
        public string SubText { get; set; } = "";
        public bool UseTwoColumn { get; set; } = false;
    }

    public static class RibbonPresetStore
    {
        private static string PhrasesPath => Path.Combine(AppDataPathHelper.WritableInfoDirectory, "ribbon_custom_phrases.json");
        private static string SendersPath => Path.Combine(AppDataPathHelper.WritableInfoDirectory, "ribbon_custom_senders.json");
        private static string LastProjectPath => Path.Combine(AppDataPathHelper.WritableInfoDirectory, "ribbon_last_project.json");
        private static string TemplatesPath => Path.Combine(AppDataPathHelper.WritableInfoDirectory, "ribbon_templates.json");

        public static List<RibbonTemplatePreset> LoadTemplates()
        {
            try
            {
                if (File.Exists(TemplatesPath))
                {
                    var list = JsonConvert.DeserializeObject<List<RibbonTemplatePreset>>(File.ReadAllText(TemplatesPath));
                    if (list != null) return list;
                }
            }
            catch { }
            return new List<RibbonTemplatePreset>();
        }

        public static void SaveTemplates(List<RibbonTemplatePreset> templates)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TemplatesPath));
                File.WriteAllText(TemplatesPath, JsonConvert.SerializeObject(templates ?? new List<RibbonTemplatePreset>(), Formatting.Indented));
            }
            catch { }
        }

        public static RibbonProjectModel LoadLastProject()
        {
            try
            {
                if (File.Exists(LastProjectPath))
                {
                    var m = JsonConvert.DeserializeObject<RibbonProjectModel>(File.ReadAllText(LastProjectPath));
                    if (m != null) return m;
                }
            }
            catch { }
            return null;
        }

        public static void SaveLastProject(RibbonProjectModel model)
        {
            if (model == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LastProjectPath));
                File.WriteAllText(LastProjectPath, JsonConvert.SerializeObject(model, Formatting.Indented));
            }
            catch { }
        }

        public static List<RibbonPhrasePreset> LoadCustomPhrases()
        {
            try
            {
                if (File.Exists(PhrasesPath))
                {
                    var list = JsonConvert.DeserializeObject<List<RibbonPhrasePreset>>(File.ReadAllText(PhrasesPath));
                    if (list != null)
                    {
                        foreach (var item in list) item.IsCustom = true;
                        return list;
                    }
                }
            }
            catch { }
            return new List<RibbonPhrasePreset>();
        }

        public static void SaveCustomPhrases(List<RibbonPhrasePreset> phrases)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PhrasesPath));
                File.WriteAllText(PhrasesPath, JsonConvert.SerializeObject(phrases ?? new List<RibbonPhrasePreset>(), Formatting.Indented));
            }
            catch { }
        }

        public static List<RibbonSenderPreset> LoadCustomSenders()
        {
            try
            {
                if (File.Exists(SendersPath))
                {
                    var list = JsonConvert.DeserializeObject<List<RibbonSenderPreset>>(File.ReadAllText(SendersPath));
                    if (list != null) return list;
                }
            }
            catch { }
            return new List<RibbonSenderPreset>();
        }

        public static void SaveCustomSenders(List<RibbonSenderPreset> senders)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SendersPath));
                File.WriteAllText(SendersPath, JsonConvert.SerializeObject(senders ?? new List<RibbonSenderPreset>(), Formatting.Indented));
            }
            catch { }
        }
    }
}
