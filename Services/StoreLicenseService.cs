using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Argon;
using BarcodePrint.Model;
using BarcodePrint.Model.Addons;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Services.Store;

namespace BarcodePrint.Services
{
    /// <summary>
    /// 빌드별 애드온(바코드 분할기·화환 리본·원클릭 터치 패드) 노출 및 테스트 제한 해제 스위치
    /// </summary>
    public static class AppFeatureFlags
    {
        public const bool EnableAddonStudios = false;

        /// <summary>
        /// 테스트 기간 동안 애드온 체험 기간 만료 및 일일 횟수 제한을 해제합니다.
        /// Microsoft Store 정식 배포 시 false로 전환하세요.
        /// </summary>
        public const bool BypassAddonLicenseForTesting = false;
    }

    /// <summary>
    /// Microsoft Store(MSIX) 단품 인앱 결제(IAP) + 모듈별 7일(일 3회 티켓) 무료 체험 관리 서비스.
    /// DPAPI 암호화 로컬 파일과 Windows 레지스트리에 이중 저장하며 시간 역행 조작을 방어합니다.
    /// </summary>
    public sealed class StoreLicenseService : IStoreLicenseService
    {
        private static readonly Lazy<StoreLicenseService> _lazy = new Lazy<StoreLicenseService>(() => new StoreLicenseService());
        public static StoreLicenseService Instance => _lazy.Value;

        public event EventHandler<AddonModuleType> LicenseChanged;

        private const string REGISTRY_SUBKEY = @"Software\Endream\LabelMaster\AddonsVault";
        private const string REGISTRY_VALUE_NAME = "VaultData";
        private static readonly byte[] DPAPI_ENTROPY = Encoding.UTF8.GetBytes("LabelMaster_v2_Endream_IAP_Salt_2026");

        private readonly object _syncRoot = new object();
        private VaultStore _vault;
        private readonly Dictionary<AddonModuleType, string> _storePrices = new Dictionary<AddonModuleType, string>();
        private readonly HashSet<AddonModuleType> _storeAvailableModules = new HashSet<AddonModuleType>();
        private LicenseSimulationMode _simulationMode = LicenseSimulationMode.None;

        private static string VaultFilePath => Path.Combine(AppDataPathHelper.WritableInfoDirectory, "addon_vault.dat");

        private class ModuleVaultRecord
        {
            public bool IsPurchased { get; set; }
            public DateTime? FirstStartedUtc { get; set; }
            public DateTime? LastSeenUtc { get; set; }
            public string LastTicketDateLocal { get; set; } = "";
            public int UsedTicketsToday { get; set; }
            public bool ClockTamperFlag { get; set; }
        }

        private class VaultStore
        {
            public Dictionary<string, ModuleVaultRecord> Modules { get; set; } = new Dictionary<string, ModuleVaultRecord>();
        }

