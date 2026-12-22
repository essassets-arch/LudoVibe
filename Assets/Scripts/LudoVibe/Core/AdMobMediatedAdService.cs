using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Production AdMob + Google UMP 4.0 + Dual-Layer Unity Ads 4.22 (Mediation + On-Demand Direct Fallback)
    /// native bridge adapter implementing both IAdNetworkAdapter and IAdService.
    /// - Resolves UMP advertising consent BEFORE requesting any ads (and supports offline retry).
    /// - Emits separate adStorageGranted and adPersonalizationGranted (IAB TCF aware) without mutating independent analytics consent.
    /// - Enforces show-start watchdogs on BOTH Interstitial (4s) and Rewarded (10s) so callbacks can never deadlock.
    /// - Forwards structured lifecycle events (load, load_failed, fallback, impression, rewarded_started) to MonetizationAnalytics.
    /// </summary>
    public sealed class AdMobMediatedAdService : MonoBehaviour, IAdService, IAdNetworkAdapter
    {
        private const string BridgeClass = "com.ludovibe.ads.LudoraAdsBridge";
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void LudoraIosAds_Initialize(
            string callbackObj, string bannerId, string interId, string rewId,
            string unityGameId, string unityBanner, string unityInter, string unityRew, bool testMode);
        [DllImport("__Internal")] private static extern bool LudoraIosAds_IsInterstitialReady();
        [DllImport("__Internal")] private static extern bool LudoraIosAds_IsRewardedReady();
        [DllImport("__Internal")] private static extern void LudoraIosAds_PreloadInterstitial();
        [DllImport("__Internal")] private static extern void LudoraIosAds_ShowInterstitial();
        [DllImport("__Internal")] private static extern void LudoraIosAds_ShowRewardedWithNonce(string placement, string requestNonce, string ssvUserId);
        [DllImport("__Internal")] private static extern void LudoraIosAds_SetBannerVisible(bool visible);
        [DllImport("__Internal")] private static extern void LudoraIosAds_ShowPrivacyOptions();
        [DllImport("__Internal")] private static extern void LudoraIosAds_RetryConsentIfNeeded();
#endif

        [Serializable]
        private sealed class ConsentEventPayload
        {
            public bool canRequestAds;
            public bool adStorageGranted;
            public bool adPersonalizationGranted;
            public bool privacyOptionsRequired;
            public bool hasGranularFlags;
        }

        [Serializable]
        private sealed class RewardEventPayload
        {
            public string placement;
            public string nonce;
            public string network;
            public bool completed;
            public string token;
            public string reason;
        }

        [Serializable]
        private sealed class AdLifecyclePayload
        {
            public string format;
            public string adapter;
            public string network;
            public string placement;
            public string from;
            public string to;
            public string reason;
        }

        private LudoraMonetizationConfig _config;
        private Func<bool> _isNoAdsActive;
        private Func<DateTime> _utcNow;
        private Action<bool, bool, bool> _onAdConsentChanged;
        private Action<string, string> _onImpression;
        private Action _onSdkReady;
        private MonetizationAnalytics _analytics;

        private bool _canRequestAds;
        private bool _privacyOptionsRequired;
        private bool _sdkReady;
        private bool _isDevelopmentBuild;
        private DateTime _lastInterstitialUtc = DateTime.MinValue;

        // Pending Rewarded callback + watchdog
        private Action<RewardedCallbackPayload> _pendingRewardAdapterCallback;
        private Action<string> _pendingRewardStartedCallback;
        private string _pendingRewardPlacement = string.Empty;
        private string _pendingRewardNonce = string.Empty;
        private bool _rewardedShowConfirmed;
        private float _rewardedWatchdogDeadline = -1f;

        // Pending Interstitial callback + watchdog
        private Action _pendingLegacyInterstitialCallback;
        private Action<string> _pendingInterstitialShown;
        private Action<string> _pendingInterstitialClosed;
        private Action<string, string> _pendingInterstitialFailed;
        private string _pendingInterstitialPlacement = string.Empty;
        private bool _interstitialShowConfirmed;
        private float _interstitialWatchdogDeadline = -1f;

        public string ProviderName => "AdMob_UnityFallback";
        public ProviderAvailabilityStatus Availability =>
            _canRequestAds && _sdkReady
                ? ProviderAvailabilityStatus.Available
                : ProviderAvailabilityStatus.Unavailable;

        public bool IsNativeBannerSupported => true;
        public bool CanRequestAds => _canRequestAds;
        public bool PrivacyOptionsRequired => _privacyOptionsRequired;
        public bool IsFullScreenShowing => _pendingRewardAdapterCallback != null || _pendingInterstitialClosed != null || _pendingLegacyInterstitialCallback != null;
        public bool UsingTestIds { get; private set; }
        public DateTime LastInterstitialShownUtc => _lastInterstitialUtc;

        public void BindAnalytics(MonetizationAnalytics analytics) => _analytics = analytics;

        public static AdMobMediatedAdService CreateAndInitialize(
            LudoraMonetizationConfig config,
            Func<bool> isNoAdsActive,
            Action<bool, bool, bool> onAdConsentChanged,
            Action<string, string> onImpression,
            bool isDevelopmentBuild,
            Action onSdkReady = null)
        {
            var go = new GameObject("LudoraAdsBridgeReceiver");
            DontDestroyOnLoad(go);
            var svc = go.AddComponent<AdMobMediatedAdService>();
            svc.Initialize(config, isNoAdsActive, onAdConsentChanged, onImpression, isDevelopmentBuild, onSdkReady: onSdkReady);
            return svc;
        }

        public void Initialize(
            LudoraMonetizationConfig config,
            Func<bool> isNoAdsActive,
            Action<bool, bool, bool> onAdConsentChanged,
            Action<string, string> onImpression,
            bool isDevelopmentBuild,
            Func<DateTime> utcNow = null,
            Action onSdkReady = null)
        {
            _config = config;
            _isNoAdsActive = isNoAdsActive;
            _onAdConsentChanged = onAdConsentChanged;
            _onImpression = onImpression;
            _onSdkReady = onSdkReady;
            _isDevelopmentBuild = isDevelopmentBuild;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);

            if (_config == null) return;
            _config.ResolveEffectiveIds(
                isDevelopmentBuild,
                out _,
                out string bannerId,
                out string interstitialId,
                out string rewardedId,
                out bool testIds);
            _config.ResolveEffectiveUnityFallback(
                isDevelopmentBuild,
                out string unityGameId,
                out string unityBanner,
                out string unityInterstitial,
                out string unityRewarded,
                out _);
            UsingTestIds = testIds;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic(
                        "initializeWithConsent",
                        activity,
                        gameObject.name,
                        bannerId,
                        interstitialId,
                        rewardedId,
                        unityGameId,
                        unityBanner,
                        unityInterstitial,
                        unityRewarded,
                        isDevelopmentBuild);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] Bridge init failed: {e.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                _config.ResolveEffectiveIosIds(out _, out string iosBanner, out string iosInter, out string iosRew);
                _config.ResolveEffectiveIosUnityFallback(isDevelopmentBuild, out string iosUGame, out string iosUBanner, out string iosUInter, out string iosURew, out bool iosTest);
                LudoraIosAds_Initialize(gameObject.name, iosBanner, iosInter, iosRew, iosUGame, iosUBanner, iosUInter, iosURew, iosTest);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] iOS bridge init failed: {e.Message}");
            }
