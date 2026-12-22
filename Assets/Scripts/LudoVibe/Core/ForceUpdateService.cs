using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LudoVibe
{
    [Serializable]
    public sealed class ForceUpdatePolicy
    {
        public bool Enabled;
        public long MinSupportedVersionCode;
        public string MinSupportedVersionName = string.Empty;
        public string LatestVersionName = string.Empty;
        public string UpdateMessage = string.Empty;
        public string PlayStoreUrl = string.Empty;

        public bool HasAnyVersionFloor =>
            MinSupportedVersionCode > 0L || !string.IsNullOrWhiteSpace(MinSupportedVersionName);

        public static ForceUpdatePolicy FromLiveOps(LiveOpsAppConfig cfg)
        {
            return new ForceUpdatePolicy
            {
                Enabled = cfg.ForceUpdateEnabled,
                MinSupportedVersionCode = Math.Max(0L, cfg.MinSupportedVersionCode),
                MinSupportedVersionName = (cfg.MinSupportedVersionName ?? string.Empty).Trim(),
                LatestVersionName = (cfg.LatestVersionName ?? string.Empty).Trim(),
                UpdateMessage = (cfg.UpdateMessage ?? string.Empty).Trim(),
                PlayStoreUrl = (cfg.PlayStoreUrl ?? string.Empty).Trim()
            };
        }
    }

    public sealed class ForceUpdateEvaluation
    {
        public bool IsUpdateRequired;
        public string Reason = string.Empty;
        public long CurrentVersionCode;
        public long AvailableVersionCode;
        public string CurrentVersionName = string.Empty;
        public string LatestVersionName = string.Empty;
        public string Message = string.Empty;
        public string PlayStoreHttpsUrl = string.Empty;
        public string PlayStoreMarketUrl = string.Empty;
        public bool FromCache;
        public bool FromPlayStore;
    }

    /// <summary>
    /// Evaluates mandatory app updates against BOTH:
    /// 1) Direct Google Play Store availability (via Play In-App Updates API / LudoraPlayUpdateBridge), and
    /// 2) Unity Remote Config studio rules (LiveOps).
    /// Caches active mandatory floors independently to block offline skipping, validates Play Store URLs
    /// strictly against an allowlist, and performs Play Store redirects / clean immediate exit.
    /// </summary>
    public sealed class ForceUpdateService
    {
        public const string DefaultPackageName = "com.emperorsmartsolutions.ludora";
        public const string CachePrefsKey = "ludora_force_update_required_v1";
        public const string PlayStoreCachePrefsKey = "ludora_play_update_floor_v1";
        public const string DefaultMessage =
            "A newer version of LUDORA is available on Google Play. Please update now to continue playing.";

        [Serializable]
        private sealed class CachedPlayStoreFloor
        {
            public long AvailableVersionCode;
            public long DetectedOnVersionCode;
        }

        private static readonly Regex PackageNameRegex =
            new Regex(@"^[a-zA-Z][a-zA-Z0-9_]*(\.[a-zA-Z][a-zA-Z0-9_]*)+$", RegexOptions.Compiled);

        private readonly Func<string> _packageNameProvider;
        private readonly Func<long> _versionCodeProvider;
        private readonly Func<string> _versionNameProvider;
        private readonly Func<string> _cacheReader;
        private readonly Action<string> _cacheWriter;
        private readonly Action _cacheClearer;
        private readonly Func<string> _playCacheReader;
        private readonly Action<string> _playCacheWriter;
        private readonly Action _playCacheClearer;
        private string _isolatedPlayCache = string.Empty;
        private ForceUpdateEvaluation _lastRemoteEval;
        private ForceUpdateEvaluation _lastPlayStoreEval;

        public ForceUpdateEvaluation LastEvaluation { get; private set; }

        public ForceUpdateService(
            Func<string> packageNameProvider = null,
            Func<long> versionCodeProvider = null,
            Func<string> versionNameProvider = null,
            Func<string> cacheReader = null,
            Action<string> cacheWriter = null,
            Action cacheClearer = null,
            Func<string> playStoreCacheReader = null,
            Action<string> playStoreCacheWriter = null,
            Action playStoreCacheClearer = null)
        {
            _packageNameProvider = packageNameProvider ?? GetDefaultPackageName;
            _versionCodeProvider = versionCodeProvider ?? GetCurrentAndroidVersionCode;
            _versionNameProvider = versionNameProvider ?? (() => Application.version ?? string.Empty);

            bool customRemoteCache = cacheReader != null || cacheWriter != null || cacheClearer != null;
            _cacheReader = cacheReader ?? (() => PlayerPrefs.GetString(CachePrefsKey, string.Empty));
            _cacheWriter = cacheWriter ?? (json =>
            {
                PlayerPrefs.SetString(CachePrefsKey, json ?? string.Empty);
                PlayerPrefs.Save();
            });
            _cacheClearer = cacheClearer ?? (() =>
            {
                PlayerPrefs.DeleteKey(CachePrefsKey);
                PlayerPrefs.Save();
            });

            if (playStoreCacheReader != null || playStoreCacheWriter != null || playStoreCacheClearer != null)
            {
                _playCacheReader = playStoreCacheReader ?? (() => _isolatedPlayCache);
                _playCacheWriter = playStoreCacheWriter ?? (j => _isolatedPlayCache = j ?? string.Empty);
                _playCacheClearer = playStoreCacheClearer ?? (() => _isolatedPlayCache = string.Empty);
            }
            else if (customRemoteCache)
            {
                // Keep custom-cache unit tests isolated from host PlayerPrefs.
                _playCacheReader = () => _isolatedPlayCache;
                _playCacheWriter = j => _isolatedPlayCache = j ?? string.Empty;
                _playCacheClearer = () => _isolatedPlayCache = string.Empty;
            }
            else
            {
                _playCacheReader = () => PlayerPrefs.GetString(PlayStoreCachePrefsKey, string.Empty);
                _playCacheWriter = json =>
                {
                    PlayerPrefs.SetString(PlayStoreCachePrefsKey, json ?? string.Empty);
                    PlayerPrefs.Save();
                };
                _playCacheClearer = () =>
                {
                    PlayerPrefs.DeleteKey(PlayStoreCachePrefsKey);
                    PlayerPrefs.Save();
                };
            }
        }

        /// <summary>
        /// Checks both persisted mandatory floors (Remote Config + Play Store detected version) immediately
        /// on launch or while offline. Automatically clears any floor once the player installs a newer build.
        /// </summary>
        public ForceUpdateEvaluation EvaluateCachedOnly()
        {
            _lastRemoteEval = EvaluateCachedRemoteOnly();
            _lastPlayStoreEval = EvaluateCachedPlayStoreOnly();
            LastEvaluation = MergeEvaluations(_lastRemoteEval, _lastPlayStoreEval);
            return LastEvaluation;
        }

        /// <summary>
        /// Evaluates a live check returned by Google Play Store's AppUpdateManager.
        /// - When <paramref name="checkedAuthoritatively"/> is true and <paramref name="updateAvailable"/> is true:
        ///   marks update required and persists the floor so offline relaunches cannot bypass it.
        /// - When <paramref name="checkedAuthoritatively"/> is true and <paramref name="updateAvailable"/> is false:
        ///   clears the Play Store floor (the user is on the latest Play Store release).
        /// - When <paramref name="checkedAuthoritatively"/> is false (offline, sideloaded Dev APK, or Play error):
        ///   preserves any previously cached Play Store floor without creating a false lock.
        /// </summary>
        public ForceUpdateEvaluation EvaluatePlayStoreUpdate(
            bool updateAvailable,
            long availableVersionCode,
            bool checkedAuthoritatively)
        {
            if (!checkedAuthoritatively)
            {
                _lastPlayStoreEval = EvaluateCachedPlayStoreOnly();
            }
            else if (updateAvailable)
            {
                long currentCode = SafeGetVersionCode();
                long requiredCode = availableVersionCode > 0L
                    ? availableVersionCode
                    : (currentCode > 0L ? currentCode + 1L : 0L);

                if (requiredCode > 0L && currentCode > 0L && currentCode >= requiredCode)
                {
                    // Installed app already matches or exceeds the reported Play Store version.
                    SafeClearPlayStoreCache();
                    _lastPlayStoreEval = BuildNotRequiredResult("play_store_up_to_date");
                }
                else
                {
                    SaveCachedPlayStoreFloor(new CachedPlayStoreFloor
                    {
                        AvailableVersionCode = requiredCode,
                        DetectedOnVersionCode = currentCode
                    });
                    _lastPlayStoreEval = BuildPlayStoreRequiredResult(currentCode, requiredCode, fromCache: false);
                }
            }
            else
            {
                SafeClearPlayStoreCache();
                _lastPlayStoreEval = BuildNotRequiredResult("play_store_up_to_date");
            }

            if (_lastRemoteEval == null)
                _lastRemoteEval = EvaluateCachedRemoteOnly();

            LastEvaluation = MergeEvaluations(_lastRemoteEval, _lastPlayStoreEval);
            return LastEvaluation;
        }

        /// <summary>
        /// Evaluates a fetched Remote Config policy and merges it with any active Play Store update detection.
        /// - When <paramref name="fromRemote"/> is true: updates or clears the Remote Config anti-bypass cache.
        /// - When <paramref name="fromRemote"/> is false (offline / fetch error): preserves cached floors.
        /// </summary>
        public ForceUpdateEvaluation EvaluateRemotePolicy(ForceUpdatePolicy policy, bool fromRemote)
        {
            if (!fromRemote || policy == null)
            {
                _lastRemoteEval = EvaluateCachedRemoteOnly();
            }
            else
            {
                ForceUpdateEvaluation remoteEval = EvaluateAgainstPolicy(policy, fromCache: false);
                if (remoteEval.IsUpdateRequired)
                {
                    SaveCachedPolicy(policy);
                }
                else
                {
                    // Authoritative remote config says remote rule is disabled or satisfied -> clear remote cache only.
                    SafeClearCache();
                }
                _lastRemoteEval = remoteEval;
            }

            if (_lastPlayStoreEval == null)
                _lastPlayStoreEval = EvaluateCachedPlayStoreOnly();

            LastEvaluation = MergeEvaluations(_lastRemoteEval, _lastPlayStoreEval);
            return LastEvaluation;
        }

        private ForceUpdateEvaluation EvaluateCachedRemoteOnly()
        {
            ForceUpdatePolicy cached = LoadCachedPolicy();
            if (cached == null || !cached.Enabled || !cached.HasAnyVersionFloor)
            {
                return BuildNotRequiredResult("no_cached_floor");
            }

            ForceUpdateEvaluation eval = EvaluateAgainstPolicy(cached, fromCache: true);
            if (!eval.IsUpdateRequired)
            {
                SafeClearCache();
            }
            return eval;
        }

        private ForceUpdateEvaluation EvaluateCachedPlayStoreOnly()
        {
            CachedPlayStoreFloor cached = LoadCachedPlayStoreFloor();
            if (cached == null)
                return BuildNotRequiredResult("no_play_store_floor");

            long currentCode = SafeGetVersionCode();
            bool stillOutdated = false;
            if (cached.AvailableVersionCode > 0L && currentCode > 0L)
            {
                stillOutdated = currentCode < cached.AvailableVersionCode;
            }
            else if (cached.AvailableVersionCode <= 0L && cached.DetectedOnVersionCode > 0L && currentCode > 0L)
            {
                stillOutdated = currentCode <= cached.DetectedOnVersionCode;
            }

            if (!stillOutdated)
            {
                SafeClearPlayStoreCache();
                return BuildNotRequiredResult("play_store_updated");
            }

            return BuildPlayStoreRequiredResult(currentCode, cached.AvailableVersionCode, fromCache: true);
        }

        private ForceUpdateEvaluation BuildPlayStoreRequiredResult(long currentCode, long availableCode, bool fromCache)
        {
            string pkg = SafePackageName();
            string currentName = SafeGetVersionName();
            ResolvePlayStoreUrls(pkg, null, out string marketUrl, out string httpsUrl);
            string reason = availableCode > 0L
                ? $"play_store_update_available ({currentCode} < {availableCode})"
                : "play_store_update_available";

            return new ForceUpdateEvaluation
            {
                IsUpdateRequired = true,
                Reason = reason,
                CurrentVersionCode = currentCode,
                AvailableVersionCode = availableCode,
                CurrentVersionName = currentName,
                LatestVersionName = string.Empty,
                Message = DefaultMessage,
                PlayStoreHttpsUrl = httpsUrl,
                PlayStoreMarketUrl = marketUrl,
                FromCache = fromCache,
                FromPlayStore = true
            };
        }

        private static ForceUpdateEvaluation MergeEvaluations(
            ForceUpdateEvaluation remoteEval,
            ForceUpdateEvaluation playStoreEval)
        {
            bool remoteReq = remoteEval != null && remoteEval.IsUpdateRequired;
            bool playReq = playStoreEval != null && playStoreEval.IsUpdateRequired;

            if (remoteReq && playReq)
            {
                // Prefer Remote Config custom message/latestVersionName if provided, while keeping Play Store metadata.
                return new ForceUpdateEvaluation
                {
                    IsUpdateRequired = true,
                    Reason = !string.IsNullOrEmpty(playStoreEval.Reason) ? playStoreEval.Reason : remoteEval.Reason,
                    CurrentVersionCode = remoteEval.CurrentVersionCode > 0L ? remoteEval.CurrentVersionCode : playStoreEval.CurrentVersionCode,
                    AvailableVersionCode = playStoreEval.AvailableVersionCode,
                    CurrentVersionName = !string.IsNullOrEmpty(remoteEval.CurrentVersionName) ? remoteEval.CurrentVersionName : playStoreEval.CurrentVersionName,
                    LatestVersionName = !string.IsNullOrEmpty(remoteEval.LatestVersionName) ? remoteEval.LatestVersionName : playStoreEval.LatestVersionName,
                    Message = !string.IsNullOrWhiteSpace(remoteEval.Message) ? remoteEval.Message : playStoreEval.Message,
                    PlayStoreHttpsUrl = !string.IsNullOrEmpty(remoteEval.PlayStoreHttpsUrl) ? remoteEval.PlayStoreHttpsUrl : playStoreEval.PlayStoreHttpsUrl,
                    PlayStoreMarketUrl = !string.IsNullOrEmpty(remoteEval.PlayStoreMarketUrl) ? remoteEval.PlayStoreMarketUrl : playStoreEval.PlayStoreMarketUrl,
                    FromCache = remoteEval.FromCache && playStoreEval.FromCache,
                    FromPlayStore = true
                };
            }

            if (playReq) return playStoreEval;
            if (remoteReq) return remoteEval;
            return remoteEval ?? playStoreEval;
        }

        private CachedPlayStoreFloor LoadCachedPlayStoreFloor()
        {
            try
            {
                string raw = _playCacheReader?.Invoke();
                if (string.IsNullOrWhiteSpace(raw)) return null;
                return JsonUtility.FromJson<CachedPlayStoreFloor>(raw);
            }
            catch
            {
                return null;
            }
        }

        private void SaveCachedPlayStoreFloor(CachedPlayStoreFloor floor)
        {
            try
            {
                if (floor == null) return;
                _playCacheWriter?.Invoke(JsonUtility.ToJson(floor));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] Could not cache Play Store update floor: {e.Message}");
            }
        }

        private void SafeClearPlayStoreCache()
        {
            try { _playCacheClearer?.Invoke(); } catch { }
        }

        private ForceUpdateEvaluation EvaluateAgainstPolicy(ForceUpdatePolicy policy, bool fromCache)
        {
            string pkg = SafePackageName();
            long currentCode = SafeGetVersionCode();
            string currentName = SafeGetVersionName();
            ResolvePlayStoreUrls(pkg, policy.PlayStoreUrl, out string marketUrl, out string httpsUrl);

            if (!policy.Enabled)
            {
                return new ForceUpdateEvaluation
                {
                    IsUpdateRequired = false,
                    Reason = "disabled",
                    CurrentVersionCode = currentCode,
                    CurrentVersionName = currentName,
                    LatestVersionName = policy.LatestVersionName,
                    Message = string.Empty,
                    PlayStoreHttpsUrl = httpsUrl,
                    PlayStoreMarketUrl = marketUrl,
                    FromCache = fromCache
                };
            }

            bool codeOutdated = false;
            if (policy.MinSupportedVersionCode > 0L)
            {
                if (currentCode > 0L)
                {
                    codeOutdated = currentCode < policy.MinSupportedVersionCode;
                }
            }

            bool nameOutdated = false;
            if (!string.IsNullOrWhiteSpace(policy.MinSupportedVersionName) &&
                TryParseVersion(policy.MinSupportedVersionName, out int[] minParts) &&
                TryParseVersion(currentName, out int[] curParts))
            {
                nameOutdated = CompareVersionParts(curParts, minParts) < 0;
            }

            bool required = codeOutdated || nameOutdated;
            string reason = codeOutdated
                ? $"version_code_outdated ({currentCode} < {policy.MinSupportedVersionCode})"
                : nameOutdated
                    ? $"version_name_outdated ({currentName} < {policy.MinSupportedVersionName})"
                    : "up_to_date";

            string displayLatest = !string.IsNullOrWhiteSpace(policy.LatestVersionName)
                ? policy.LatestVersionName.Trim()
                : (!string.IsNullOrWhiteSpace(policy.MinSupportedVersionName) ? policy.MinSupportedVersionName.Trim() : string.Empty);

            string message = !string.IsNullOrWhiteSpace(policy.UpdateMessage)
                ? policy.UpdateMessage.Trim()
                : DefaultMessage;

            return new ForceUpdateEvaluation
            {
                IsUpdateRequired = required,
                Reason = reason,
                CurrentVersionCode = currentCode,
                CurrentVersionName = currentName,
                LatestVersionName = displayLatest,
                Message = message,
                PlayStoreHttpsUrl = httpsUrl,
                PlayStoreMarketUrl = marketUrl,
                FromCache = fromCache
            };
        }

        private ForceUpdateEvaluation BuildNotRequiredResult(string reason)
        {
            string pkg = SafePackageName();
            ResolvePlayStoreUrls(pkg, null, out string marketUrl, out string httpsUrl);
            return new ForceUpdateEvaluation
            {
                IsUpdateRequired = false,
                Reason = reason,
                CurrentVersionCode = SafeGetVersionCode(),
                CurrentVersionName = SafeGetVersionName(),
                PlayStoreHttpsUrl = httpsUrl,
                PlayStoreMarketUrl = marketUrl
            };
        }

        private ForceUpdatePolicy LoadCachedPolicy()
        {
            try
            {
                string raw = _cacheReader?.Invoke();
                if (string.IsNullOrWhiteSpace(raw)) return null;
                return JsonUtility.FromJson<ForceUpdatePolicy>(raw);
            }
            catch
            {
                return null;
            }
        }

        private void SaveCachedPolicy(ForceUpdatePolicy policy)
        {
            try
            {
                if (policy == null) return;
                _cacheWriter?.Invoke(JsonUtility.ToJson(policy));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] Could not cache update policy: {e.Message}");
            }
        }

        private void SafeClearCache()
        {
            try { _cacheClearer?.Invoke(); } catch { }
        }

        private string SafePackageName()
        {
            try
            {
                string pkg = _packageNameProvider?.Invoke();
                if (!string.IsNullOrWhiteSpace(pkg) && PackageNameRegex.IsMatch(pkg.Trim()))
                    return pkg.Trim();
            }
            catch { }
            return DefaultPackageName;
        }

        private long SafeGetVersionCode()
        {
            try { return Math.Max(0L, _versionCodeProvider?.Invoke() ?? 0L); }
            catch { return 0L; }
        }

        private string SafeGetVersionName()
        {
            try { return (_versionNameProvider?.Invoke() ?? string.Empty).Trim(); }
            catch { return string.Empty; }
        }

        /// <summary>
        /// Builds canonical Google Play URLs and strictly allowlists any remotely configured URL override.
        /// Any non-Play host or unexpected scheme is ignored and replaced with the canonical package listing.
        /// </summary>
        public static void ResolvePlayStoreUrls(
            string packageName,
            string candidateOverrideUrl,
            out string marketUrl,
            out string httpsUrl)
        {
            string safePkg = !string.IsNullOrWhiteSpace(packageName) && PackageNameRegex.IsMatch(packageName.Trim())
                ? packageName.Trim()
                : DefaultPackageName;

            marketUrl = $"market://details?id={Uri.EscapeDataString(safePkg)}";
            httpsUrl = $"https://play.google.com/store/apps/details?id={Uri.EscapeDataString(safePkg)}";

            if (string.IsNullOrWhiteSpace(candidateOverrideUrl))
                return;

            string trimmed = candidateOverrideUrl.Trim();
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri uri))
                return;

            if (string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(uri.Host, "play.google.com", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(uri.AbsolutePath, "/store/apps/details", StringComparison.OrdinalIgnoreCase))
            {
                httpsUrl = uri.AbsoluteUri;
                return;
            }

            if (string.Equals(uri.Scheme, "market", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(uri.Host, "details", StringComparison.OrdinalIgnoreCase))
            {
                marketUrl = uri.AbsoluteUri;
            }
        }

        /// <summary>
        /// Parses numeric dotted versions such as "1.0", "1.0.2", "v1.2.3-beta", or "2.1.0.4".
        /// </summary>
        public static bool TryParseVersion(string raw, out int[] parts)
        {
            parts = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string cleaned = raw.Trim();
            if (cleaned.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned.Substring(1);

            int suffixIdx = cleaned.IndexOfAny(new[] { '-', '+' });
            if (suffixIdx >= 0)
                cleaned = cleaned.Substring(0, suffixIdx);

            string[] tokens = cleaned.Split('.');
            if (tokens.Length < 1 || tokens.Length > 4) return false;

            var parsed = new int[tokens.Length];
            for (int i = 0; i < tokens.Length; i++)
            {
                if (!int.TryParse(tokens[i], out int val) || val < 0)
                    return false;
                parsed[i] = val;
            }

            parts = parsed;
            return true;
        }

        public static int CompareVersionParts(int[] a, int[] b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return -1;
            if (b == null) return 1;

            int len = Math.Max(a.Length, b.Length);
            for (int i = 0; i < len; i++)
            {
                int av = i < a.Length ? a[i] : 0;
                int bv = i < b.Length ? b[i] : 0;
                if (av != bv) return av < bv ? -1 : 1;
            }
            return 0;
        }

        public static string GetDefaultPackageName()
        {
            string id = Application.identifier;
            if (!string.IsNullOrWhiteSpace(id) && PackageNameRegex.IsMatch(id.Trim()))
                return id.Trim();
            return DefaultPackageName;
        }

        /// <summary>
        /// Reads the real installed Android versionCode (PackageInfo.getLongVersionCode on API 28+,
        /// PackageInfo.versionCode on API 26-27). Returns 0 in the Editor or non-Android platforms.
        /// </summary>
        public static long GetCurrentAndroidVersionCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var pm = activity.Call<AndroidJavaObject>("getPackageManager"))
                using (var pkgInfo = pm.Call<AndroidJavaObject>("getPackageInfo", activity.Call<string>("getPackageName"), 0))
                using (var buildVersion = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    int sdkInt = buildVersion.GetStatic<int>("SDK_INT");
                    if (sdkInt >= 28)
                        return pkgInfo.Call<long>("getLongVersionCode");
                    return pkgInfo.Get<int>("versionCode");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] Failed reading Android versionCode: {e.Message}");
                return 0L;
            }