        [ComImport]
        [Guid("3E68D4BD-7135-4D10-8018-9FB6D9F33FA1")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IInitializeWithWindow
        {
            void Initialize(IntPtr hwnd);
        }

        private StoreLicenseService()
        {
            LoadVault();
        }

        public bool IsRunningAsMsixPackage
        {
            get
            {
                try
                {
                    var pkg = Package.Current;
                    return pkg != null && !string.IsNullOrEmpty(pkg.Id?.FamilyName);
                }
                catch
                {
                    return false;
                }
            }
        }

        public LicenseSimulationMode SimulationMode
        {
            get => _simulationMode;
            set
            {
                if (_simulationMode != value)
                {
                    _simulationMode = value;
                    foreach (AddonModuleType m in Enum.GetValues(typeof(AddonModuleType)))
                    {
                        LicenseChanged?.Invoke(this, m);
                    }
                }
            }
        }

        public AddonLicenseState GetModuleState(AddonModuleType module)
        {
            lock (_syncRoot)
            {
                return BuildStateLocked(module, startTrialIfNew: false);
            }
        }

        public AddonLicenseState EnterModuleAndStartTrialIfNeeded(AddonModuleType module)
        {
            lock (_syncRoot)
            {
                var state = BuildStateLocked(module, startTrialIfNew: true);
                LicenseChanged?.Invoke(this, module);
                return state;
            }
        }

        public bool TryConsumeTicket(AddonModuleType module, out AddonLicenseState updatedState)
        {
            lock (_syncRoot)
            {
                if (_simulationMode == LicenseSimulationMode.ForcePurchased ||
                    (AppFeatureFlags.BypassAddonLicenseForTesting && _simulationMode == LicenseSimulationMode.None))
                {
                    updatedState = BuildStateLocked(module, startTrialIfNew: true);
                    return true;
                }
                if (_simulationMode == LicenseSimulationMode.ForceDailyExhausted ||
                    _simulationMode == LicenseSimulationMode.ForceTrialExpired)
                {
                    updatedState = BuildStateLocked(module, startTrialIfNew: true);
                    return false;
                }

                var rec = GetOrCreateRecordLocked(module);
                if (rec.IsPurchased)
                {
                    updatedState = BuildStateLocked(module, startTrialIfNew: true);
                    return true;
                }

                var state = BuildStateLocked(module, startTrialIfNew: true);
                if (state.Status == AddonLicenseStatus.TrialActive && state.RemainingTicketsToday > 0)
                {
                    string todayKey = DateTime.Now.ToString("yyyy-MM-dd");
                    if (rec.LastTicketDateLocal != todayKey)
                    {
                        rec.LastTicketDateLocal = todayKey;
                        rec.UsedTicketsToday = 0;
                    }
                    rec.UsedTicketsToday += 1;
                    rec.LastSeenUtc = DateTime.UtcNow;
                    SaveVaultLocked();

                    updatedState = BuildStateLocked(module, startTrialIfNew: false);
                    LicenseChanged?.Invoke(this, module);
                    return true;
                }

                updatedState = state;
                return false;
            }
        }

        private AddonLicenseState BuildStateLocked(AddonModuleType module, bool startTrialIfNew)
        {
            var meta = AddonModuleMetadata.Get(module);
            string priceText = _storePrices.TryGetValue(module, out string p) && !string.IsNullOrEmpty(p)
                ? p
                : meta.DefaultPriceText;
            bool storeAvailable = _storeAvailableModules.Contains(module);

            // QA / 테스트 시뮬레이션 오버라이드 처리
            if (_simulationMode != LicenseSimulationMode.None)
            {
                return BuildSimulatedState(module, _simulationMode, priceText, storeAvailable);
            }

            // 테스트 기간 중 만료/횟수 제한 해제
            if (AppFeatureFlags.BypassAddonLicenseForTesting)
            {
                return BuildSimulatedState(module, LicenseSimulationMode.ForcePurchased, priceText, storeAvailable);
            }

            var rec = GetOrCreateRecordLocked(module);
            DateTime nowUtc = DateTime.UtcNow;
            DateTime nowLocal = DateTime.Now;
            bool dirty = false;

            if (rec.IsPurchased)
            {
                return new AddonLicenseState
                {
                    ModuleType = module,
                    Status = AddonLicenseStatus.Purchased,
                    IsPurchased = true,
                    HasTrialStarted = true,
                    FirstStartedUtc = rec.FirstStartedUtc,
                    TrialEndsUtc = null,
                    RemainingTrialDays = 0,
                    UsedTicketsToday = 0,
                    RemainingTicketsToday = AddonLicenseState.DAILY_FREE_TICKETS,
                    StoreDisplayPrice = priceText,
                    IsStoreProductAvailable = storeAvailable
                };
            }

            // 최초 진입 시 7일 무료 체험 시작
            if (startTrialIfNew && !rec.FirstStartedUtc.HasValue)
            {
                rec.FirstStartedUtc = nowUtc;
                rec.LastSeenUtc = nowUtc;
                rec.LastTicketDateLocal = nowLocal.ToString("yyyy-MM-dd");
                rec.UsedTicketsToday = 0;
                dirty = true;
            }

            // 시간 역행 조작 감지 (저장된 LastSeenUtc 보다 2시간 이상 과거인 경우)
            if (rec.LastSeenUtc.HasValue && nowUtc < rec.LastSeenUtc.Value.AddHours(-2))
            {
                rec.ClockTamperFlag = true;
                dirty = true;
            }
            else if (rec.FirstStartedUtc.HasValue && (!rec.LastSeenUtc.HasValue || nowUtc > rec.LastSeenUtc.Value))
            {
                rec.LastSeenUtc = nowUtc;
                dirty = true;
            }

            if (rec.ClockTamperFlag)
            {
                if (dirty) SaveVaultLocked();
                return new AddonLicenseState
                {
                    ModuleType = module,
                    Status = AddonLicenseStatus.ClockTampered,
                    IsPurchased = false,
                    HasTrialStarted = rec.FirstStartedUtc.HasValue,
                    FirstStartedUtc = rec.FirstStartedUtc,
                    TrialEndsUtc = rec.FirstStartedUtc?.AddDays(AddonLicenseState.TRIAL_DURATION_DAYS),
                    RemainingTrialDays = 0,
                    UsedTicketsToday = AddonLicenseState.DAILY_FREE_TICKETS,
                    RemainingTicketsToday = 0,
                    StoreDisplayPrice = priceText,
                    IsStoreProductAvailable = storeAvailable
                };
            }

            // 아직 한 번도 실행하지 않은 초기 상태
            if (!rec.FirstStartedUtc.HasValue)
            {
                if (dirty) SaveVaultLocked();
                return new AddonLicenseState
                {
                    ModuleType = module,
                    Status = AddonLicenseStatus.TrialActive,
                    IsPurchased = false,
                    HasTrialStarted = false,
                    FirstStartedUtc = null,
                    TrialEndsUtc = null,
                    RemainingTrialDays = AddonLicenseState.TRIAL_DURATION_DAYS,
                    UsedTicketsToday = 0,
                    RemainingTicketsToday = AddonLicenseState.DAILY_FREE_TICKETS,
                    StoreDisplayPrice = priceText,
                    IsStoreProductAvailable = storeAvailable
                };
            }

            DateTime endsUtc = rec.FirstStartedUtc.Value.AddDays(AddonLicenseState.TRIAL_DURATION_DAYS);
            TimeSpan remainingSpan = endsUtc - nowUtc;

            if (remainingSpan <= TimeSpan.Zero)
            {
                if (dirty) SaveVaultLocked();
                return new AddonLicenseState
                {
                    ModuleType = module,
                    Status = AddonLicenseStatus.TrialExpired,
                    IsPurchased = false,
                    HasTrialStarted = true,
                    FirstStartedUtc = rec.FirstStartedUtc,
                    TrialEndsUtc = endsUtc,
                    RemainingTrialDays = 0,
                    UsedTicketsToday = AddonLicenseState.DAILY_FREE_TICKETS,
                    RemainingTicketsToday = 0,
                    StoreDisplayPrice = priceText,
                    IsStoreProductAvailable = storeAvailable
                };
            }

            // 날짜가 바뀌면 일일 티켓 3회 자동 리셋
            string todayLocal = nowLocal.ToString("yyyy-MM-dd");
            if (!string.Equals(rec.LastTicketDateLocal, todayLocal, StringComparison.Ordinal))
            {
                rec.LastTicketDateLocal = todayLocal;
                rec.UsedTicketsToday = 0;
                dirty = true;
            }

            if (dirty) SaveVaultLocked();

            int remDays = Math.Max(1, Math.Min(AddonLicenseState.TRIAL_DURATION_DAYS, (int)Math.Ceiling(remainingSpan.TotalDays)));
            int remTickets = Math.Max(0, AddonLicenseState.DAILY_FREE_TICKETS - rec.UsedTicketsToday);

            return new AddonLicenseState
            {
                ModuleType = module,
                Status = remTickets > 0 ? AddonLicenseStatus.TrialActive : AddonLicenseStatus.DailyTicketExhausted,
                IsPurchased = false,
                HasTrialStarted = true,
                FirstStartedUtc = rec.FirstStartedUtc,
                TrialEndsUtc = endsUtc,
                RemainingTrialDays = remDays,
                UsedTicketsToday = rec.UsedTicketsToday,
                RemainingTicketsToday = remTickets,
                StoreDisplayPrice = priceText,
                IsStoreProductAvailable = storeAvailable
            };
        }

        private AddonLicenseState BuildSimulatedState(AddonModuleType module, LicenseSimulationMode mode, string priceText, bool storeAvailable)
        {
            switch (mode)
            {
                case LicenseSimulationMode.ForcePurchased:
                    return new AddonLicenseState
                    {
                        ModuleType = module,
                        Status = AddonLicenseStatus.Purchased,
                        IsPurchased = true,
                        HasTrialStarted = true,
                        RemainingTicketsToday = 3,
                        StoreDisplayPrice = priceText,
                        IsStoreProductAvailable = storeAvailable
                    };
                case LicenseSimulationMode.ForceDailyExhausted:
                    return new AddonLicenseState
                    {
                        ModuleType = module,
                        Status = AddonLicenseStatus.DailyTicketExhausted,
                        IsPurchased = false,
                        HasTrialStarted = true,
                        FirstStartedUtc = DateTime.UtcNow.AddDays(-2),
                        TrialEndsUtc = DateTime.UtcNow.AddDays(5),
                        RemainingTrialDays = 5,
                        UsedTicketsToday = 3,
                        RemainingTicketsToday = 0,
                        StoreDisplayPrice = priceText,
                        IsStoreProductAvailable = storeAvailable
                    };
                case LicenseSimulationMode.ForceTrialExpired:
                    return new AddonLicenseState
                    {
                        ModuleType = module,
                        Status = AddonLicenseStatus.TrialExpired,
                        IsPurchased = false,
                        HasTrialStarted = true,
                        FirstStartedUtc = DateTime.UtcNow.AddDays(-8),
                        TrialEndsUtc = DateTime.UtcNow.AddDays(-1),
                        RemainingTrialDays = 0,
                        UsedTicketsToday = 3,
                        RemainingTicketsToday = 0,
                        StoreDisplayPrice = priceText,
                        IsStoreProductAvailable = storeAvailable
                    };
                case LicenseSimulationMode.ForceTrialActive:
                default:
                    return new AddonLicenseState
                    {
                        ModuleType = module,
                        Status = AddonLicenseStatus.TrialActive,
                        IsPurchased = false,
                        HasTrialStarted = true,
                        FirstStartedUtc = DateTime.UtcNow,
                        TrialEndsUtc = DateTime.UtcNow.AddDays(7),
                        RemainingTrialDays = 7,
                        UsedTicketsToday = 0,
                        RemainingTicketsToday = 3,
                        StoreDisplayPrice = priceText,
                        IsStoreProductAvailable = storeAvailable
                    };
            }
        }

        public async Task RefreshStoreProductsAsync()
        {
            if (!IsRunningAsMsixPackage) return;

            try
            {
                var context = StoreContext.GetDefault();
                var appLicense = await context.GetAppLicenseAsync();

                lock (_syncRoot)
                {
                    if (appLicense?.AddOnLicenses != null)
                    {
                        foreach (AddonModuleType m in Enum.GetValues(typeof(AddonModuleType)))
                        {
                            var meta = AddonModuleMetadata.Get(m);
                            bool owned = appLicense.AddOnLicenses.Values.Any(l =>
                                l.IsActive &&
                                (string.Equals(l.InAppOfferToken, meta.StoreAddonKey, StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(l.SkuStoreId, meta.StoreProductId, StringComparison.OrdinalIgnoreCase)));

                            if (owned)
                            {
                                var rec = GetOrCreateRecordLocked(m);
                                rec.IsPurchased = true;
                            }
                        }
                        SaveVaultLocked();
                    }
                }

                var productKinds = new[] { "Durable" };
                var queryResult = await context.GetAssociatedStoreProductsAsync(productKinds);
                if (queryResult?.ExtendedError == null && queryResult?.Products != null)
                {
                    lock (_syncRoot)
                    {
                        foreach (var kv in queryResult.Products)
                        {
                            var prod = kv.Value;
                            foreach (AddonModuleType m in Enum.GetValues(typeof(AddonModuleType)))
                            {
                                var meta = AddonModuleMetadata.Get(m);
                                if (string.Equals(prod.InAppOfferToken, meta.StoreAddonKey, StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(prod.StoreId, meta.StoreProductId, StringComparison.OrdinalIgnoreCase))
                                {
                                    _storeAvailableModules.Add(m);
                                    if (prod.Price != null && !string.IsNullOrEmpty(prod.Price.FormattedPrice))
                                    {
                                        _storePrices[m] = $"{prod.Price.FormattedPrice} (영구 소장)";
                                    }
                                    if (prod.IsInUserCollection)
                                    {
                                        GetOrCreateRecordLocked(m).IsPurchased = true;
                                    }
                                }
                            }
                        }
                        SaveVaultLocked();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StoreLicenseService] RefreshStoreProductsAsync Warning: {ex.Message}");
            }
        }

        public async Task<(bool Success, string Message)> PurchaseAddonAsync(AddonModuleType module, Window ownerWindow)
        {
            var meta = AddonModuleMetadata.Get(module);

            if (!IsRunningAsMsixPackage)
            {
                return (false, "현재 일반(비패키징) 실행 환경입니다.\nMicrosoft Store(MSIX) 패키지로 실행하거나, 상단 [QA 테스트 모드]에서 구매 시뮬레이션을 테스트할 수 있습니다.");
            }

            try
            {
                var context = StoreContext.GetDefault();
                if (ownerWindow != null)
                {
                    IntPtr hwnd = new WindowInteropHelper(ownerWindow).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        ((IInitializeWithWindow)(object)context).Initialize(hwnd);
                    }
                }

                // StoreId 또는 InAppOfferToken으로 매칭된 실제 StoreId 찾기
                string targetStoreId = meta.StoreProductId;
                var queryResult = await context.GetAssociatedStoreProductsAsync(new[] { "Durable" });
                if (queryResult?.Products != null)
                {
                    var matched = queryResult.Products.Values.FirstOrDefault(p =>
                        string.Equals(p.InAppOfferToken, meta.StoreAddonKey, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(p.StoreId, meta.StoreProductId, StringComparison.OrdinalIgnoreCase));
                    if (matched != null)
                    {
                        targetStoreId = matched.StoreId;
                    }
                }

                var result = await context.RequestPurchaseAsync(targetStoreId);
                switch (result.Status)
                {
                    case StorePurchaseStatus.Succeeded:
                    case StorePurchaseStatus.AlreadyPurchased:
                        lock (_syncRoot)
                        {
                            var rec = GetOrCreateRecordLocked(module);
                            rec.IsPurchased = true;
                            SaveVaultLocked();
                        }
                        LicenseChanged?.Invoke(this, module);
                        return (true, $"'{meta.Title}' 영구 라이선스가 정상적으로 활성화되었습니다.");

                    case StorePurchaseStatus.NotPurchased:
                        return (false, "결제가 취소되었습니다.");

                    case StorePurchaseStatus.NetworkError:
                        return (false, "네트워크 오류로 Microsoft Store 결제에 실패했습니다. 인터넷 연결을 확인해 주세요.");

                    case StorePurchaseStatus.ServerError:
                    default:
                        return (false, $"Microsoft Store 결제 서버 오류 ({result.ExtendedError?.Message ?? result.Status.ToString()})");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StoreLicenseService] PurchaseAddonAsync Error: {ex.Message}");
                return (false, $"결제 처리 중 오류가 발생했습니다: {ex.Message}");
            }
        }

        public async Task<(bool Success, string Message)> RestorePurchasesAsync()
        {
            if (!IsRunningAsMsixPackage)
            {
                return (false, "Microsoft Store(MSIX) 설치 환경에서만 스토어 계정 구매 내역을 복원할 수 있습니다.");
            }

            await RefreshStoreProductsAsync();
            foreach (AddonModuleType m in Enum.GetValues(typeof(AddonModuleType)))
            {
                LicenseChanged?.Invoke(this, m);
            }
            return (true, "Microsoft Store 계정의 구매 내역을 동기화했습니다.");
        }

        public void ResetTrialForTesting(AddonModuleType? module = null)
        {
            lock (_syncRoot)
            {
                _simulationMode = LicenseSimulationMode.None;
                if (module.HasValue)
                {
                    _vault.Modules.Remove(module.Value.ToString());
                }
                else
                {
                    _vault.Modules.Clear();
                }
                SaveVaultLocked();
            }

            foreach (AddonModuleType m in Enum.GetValues(typeof(AddonModuleType)))
            {
                if (!module.HasValue || module.Value == m)
                {
                    LicenseChanged?.Invoke(this, m);
                }
            }
        }

        public void SetSimulatedPurchaseForTesting(AddonModuleType module, bool purchased)
        {
            lock (_syncRoot)
            {
                _simulationMode = LicenseSimulationMode.None;
                var rec = GetOrCreateRecordLocked(module);
                rec.IsPurchased = purchased;
                SaveVaultLocked();
            }
            LicenseChanged?.Invoke(this, module);
        }

        private ModuleVaultRecord GetOrCreateRecordLocked(AddonModuleType module)
        {
            string key = module.ToString();
            if (!_vault.Modules.TryGetValue(key, out var rec) || rec == null)
            {
                rec = new ModuleVaultRecord();
                _vault.Modules[key] = rec;
            }
            return rec;
        }

        private void LoadVault()
        {
            lock (_syncRoot)
            {
                _vault = TryLoadEncryptedFromFile() ?? TryLoadEncryptedFromRegistry() ?? new VaultStore();
            }
        }

        private void SaveVaultLocked()
        {
            try
            {
                string json = JsonConvert.SerializeObject(_vault);
                byte[] plain = Encoding.UTF8.GetBytes(json);
                byte[] cipher = ProtectedData.Protect(plain, DPAPI_ENTROPY, DataProtectionScope.CurrentUser);

                string dir = Path.GetDirectoryName(VaultFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllBytes(VaultFilePath, cipher);

                string base64 = Convert.ToBase64String(cipher);
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_SUBKEY))
                {
                    key?.SetValue(REGISTRY_VALUE_NAME, base64, RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StoreLicenseService] SaveVault Error: {ex.Message}");
            }
        }

        private VaultStore TryLoadEncryptedFromFile()
        {
            try
            {
                if (!File.Exists(VaultFilePath)) return null;
                byte[] cipher = File.ReadAllBytes(VaultFilePath);
                byte[] plain = ProtectedData.Unprotect(cipher, DPAPI_ENTROPY, DataProtectionScope.CurrentUser);
                string json = Encoding.UTF8.GetString(plain);
                return JsonConvert.DeserializeObject<VaultStore>(json);
            }
            catch
            {
                return null;
            }
        }

        private VaultStore TryLoadEncryptedFromRegistry()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_SUBKEY))
                {
                    string base64 = key?.GetValue(REGISTRY_VALUE_NAME) as string;
                    if (string.IsNullOrEmpty(base64)) return null;
                    byte[] cipher = Convert.FromBase64String(base64);
                    byte[] plain = ProtectedData.Unprotect(cipher, DPAPI_ENTROPY, DataProtectionScope.CurrentUser);
                    string json = Encoding.UTF8.GetString(plain);
                    return JsonConvert.DeserializeObject<VaultStore>(json);
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