#endif
        }

        public void RetryConsentIfNeeded()
        {
            if (_canRequestAds && _sdkReady) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("retryConsentIfNeeded", activity);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] RetryConsentIfNeeded skipped: {e.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try { LudoraIosAds_RetryConsentIfNeeded(); }
            catch (Exception e) { Debug.LogWarning($"[LudoVibe.Ads] iOS RetryConsent skipped: {e.Message}"); }
#endif
        }

        public bool IsRewardedReady(string placement)
        {
            if (!_canRequestAds || !_sdkReady) return false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass(BridgeClass))
                    return bridge.CallStatic<bool>("isRewardedReady");
            }
            catch { return false; }
#elif UNITY_IOS && !UNITY_EDITOR
            try { return LudoraIosAds_IsRewardedReady(); }
            catch { return false; }
#else
            return false;
#endif
        }

        public bool IsInterstitialReady()
        {
            if (!_canRequestAds || !_sdkReady) return false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass(BridgeClass))
                    return bridge.CallStatic<bool>("isInterstitialReady");
            }
            catch { return false; }
#elif UNITY_IOS && !UNITY_EDITOR
            try { return LudoraIosAds_IsInterstitialReady(); }
            catch { return false; }
#else
            return false;
#endif
        }

        public void WarmupInterstitial()
        {
            if (!_canRequestAds || !_sdkReady) return;
            if (_isNoAdsActive != null && _isNoAdsActive()) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("preloadInterstitial", activity);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] Interstitial warmup skipped: {e.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try { LudoraIosAds_PreloadInterstitial(); }
            catch (Exception e) { Debug.LogWarning($"[LudoVibe.Ads] iOS Interstitial warmup skipped: {e.Message}"); }
#endif
        }

        public void ShowRewarded(string placement, Action<bool> onCompleted)
        {
            ShowRewardedVerified(placement, res => onCompleted?.Invoke(res.Completed));
        }

        public void ShowRewardedVerified(string placement, Action<AdRewardResult> onCompleted)
        {
            ShowRewarded(
                placement,
                requestNonce: Guid.NewGuid().ToString("N"),
                ssvUserId: string.Empty,
                onStarted: null,
                onFinished: payload => onCompleted?.Invoke(payload.Result));
        }

        public void ShowRewarded(
            string placementId,
            string requestNonce,
            string ssvUserId,
            Action<string> onStarted,
            Action<RewardedCallbackPayload> onFinished)
        {
            if (!_canRequestAds || !_sdkReady)
            {
                onFinished?.Invoke(new RewardedCallbackPayload(
                    AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, "Rewarded ads are not ready right now."),
                    placementId, requestNonce, ProviderName));
                return;
            }
            if (_pendingRewardAdapterCallback != null)
            {
                onFinished?.Invoke(new RewardedCallbackPayload(
                    AdRewardResult.Failed(ProviderAvailabilityStatus.Available, "Another ad is already playing."),
                    placementId, requestNonce, ProviderName));
                return;
            }

            _pendingRewardAdapterCallback = onFinished;
            _pendingRewardStartedCallback = onStarted;
            _pendingRewardPlacement = placementId ?? string.Empty;
            _pendingRewardNonce = requestNonce ?? string.Empty;
            _rewardedShowConfirmed = false;
            _rewardedWatchdogDeadline = Time.realtimeSinceStartup + 10.0f;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("showRewarded", activity, _pendingRewardPlacement, _pendingRewardNonce, ssvUserId ?? string.Empty);
                }
            }
            catch (Exception e)
            {
                CompletePendingRewarded(new RewardedCallbackPayload(
                    AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, e.Message),
                    _pendingRewardPlacement, _pendingRewardNonce, ProviderName));
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                LudoraIosAds_ShowRewardedWithNonce(_pendingRewardPlacement, _pendingRewardNonce, ssvUserId ?? string.Empty);
            }
            catch (Exception e)
            {
                CompletePendingRewarded(new RewardedCallbackPayload(
                    AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, e.Message),
                    _pendingRewardPlacement, _pendingRewardNonce, ProviderName));
            }