#else
            return 0L;
#endif
        }

        public const string DefaultIosAppStoreUrl = "https://apps.apple.com/app/id6850165122";

        /// <summary>
        /// Opens the platform app store listing (Apple App Store on iOS; Google Play on Android).
        /// </summary>
        public static void OpenPlayStore(string marketUrl, string httpsUrl)
        {
#if UNITY_IOS && !UNITY_EDITOR
            Application.OpenURL(DefaultIosAppStoreUrl);
            return;
#endif
            ResolvePlayStoreUrls(GetDefaultPackageName(), httpsUrl, out string safeMarket, out string safeHttps);
            if (!string.IsNullOrWhiteSpace(marketUrl) &&
                marketUrl.StartsWith("market://details?", StringComparison.OrdinalIgnoreCase))
            {
                safeMarket = marketUrl.Trim();
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", safeMarket))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW", uri))
                {
                    const int FLAG_ACTIVITY_NEW_TASK = 0x10000000;
                    intent.Call<AndroidJavaObject>("addFlags", FLAG_ACTIVITY_NEW_TASK);
                    activity.Call("startActivity", intent);
                    return;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] Play Store app intent unavailable, falling back to browser: {e.Message}");
            }
#endif
            Application.OpenURL(safeHttps);
        }

        /// <summary>
        /// Closes the app immediately when the user declines a mandatory update.
        /// </summary>
        public static void ExitAppImmediately()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_ANDROID
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    activity?.Call("finishAffinity");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] finishAffinity failed: {e.Message}");
            }
            Application.Quit();
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>
    /// Unity main-thread callback receiver for native Google Play In-App Updates API checks
    /// (com.ludovibe.update.LudoraPlayUpdateBridge).
    /// </summary>
    public sealed class PlayStoreUpdateChecker : MonoBehaviour
    {
        private const string BridgeClass = "com.ludovibe.update.LudoraPlayUpdateBridge";

        [Serializable]
        private sealed class PlayStoreUpdatePayload
        {
            public bool checkedAuthoritative;
            public bool updateAvailable;
            public long availableVersionCode;
            public string error;
        }

        private Action<bool, long, bool> _onResult;

        public static PlayStoreUpdateChecker Create(Action<bool, long, bool> onResult)
        {
            var go = new GameObject("LudoraPlayUpdateReceiver");
            DontDestroyOnLoad(go);
            var checker = go.AddComponent<PlayStoreUpdateChecker>();
            checker._onResult = onResult;
            return checker;
        }

        public void CheckNow()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("checkForUpdate", activity, gameObject.name);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] Play Store update check unavailable: {e.Message}");
                _onResult?.Invoke(false, 0L, false);
            }
#endif
        }

        // Invoked via UnityPlayer.UnitySendMessage from LudoraPlayUpdateBridge.java
        public void OnPlayStoreUpdateInfo(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                _onResult?.Invoke(false, 0L, false);
                return;
            }
            try
            {
                var payload = JsonUtility.FromJson<PlayStoreUpdatePayload>(json);
                if (payload == null)
                {
                    _onResult?.Invoke(false, 0L, false);
                    return;
                }
                _onResult?.Invoke(payload.updateAvailable, Math.Max(0L, payload.availableVersionCode), payload.checkedAuthoritative);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] Failed parsing Play Store update response: {e.Message}");
                _onResult?.Invoke(false, 0L, false);
            }
        }
    }
}
