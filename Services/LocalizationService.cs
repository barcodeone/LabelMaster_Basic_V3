using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Threading;

namespace BarcodePrint.Services
{
    /// <summary>
    /// 5개국어(한국어/영어/일본어/중국어/스페인어) 런타임 다국어 리소스 서비스.
    /// XAML에서 {Binding [Key], Source={x:Static svc:LocalizationService.Instance}} 형태로 실시간 바인딩 가능.
    /// </summary>
    public class LocalizationService : INotifyPropertyChanged
    {
        private static readonly Lazy<LocalizationService> _instance =
            new Lazy<LocalizationService>(() => new LocalizationService());

        public static LocalizationService Instance => _instance.Value;

        private readonly ResourceManager _resourceManager;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ResourceManager> _embeddedLangManagers =
            new System.Collections.Concurrent.ConcurrentDictionary<string, ResourceManager>(StringComparer.OrdinalIgnoreCase);
        private CultureInfo _currentCulture;
        private static bool _satelliteResolverRegistered;

        public event PropertyChangedEventHandler PropertyChanged;

        private LocalizationService()
        {
            RegisterLangFolderResolver();
            _resourceManager = new ResourceManager("BarcodePrint.Localization.Strings", typeof(LocalizationService).Assembly);
            _currentCulture = new CultureInfo("ko");
        }

        private ResourceManager GetEmbeddedLangResourceManager(string langCode)
        {
            if (string.IsNullOrWhiteSpace(langCode)) return null;
            return _embeddedLangManagers.GetOrAdd(langCode, code =>
            {
                string baseName = $"BarcodePrint.Localization.Strings_{code}";
                string resName = baseName + ".resources";
                var asm = typeof(LocalizationService).Assembly;
                if (asm.GetManifestResourceInfo(resName) != null)
                {
                    return new ResourceManager(baseName, asm);
                }
                return null;
            });
        }

        private static void RegisterLangFolderResolver()
        {
            if (_satelliteResolverRegistered) return;
            _satelliteResolverRegistered = true;

            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                try
                {
                    if (string.IsNullOrEmpty(args?.Name)) return null;
                    string expectedName = typeof(LocalizationService).Assembly.GetName().Name + ".resources";
                    var reqName = new AssemblyName(args.Name);
                    if (!string.Equals(reqName.Name, expectedName, StringComparison.OrdinalIgnoreCase))
                        return null;

                    string culture = reqName.CultureName;
                    if (string.IsNullOrEmpty(culture))
                        return null;

                    string asmLoc = typeof(LocalizationService).Assembly.Location;
                    string asmDir = !string.IsNullOrEmpty(asmLoc) ? Path.GetDirectoryName(asmLoc) : null;
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string shortCulture = culture.Contains("-") ? culture.Split('-')[0] : null;
                    string dllName = expectedName + ".dll";

                    var searchDirs = new[] { asmDir, baseDir };
                    foreach (string root in searchDirs)
                    {
                        if (string.IsNullOrEmpty(root)) continue;
                        string candidate = Path.Combine(root, "Lang", culture, dllName);
                        if (File.Exists(candidate))
                            return Assembly.LoadFrom(candidate);

                        if (!string.IsNullOrEmpty(shortCulture))
                        {
                            string fallback = Path.Combine(root, "Lang", shortCulture, dllName);
                            if (File.Exists(fallback))
                                return Assembly.LoadFrom(fallback);
                        }
                    }
                }
                catch { }
                return null;
            };
        }

        public string CurrentLanguageCode { get; private set; } = "ko";

        /// <summary>
        /// 현재 선택된 언어권에 맞는 안전한 기본 UI 폰트 이름 (GDI+ / WinForms / System.Drawing 공용)
        /// </summary>
        public string DefaultUiFontName
        {
            get
            {
                string lang = (CurrentLanguageCode ?? "ko").ToLowerInvariant();
                if (lang == "ko") return ResolveInstalledFont("Malgun Gothic", "맑은 고딕", "Segoe UI", "Arial");
                if (lang == "ja") return ResolveInstalledFont("Yu Gothic UI", "Meiryo", "MS UI Gothic", "Segoe UI", "Arial");
                if (lang == "zh") return ResolveInstalledFont("Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI", "Arial");
                return ResolveInstalledFont("Segoe UI", "Arial", "Tahoma");
            }
        }