#else
            CompletePendingRewarded(new RewardedCallbackPayload(
                AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, "Mobile device required."),
                _pendingRewardPlacement, _pendingRewardNonce, ProviderName));
#endif
        }

        private void CompletePendingRewarded(RewardedCallbackPayload payload)
        {
            _rewardedShowConfirmed = false;
            _rewardedWatchdogDeadline = -1f;
            var cb = _pendingRewardAdapterCallback;
            _pendingRewardAdapterCallback = null;
            _pendingRewardStartedCallback = null;
            _pendingRewardPlacement = string.Empty;
            _pendingRewardNonce = string.Empty;
            cb?.Invoke(payload);
        }

        public int ResolveEffectiveInterstitialCooldownSeconds()
        {
            if (_isDevelopmentBuild && (_config == null || _config.DisableInterstitialCooldownInDevelopment))
                return 0;
            int configured = _config != null ? _config.InterstitialCooldownSeconds : 60;
            return Math.Max(30, configured);
        }

        public bool CanShowInterstitialNow(int cooldownSeconds, bool isNoAdsActive, DateTime nowUtc, bool allowZeroCooldownInDev = false)
        {
            if (isNoAdsActive) return false;
            if (allowZeroCooldownInDev && cooldownSeconds <= 0) return true;
            int safeCooldown = Math.Max(30, cooldownSeconds);
            if (_lastInterstitialUtc == DateTime.MinValue) return true;
            return (nowUtc - _lastInterstitialUtc).TotalSeconds >= safeCooldown;
        }

        public void MarkInterstitialShown(DateTime nowUtc) => _lastInterstitialUtc = nowUtc;

        public bool ShowInterstitial(
            string placementId,
            Action<string> onShown,
            Action<string> onClosed,
            Action<string, string> onFailed)
        {
            if (!_canRequestAds || !_sdkReady)
            {
                onFailed?.Invoke(ProviderName, "sdk_not_ready");
                return false;
            }
            if (_pendingInterstitialClosed != null || _pendingLegacyInterstitialCallback != null)
            {
                onFailed?.Invoke(ProviderName, "already_showing");
                return false;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (!bridge.CallStatic<bool>("isInterstitialReady"))
                    {
                        bridge.CallStatic("preloadInterstitial", activity);
                        onFailed?.Invoke(ProviderName, "not_ready");
                        return false;
                    }
                    _pendingInterstitialPlacement = placementId ?? string.Empty;
                    _pendingInterstitialShown = onShown;
                    _pendingInterstitialClosed = onClosed;
                    _pendingInterstitialFailed = onFailed;
                    _interstitialShowConfirmed = false;
                    _interstitialWatchdogDeadline = Time.realtimeSinceStartup + 4.0f;
                    bridge.CallStatic("showInterstitial", activity);
                    return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] Interstitial failed: {e.Message}");
                FailPendingInterstitial(ProviderName, e.Message);
                return false;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                if (!LudoraIosAds_IsInterstitialReady())
                {
                    LudoraIosAds_PreloadInterstitial();
                    onFailed?.Invoke(ProviderName, "not_ready");
                    return false;
                }
                _pendingInterstitialPlacement = placementId ?? string.Empty;
                _pendingInterstitialShown = onShown;
                _pendingInterstitialClosed = onClosed;
                _pendingInterstitialFailed = onFailed;
                _interstitialShowConfirmed = false;
                _interstitialWatchdogDeadline = Time.realtimeSinceStartup + 4.0f;
                LudoraIosAds_ShowInterstitial();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] iOS Interstitial failed: {e.Message}");
                FailPendingInterstitial(ProviderName, e.Message);
                return false;
            }
