using System;
using System.ComponentModel;
using System.Globalization;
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
        private CultureInfo _currentCulture;

        public event PropertyChangedEventHandler PropertyChanged;

        private LocalizationService()
        {
            _resourceManager = new ResourceManager("BarcodePrint.Localization.Strings", typeof(LocalizationService).Assembly);
            _currentCulture = new CultureInfo("ko");
        }

        public string CurrentLanguageCode { get; private set; } = "ko";

        public string this[string key] => GetString(key);

        public static string T(string key) => Instance.GetString(key);

        public string GetString(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            try
            {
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
        }

        private static string NormalizeCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                string sys = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                if (sys == "en" || sys == "ja" || sys == "zh" || sys == "es" || sys == "ko")
                    return sys;
                return "ko";
            }
            string lower = code.Trim().ToLowerInvariant();
            if (lower.StartsWith("en")) return "en";
            if (lower.StartsWith("ja")) return "ja";
            if (lower.StartsWith("zh")) return "zh";
            if (lower.StartsWith("es")) return "es";
            return "ko";
        }
    }
}