        /// <summary>
        /// 현재 선택된 언어권에 맞는 화환 리본용 기본 서체 이름
        /// </summary>
        public string DefaultRibbonFontName
        {
            get
            {
                string lang = (CurrentLanguageCode ?? "ko").ToLowerInvariant();
                if (lang == "ko") return ResolveInstalledFont("궁서", "Gungsuh", "바탕", "Malgun Gothic", "Arial");
                if (lang == "ja") return ResolveInstalledFont("Yu Mincho", "MS Mincho", "Meiryo", "Arial");
                if (lang == "zh") return ResolveInstalledFont("KaiTi", "SimSun", "Microsoft YaHei", "Arial");
                return ResolveInstalledFont("Georgia", "Times New Roman", "Segoe UI", "Arial");
            }
        }

        /// <summary>
        /// WPF XAML 바인딩용 다국어 폰트 폴백 체인
        /// </summary>
        public System.Windows.Media.FontFamily DefaultUiFontFamily
        {
            get
            {
                string lang = (CurrentLanguageCode ?? "ko").ToLowerInvariant();
                if (lang == "ko") return new System.Windows.Media.FontFamily("Malgun Gothic, Segoe UI, Arial");
                if (lang == "ja") return new System.Windows.Media.FontFamily("Yu Gothic UI, Meiryo, Segoe UI, Arial");
                if (lang == "zh") return new System.Windows.Media.FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI, Arial");
                return new System.Windows.Media.FontFamily("Segoe UI, Arial, Malgun Gothic");
            }
        }

        private static string ResolveInstalledFont(params string[] candidates)
        {
            try
            {
                var installed = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var ff in System.Drawing.FontFamily.Families)
                {
                    installed.Add(ff.Name);
                }
                foreach (var c in candidates)
                {
                    if (!string.IsNullOrWhiteSpace(c) && installed.Contains(c))
                        return c;
                }
            }
            catch { }
            return candidates.Length > 0 ? candidates[candidates.Length - 1] : "Arial";
        }

        public string this[string key] => GetString(key);

        public static string T(string key) => Instance.GetString(key);

        public string GetString(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            try
            {
                // 1. 실행파일(EXE) 내부 통합 언어 리소스 우선 조회 (외부 Lang 폴더 불필요)
                var langRm = GetEmbeddedLangResourceManager(CurrentLanguageCode);
                if (langRm != null)
                {
                    string embeddedVal = langRm.GetString(key, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(embeddedVal))
                        return embeddedVal;
                }

                // 2. 기본 리소스 및 위성 어셈블리 폴백
                string val = _resourceManager.GetString(key, _currentCulture);
                return !string.IsNullOrEmpty(val) ? val : key;
            }
            catch
            {
                return key;
            }
        }

        public void SetLanguage(string languageCode)
        {
            string normalized = NormalizeCode(languageCode);
            CurrentLanguageCode = normalized;
            try
            {
                _currentCulture = new CultureInfo(normalized);
                Thread.CurrentThread.CurrentUICulture = _currentCulture;
                CultureInfo.DefaultThreadCurrentUICulture = _currentCulture;
            }
            catch
            {
                _currentCulture = new CultureInfo("ko");
                CurrentLanguageCode = "ko";
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguageCode)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DefaultUiFontName)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DefaultRibbonFontName)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DefaultUiFontFamily)));
        }

        private static string NormalizeCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                string sys = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                if (sys == "en" || sys == "ja" || sys == "zh" || sys == "es" || sys == "ko"
                    || sys == "vi" || sys == "pt" || sys == "id" || sys == "de" || sys == "fr" || sys == "ru")
                    return sys;
                return "ko";
            }
            string lower = code.Trim().ToLowerInvariant();
            if (lower.StartsWith("en")) return "en";
            if (lower.StartsWith("ja")) return "ja";
            if (lower.StartsWith("zh")) return "zh";
            if (lower.StartsWith("es")) return "es";
            if (lower.StartsWith("vi")) return "vi";
            if (lower.StartsWith("pt")) return "pt";
            if (lower.StartsWith("id")) return "id";
            if (lower.StartsWith("de")) return "de";
            if (lower.StartsWith("fr")) return "fr";
            if (lower.StartsWith("ru")) return "ru";
            return "ko";
        }
    }
}