#else
            onFailed?.Invoke(ProviderName, "mobile_device_required");
            return false;
#endif
        }

        public bool TryShowPostMatchInterstitial(Action onCompleted = null)
        {
            if (!_canRequestAds || !_sdkReady)
            {
                onCompleted?.Invoke();
                return false;
            }
            bool noAds = _isNoAdsActive != null && _isNoAdsActive();
            bool devZeroCooldown = _isDevelopmentBuild && (_config == null || _config.DisableInterstitialCooldownInDevelopment);
            int cooldown = ResolveEffectiveInterstitialCooldownSeconds();
            DateTime now = _utcNow();
            if (!CanShowInterstitialNow(cooldown, noAds, now, allowZeroCooldownInDev: devZeroCooldown))
            {
                onCompleted?.Invoke();
                return false;
            }
            if (_pendingLegacyInterstitialCallback != null || _pendingInterstitialClosed != null)
            {
                onCompleted?.Invoke();
                return false;
            }

            return ShowInterstitial(
                AdPlacementRegistry.InterPostMatchExit,
                onShown: null,
                onClosed: _ => onCompleted?.Invoke(),
                onFailed: (_, __) => onCompleted?.Invoke());
        }

        public void ArmInterstitialCompletion(Action onCompleted)
        {
            _pendingLegacyInterstitialCallback = onCompleted;
            _interstitialShowConfirmed = false;
            _interstitialWatchdogDeadline = Time.realtimeSinceStartup + 4.0f;
        }

        private void ClosePendingInterstitial(string network)
        {
            _interstitialShowConfirmed = false;
            _interstitialWatchdogDeadline = -1f;
            var legacy = _pendingLegacyInterstitialCallback;
            var closed = _pendingInterstitialClosed;
            _pendingLegacyInterstitialCallback = null;
            _pendingInterstitialShown = null;
            _pendingInterstitialClosed = null;
            _pendingInterstitialFailed = null;
            _pendingInterstitialPlacement = string.Empty;
            closed?.Invoke(network);
            legacy?.Invoke();
        }

        private void FailPendingInterstitial(string network, string reason)
        {
            _interstitialShowConfirmed = false;
            _interstitialWatchdogDeadline = -1f;
            var legacy = _pendingLegacyInterstitialCallback;
            var failed = _pendingInterstitialFailed;
            _pendingLegacyInterstitialCallback = null;
            _pendingInterstitialShown = null;
            _pendingInterstitialClosed = null;
            _pendingInterstitialFailed = null;
            _pendingInterstitialPlacement = string.Empty;
            failed?.Invoke(network, reason);
            legacy?.Invoke();
        }

        private void Update()
        {
            if ((_pendingLegacyInterstitialCallback != null || _pendingInterstitialClosed != null) &&
                !_interstitialShowConfirmed &&
                _interstitialWatchdogDeadline > 0f && Time.realtimeSinceStartup >= _interstitialWatchdogDeadline)
            {
                Debug.LogWarning("[LudoVibe.Ads] Interstitial show watchdog elapsed; resuming transition cleanly.");
                FailPendingInterstitial(ProviderName, "show_watchdog_timeout");
            }

            if (_pendingRewardAdapterCallback != null &&
                !_rewardedShowConfirmed &&
                _rewardedWatchdogDeadline > 0f && Time.realtimeSinceStartup >= _rewardedWatchdogDeadline)
            {
                Debug.LogWarning("[LudoVibe.Ads] Rewarded show watchdog elapsed; releasing callback without granting reward.");
                CompletePendingRewarded(new RewardedCallbackPayload(
                    AdRewardResult.Failed(ProviderAvailabilityStatus.Available, "Ad display timed out. Please try again."),
                    _pendingRewardPlacement, _pendingRewardNonce, ProviderName));
            }
        }

        public void SetBannerVisible(bool visible) => SetBannerAllowedOnCurrentScreen(visible);

        public void SetBannerAllowedOnCurrentScreen(bool allowedOnScreen)
        {
            bool noAds = _isNoAdsActive != null && _isNoAdsActive();
            bool shouldShow = allowedOnScreen && !noAds && _canRequestAds;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("setBannerVisible", activity, shouldShow);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] Banner toggle failed: {e.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try { LudoraIosAds_SetBannerVisible(shouldShow); }
            catch (Exception e) { Debug.LogWarning($"[LudoVibe.Ads] iOS Banner toggle failed: {e.Message}"); }
#endif
        }

        public void ShowPrivacyOptionsForm()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("showPrivacyOptionsForm", activity);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] Privacy options form failed: {e.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try { LudoraIosAds_ShowPrivacyOptions(); }
            catch (Exception e) { Debug.LogWarning($"[LudoVibe.Ads] iOS Privacy options form failed: {e.Message}"); }
#endif
        }

        // =================== UnitySendMessage Callbacks from Native Bridges ===================

        public void OnConsentResolved(string json)
        {
            try
            {
                var p = JsonUtility.FromJson<ConsentEventPayload>(json);
                if (p != null)
                {
                    _canRequestAds = p.canRequestAds;
                    _privacyOptionsRequired = p.privacyOptionsRequired;
                    bool adStorage = p.hasGranularFlags ? p.adStorageGranted : p.canRequestAds;
                    bool adPersonalization = p.hasGranularFlags ? p.adPersonalizationGranted : false;
                    _onAdConsentChanged?.Invoke(_canRequestAds, adStorage, adPersonalization);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] OnConsentResolved parse error: {e.Message}");
            }
        }

        public void OnAdsSdkReady(string json)
        {
            bool firstReady = !_sdkReady;
            _sdkReady = true;
            Debug.Log($"[LudoVibe.Ads] Ready (AdMob + Unity Ads fallback): {json}");
            if (firstReady)
                _onSdkReady?.Invoke();
        }

        public void OnRewardedLoaded(string json) { }

        public void OnAdLoaded(string json)
        {
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null)
                    _analytics?.TrackAdLoaded(ResolvePlacement(p.placement, p.format), ParseFormat(p.format), p.network ?? p.adapter);
            }
            catch { }
        }

        public void OnAdLoadFailed(string json)
        {
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null)
                    _analytics?.TrackAdLoadFailed(ResolvePlacement(p.placement, p.format), ParseFormat(p.format), p.network ?? p.adapter, p.reason);
            }
            catch { }
        }

        public void OnAdFallback(string json)
        {
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null)
                    _analytics?.TrackNetworkFallback(ResolvePlacement(p.placement, p.format), ParseFormat(p.format), p.from, p.to, p.reason);
            }
            catch { }
        }

        public void OnRewardedStarted(string json)
        {
            _rewardedShowConfirmed = true;
            _rewardedWatchdogDeadline = -1f;
            string net = ProviderName;
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null && !string.IsNullOrEmpty(p.network)) net = p.network;
            }
            catch { }
            var cb = _pendingRewardStartedCallback;
            _pendingRewardStartedCallback = null;
            cb?.Invoke(net);
        }

        public void OnRewardedResult(string json)
        {
            if (_pendingRewardAdapterCallback == null) return;
            try
            {
                var p = JsonUtility.FromJson<RewardEventPayload>(json);
                string net = p != null && !string.IsNullOrEmpty(p.network) ? p.network : ProviderName;
                string pl = p != null ? p.placement : _pendingRewardPlacement;
                string nonce = p != null ? p.nonce : _pendingRewardNonce;

                if (p != null && p.completed && !string.IsNullOrEmpty(p.token))
                {
                    CompletePendingRewarded(new RewardedCallbackPayload(
                        AdRewardResult.Success(ProviderAvailabilityStatus.Available, p.token),
                        pl, nonce, net));
                }
                else
                {
                    string reason = p != null && !string.IsNullOrEmpty(p.reason) ? p.reason : "Ad not completed.";
                    CompletePendingRewarded(new RewardedCallbackPayload(
                        AdRewardResult.Failed(ProviderAvailabilityStatus.Available, reason),
                        pl, nonce, net));
                }
            }
            catch (Exception e)
            {
                CompletePendingRewarded(new RewardedCallbackPayload(
                    AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, e.Message),
                    _pendingRewardPlacement, _pendingRewardNonce, ProviderName));
            }
        }

        public void OnInterstitialShown(string json)
        {
            _interstitialShowConfirmed = true;
            _interstitialWatchdogDeadline = -1f;
            MarkInterstitialShown(_utcNow != null ? _utcNow() : DateTime.UtcNow);
            string net = ProviderName;
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null && !string.IsNullOrEmpty(p.network)) net = p.network;
            }
            catch { }
            _pendingInterstitialShown?.Invoke(net);
        }

        public void OnInterstitialFailed(string json)
        {
            string reason = "show_failed";
            string net = ProviderName;
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null)
                {
                    if (!string.IsNullOrEmpty(p.reason)) reason = p.reason;
                    if (!string.IsNullOrEmpty(p.network)) net = p.network;
                }
            }
            catch { }
            Debug.LogWarning($"[LudoVibe.Ads] Interstitial could not display (cooldown preserved): {json}");
            FailPendingInterstitial(net, reason);
        }

        public void OnInterstitialClosed(string json)
        {
            string net = ProviderName;
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null && !string.IsNullOrEmpty(p.network)) net = p.network;
            }
            catch { }
            ClosePendingInterstitial(net);
        }

        public void OnAdImpression(string json)
        {
            try
            {
                var p = JsonUtility.FromJson<AdLifecyclePayload>(json);
                if (p != null)
                {
                    string fmt = p.format ?? string.Empty;
                    string adapter = !string.IsNullOrEmpty(p.adapter) ? p.adapter : (p.network ?? ProviderName);
                    string placement = ResolvePlacement(p.placement, fmt);
                    if (_analytics != null)
                        _analytics.TrackAdImpression(placement, ParseFormat(fmt), adapter);
                    else
                        _onImpression?.Invoke(fmt, adapter);
                }
            }
            catch { }
        }

        private string ResolvePlacement(string rawPlacement, string formatStr)
        {
            if (!string.IsNullOrWhiteSpace(rawPlacement)) return rawPlacement;
            string lower = (formatStr ?? string.Empty).ToLowerInvariant();
            if (lower == "banner") return AdPlacementRegistry.BannerMenuBottom;
            if (lower == "interstitial") return string.IsNullOrEmpty(_pendingInterstitialPlacement) ? AdPlacementRegistry.InterPostMatchExit : _pendingInterstitialPlacement;
            if (lower == "rewarded") return string.IsNullOrEmpty(_pendingRewardPlacement) ? AdPlacementRegistry.RewUnlockSkin : _pendingRewardPlacement;
            return "unknown";
        }

        private static AdFormat ParseFormat(string formatStr)
        {
            string lower = (formatStr ?? string.Empty).ToLowerInvariant();
            if (lower == "banner") return AdFormat.Banner;
            if (lower == "interstitial") return AdFormat.Interstitial;
            return AdFormat.Rewarded;
        }
    }
}
