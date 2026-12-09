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

        public static List<RibbonPhrasePreset> BuiltInPhrases
        {
            get
            {
                string lang = (BarcodePrint.Services.LocalizationService.Instance.CurrentLanguageCode ?? "ko").ToLowerInvariant();
                if (lang.StartsWith("ja"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "開店・発展", DisplayLabel = "祝 御発展", PhraseText = "祝 御発展", MeaningHint = "開店・移転・創立のお祝い" },
                        new RibbonPhrasePreset { Category = "開店・発展", DisplayLabel = "祝 御開店", PhraseText = "祝 御開店", MeaningHint = "新店舗・新規オープンのお祝い" },
                        new RibbonPhrasePreset { Category = "開店・発展", DisplayLabel = "祝 御開業", PhraseText = "祝 御開業", MeaningHint = "事業・医院などの開業祝い" },
                        new RibbonPhrasePreset { Category = "開店・発展", DisplayLabel = "御 祝", PhraseText = "御祝", MeaningHint = "各種お祝い全般" },
                        new RibbonPhrasePreset { Category = "結婚・就任", DisplayLabel = "祝 御結婚", PhraseText = "祝 御結婚", MeaningHint = "ご結婚のお祝い" },
                        new RibbonPhrasePreset { Category = "結婚・就任", DisplayLabel = "祝 御就任", PhraseText = "祝 御就任", MeaningHint = "代表・役員就任のお祝い" },
                        new RibbonPhrasePreset { Category = "結婚・就任", DisplayLabel = "祝 御栄転", PhraseText = "祝 御栄転", MeaningHint = "昇進・栄転のお祝い" },
                        new RibbonPhrasePreset { Category = "弔事・供花", DisplayLabel = "御 供", PhraseText = "御供", MeaningHint = "葬儀・法要の供花" },
                        new RibbonPhrasePreset { Category = "弔事・供花", DisplayLabel = "謹 弔", PhraseText = "謹弔", MeaningHint = "謹んで哀悼の意を表します" },
                        new RibbonPhrasePreset { Category = "弔事・供花", DisplayLabel = "ご冥福をお祈り申し上げます", PhraseText = "ご冥福をお祈り申し上げます", MeaningHint = "お悔やみ・追悼" }
                    };
                }
                if (lang.StartsWith("zh"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "开业·庆典", DisplayLabel = "开业大吉", PhraseText = "开业大吉", MeaningHint = "祝贺新店开业、大展宏图" },
                        new RibbonPhrasePreset { Category = "开业·庆典", DisplayLabel = "生意兴隆", PhraseText = "生意兴隆", MeaningHint = "祝愿事业兴旺、财源广进" },
                        new RibbonPhrasePreset { Category = "开业·庆典", DisplayLabel = "财源广进", PhraseText = "财源广进", MeaningHint = "开业·乔迁祝福" },
                        new RibbonPhrasePreset { Category = "开业·庆典", DisplayLabel = "大展宏图", PhraseText = "大展宏图", MeaningHint = "祝贺公司成立·晋升发展" },
                        new RibbonPhrasePreset { Category = "婚庆·乔迁", DisplayLabel = "新婚快乐", PhraseText = "新婚快乐", MeaningHint = "新婚祝福" },
                        new RibbonPhrasePreset { Category = "婚庆·乔迁", DisplayLabel = "百年好合", PhraseText = "百年好合", MeaningHint = "婚礼庆贺" },
                        new RibbonPhrasePreset { Category = "婚庆·乔迁", DisplayLabel = "乔迁之喜", PhraseText = "乔迁之喜", MeaningHint = "搬迁·新居庆贺" },
                        new RibbonPhrasePreset { Category = "哀悼·挽联", DisplayLabel = "沉痛悼念", PhraseText = "沉痛悼念", MeaningHint = "葬礼·追悼哀思" },
                        new RibbonPhrasePreset { Category = "哀悼·挽联", DisplayLabel = "千古流芳", PhraseText = "千古流芳", MeaningHint = "敬献花圈挽联" },
                        new RibbonPhrasePreset { Category = "哀悼·挽联", DisplayLabel = "永垂不朽", PhraseText = "永垂不朽", MeaningHint = "追思缅怀" }
                    };
                }
                if (lang.StartsWith("de"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Eröffnung", DisplayLabel = "Herzlichen Glückwunsch zur Eröffnung", PhraseText = "Herzlichen Glückwunsch zur Eröffnung", MeaningHint = "Neueröffnung & Geschäftsstart" },
                        new RibbonPhrasePreset { Category = "Eröffnung", DisplayLabel = "Viel Erfolg und gutes Gelingen", PhraseText = "Viel Erfolg und gutes Gelingen", MeaningHint = "Erfolg für die Zukunft" },
                        new RibbonPhrasePreset { Category = "Feier", DisplayLabel = "Alles Gute zur Hochzeit", PhraseText = "Alles Gute zur Hochzeit", MeaningHint = "Hochzeitsglückwünsche" },
                        new RibbonPhrasePreset { Category = "Feier", DisplayLabel = "Herzlichen Glückwunsch", PhraseText = "Herzlichen Glückwunsch", MeaningHint = "Allgemeine Glückwünsche" },
                        new RibbonPhrasePreset { Category = "Trauer", DisplayLabel = "In tiefer Trauer", PhraseText = "In tiefer Trauer", MeaningHint = "Trauerkranz / Beileid" },
                        new RibbonPhrasePreset { Category = "Trauer", DisplayLabel = "In stillem Gedenken", PhraseText = "In stillem Gedenken", MeaningHint = "Gedenken & Anteilnahme" },
                        new RibbonPhrasePreset { Category = "Trauer", DisplayLabel = "Ruhe in Frieden", PhraseText = "Ruhe in Frieden", MeaningHint = "Letzter Gruß" }
                    };
                }
                if (lang.StartsWith("es"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Apertura", DisplayLabel = "Felicidades por su Inauguración", PhraseText = "Felicidades por su Inauguración", MeaningHint = "Apertura de negocio" },
                        new RibbonPhrasePreset { Category = "Apertura", DisplayLabel = "Éxito y Prosperidad", PhraseText = "Éxito y Prosperidad", MeaningHint = "Buenos deseos empresariales" },
                        new RibbonPhrasePreset { Category = "Celebración", DisplayLabel = "Felicidades en su Boda", PhraseText = "Felicidades en su Boda", MeaningHint = "Celebración de matrimonio" },
                        new RibbonPhrasePreset { Category = "Celebración", DisplayLabel = "Muchas Felicidades", PhraseText = "Muchas Felicidades", MeaningHint = "Felicitación general" },
                        new RibbonPhrasePreset { Category = "Condolencias", DisplayLabel = "Con Nuestro Más Sentido Pésame", PhraseText = "Con Nuestro Más Sentido Pésame", MeaningHint = "Corona fúnebre" },
                        new RibbonPhrasePreset { Category = "Condolencias", DisplayLabel = "En Memoria y Gratitud", PhraseText = "En Memoria y Gratitud", MeaningHint = "Homenaje póstumo" },
                        new RibbonPhrasePreset { Category = "Condolencias", DisplayLabel = "Descanse en Paz", PhraseText = "Descanse en Paz", MeaningHint = "Condolencias" }
                    };
                }
                if (lang.StartsWith("fr"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Ouverture", DisplayLabel = "Félicitations pour votre Ouverture", PhraseText = "Félicitations pour votre Ouverture", MeaningHint = "Inauguration d'entreprise" },
                        new RibbonPhrasePreset { Category = "Ouverture", DisplayLabel = "Tous nos Vœux de Succès", PhraseText = "Tous nos Vœux de Succès", MeaningHint = "Réussite et prospérité" },
                        new RibbonPhrasePreset { Category = "Célébration", DisplayLabel = "Tous nos Vœux de Bonheur", PhraseText = "Tous nos Vœux de Bonheur", MeaningHint = "Mariage et fête" },
                        new RibbonPhrasePreset { Category = "Deuil", DisplayLabel = "Sincères Condoléances", PhraseText = "Sincères Condoléances", MeaningHint = "Gerbe de deuil" },
                        new RibbonPhrasePreset { Category = "Deuil", DisplayLabel = "À la Mémoire de", PhraseText = "À la Mémoire de", MeaningHint = "Souvenir et hommage" },
                        new RibbonPhrasePreset { Category = "Deuil", DisplayLabel = "Repose en Paix", PhraseText = "Repose en Paix", MeaningHint = "Dernier hommage" }
                    };
                }
                if (lang.StartsWith("id"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Pembukaan", DisplayLabel = "Selamat & Sukses Atas Pembukaan", PhraseText = "Selamat & Sukses Atas Pembukaan", MeaningHint = "Ucapan pembukaan usaha" },
                        new RibbonPhrasePreset { Category = "Pernikahan", DisplayLabel = "Selamat Menempuh Hidup Baru", PhraseText = "Selamat Menempuh Hidup Baru", MeaningHint = "Ucapan pernikahan" },
                        new RibbonPhrasePreset { Category = "Duka Cita", DisplayLabel = "Turut Berduka Cita", PhraseText = "Turut Berduka Cita", MeaningHint = "Karangan bunga duka" },
                        new RibbonPhrasePreset { Category = "Duka Cita", DisplayLabel = "Semoga Tenang di Sisi-Nya", PhraseText = "Semoga Tenang di Sisi-Nya", MeaningHint = "Belasungkawa" }
                    };
                }
                if (lang.StartsWith("pt"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Inauguração", DisplayLabel = "Parabéns pela Inauguração", PhraseText = "Parabéns pela Inauguração", MeaningHint = "Abertura de empresa" },
                        new RibbonPhrasePreset { Category = "Inauguração", DisplayLabel = "Sucesso e Prosperidade", PhraseText = "Sucesso e Prosperidade", MeaningHint = "Votos de sucesso" },
                        new RibbonPhrasePreset { Category = "Casamento", DisplayLabel = "Felicidades aos Noivos", PhraseText = "Felicidades aos Noivos", MeaningHint = "Casamento" },
                        new RibbonPhrasePreset { Category = "Condolências", DisplayLabel = "Com Profundo Pesar", PhraseText = "Com Profundo Pesar", MeaningHint = "Coroa de flores" },
                        new RibbonPhrasePreset { Category = "Condolências", DisplayLabel = "Descanse em Paz", PhraseText = "Descanse em Paz", MeaningHint = "Condolências" }
                    };
                }
                if (lang.StartsWith("ru"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Открытие", DisplayLabel = "Поздравляем с открытием!", PhraseText = "Поздравляем с открытием!", MeaningHint = "Открытие бизнеса" },
                        new RibbonPhrasePreset { Category = "Поздравление", DisplayLabel = "Успехов и процветания", PhraseText = "Успехов и процветания", MeaningHint = "Пожелание успеха" },
                        new RibbonPhrasePreset { Category = "Свадьба", DisplayLabel = "С Днём Свадьбы!", PhraseText = "С Днём Свадьбы!", MeaningHint = "Свадебное поздравление" },
                        new RibbonPhrasePreset { Category = "Скорбь", DisplayLabel = "С глубоким прискорбием", PhraseText = "С глубоким прискорбием", MeaningHint = "Траурный венок" },
                        new RibbonPhrasePreset { Category = "Скорбь", DisplayLabel = "Светлая память", PhraseText = "Светлая память", MeaningHint = "Память и соболезнования" }
                    };
                }
                if (lang.StartsWith("vi"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Khai trương", DisplayLabel = "Chúc Mừng Khai Trương Hồng Phát", PhraseText = "Chúc Mừng Khai Trương Hồng Phát", MeaningHint = "Chúc mừng khai trương" },
                        new RibbonPhrasePreset { Category = "Thành công", DisplayLabel = "Mã Đáo Thành Công", PhraseText = "Mã Đáo Thành Công", MeaningHint = "Chúc thành công, phát đạt" },
                        new RibbonPhrasePreset { Category = "Hỷ sự", DisplayLabel = "Trăm Năm Hạnh Phúc", PhraseText = "Trăm Năm Hạnh Phúc", MeaningHint = "Chúc mừng đám cưới" },
                        new RibbonPhrasePreset { Category = "Chia buồn", DisplayLabel = "Thành Kính Phân Ưu", PhraseText = "Thành Kính Phân Ưu", MeaningHint = "Vòng hoa tang lễ" },
                        new RibbonPhrasePreset { Category = "Chia buồn", DisplayLabel = "Vô Cùng Thương Tiếc", PhraseText = "Vô Cùng Thương Tiếc", MeaningHint = "Kính viếng" }
                    };
                }
                if (!lang.StartsWith("ko"))
                {
                    return new List<RibbonPhrasePreset>
                    {
                        new RibbonPhrasePreset { Category = "Grand Opening", DisplayLabel = "Congratulations on Your Grand Opening", PhraseText = "Congratulations on Your Grand Opening", MeaningHint = "New store / business opening" },
                        new RibbonPhrasePreset { Category = "Grand Opening", DisplayLabel = "Wishing You Success & Prosperity", PhraseText = "Wishing You Success & Prosperity", MeaningHint = "Business growth & prosperity" },
                        new RibbonPhrasePreset { Category = "Celebration", DisplayLabel = "Congratulations on Your Wedding", PhraseText = "Congratulations on Your Wedding", MeaningHint = "Wedding celebration" },
                        new RibbonPhrasePreset { Category = "Celebration", DisplayLabel = "Warmest Congratulations", PhraseText = "Warmest Congratulations", MeaningHint = "Promotion / milestone celebration" },
                        new RibbonPhrasePreset { Category = "Sympathy", DisplayLabel = "With Deepest Sympathy", PhraseText = "With Deepest Sympathy", MeaningHint = "Funeral / condolence wreath" },
                        new RibbonPhrasePreset { Category = "Sympathy", DisplayLabel = "In Loving Memory", PhraseText = "In Loving Memory", MeaningHint = "Memorial tribute" },
                        new RibbonPhrasePreset { Category = "Sympathy", DisplayLabel = "Rest in Peace", PhraseText = "Rest in Peace", MeaningHint = "Condolence message" }
                    };
                }

                return new List<RibbonPhrasePreset>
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
        }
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
        public double? LeftTopMarginMm { get; set; }
        public double? RightTopMarginMm { get; set; }
        public double BottomMarginMm { get; set; } = 100.0;
        public double SideMarginMm { get; set; } = 2.5;

        public double GetEffectiveTopMargin(bool isRight)
        {
            double? v = isRight ? RightTopMarginMm : LeftTopMarginMm;
            return v.HasValue ? Math.Max(0, v.Value) : Math.Max(0, TopMarginMm);
        }

        public string RightPhrase { get; set; } = BarcodePrint.Services.LocalizationService.Instance["RibbonDefaultRightPhrase"];
        public string LeftSenderMain { get; set; } = BarcodePrint.Services.LocalizationService.Instance["RibbonDefaultSender"];
        public string LeftSenderSub { get; set; } = "";
        public bool UseTwoColumnSender { get; set; } = false;

        public string FontFamilyName { get; set; } = BarcodePrint.Services.LocalizationService.Instance.DefaultRibbonFontName;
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
