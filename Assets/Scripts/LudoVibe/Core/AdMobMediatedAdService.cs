using System;
using System.Collections.Generic;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Production AdMob + Google UMP 4.0 + Unity Ads Mediation 4.22 service implementing IAdService.
    /// - Resolves UMP consent BEFORE requesting any ads.
    /// - Propagates consent outcome straight to FirebaseAnalyticsService (GA4 Consent Mode v2).
    /// - Enforces post-match interstitial cooldown and keeps banners hidden during active gameplay.
    /// - Always respects No-Ads expiry.
    /// </summary>
    public sealed class AdMobMediatedAdService : MonoBehaviour, IAdService
    {
        private const string BridgeClass = "com.ludovibe.ads.LudoraAdsBridge";

        [Serializable]
        private sealed class ConsentEventPayload
        {
            public bool canRequestAds;
            public bool privacyOptionsRequired;
        }

        [Serializable]
        private sealed class RewardEventPayload
        {
            public string placement;
            public bool completed;
            public string token;
            public string reason;
        }

        [Serializable]
        private sealed class ImpressionEventPayload
        {
            public string format;
            public string adapter;
        }

        private LudoraMonetizationConfig _config;
        private Func<bool> _isNoAdsActive;
        private Func<DateTime> _utcNow;
        private Action<bool, bool> _onConsentChanged;
        private Action<string, string> _onImpression;

        private bool _canRequestAds;
        private bool _privacyOptionsRequired;
        private bool _sdkReady;
        private DateTime _lastInterstitialUtc = DateTime.MinValue;
        private Action<AdRewardResult> _pendingRewardCallback;

        public string ProviderName => "AdMob_UnityMediation";
        public ProviderAvailabilityStatus Availability =>
            _canRequestAds && _sdkReady
                ? ProviderAvailabilityStatus.Available
                : ProviderAvailabilityStatus.Unavailable;

        public bool CanRequestAds => _canRequestAds;
        public bool PrivacyOptionsRequired => _privacyOptionsRequired;
        public bool UsingTestIds { get; private set; }

        public static AdMobMediatedAdService CreateAndInitialize(
            LudoraMonetizationConfig config,
            Func<bool> isNoAdsActive,
            Action<bool, bool> onConsentChanged,
            Action<string, string> onImpression,
            bool isDevelopmentBuild)
        {
            var go = new GameObject("LudoraAdsBridgeReceiver");
            DontDestroyOnLoad(go);
            var svc = go.AddComponent<AdMobMediatedAdService>();
            svc.Initialize(config, isNoAdsActive, onConsentChanged, onImpression, isDevelopmentBuild);
            return svc;
        }

        public void Initialize(
            LudoraMonetizationConfig config,
            Func<bool> isNoAdsActive,
            Action<bool, bool> onConsentChanged,
            Action<string, string> onImpression,
            bool isDevelopmentBuild,
            Func<DateTime> utcNow = null)
        {
            _config = config;
            _isNoAdsActive = isNoAdsActive;
            _onConsentChanged = onConsentChanged;
            _onImpression = onImpression;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);

            if (_config == null) return;
            _config.ResolveEffectiveIds(
                isDevelopmentBuild,
                out _,
                out string bannerId,
                out string interstitialId,
                out string rewardedId,
                out bool testIds);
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
                        isDevelopmentBuild);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] Bridge init failed: {e.Message}");
            }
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
#else
            return false;
#endif
        }

        public void ShowRewarded(string placement, Action<bool> onCompleted)
        {
            ShowRewardedVerified(placement, res => onCompleted?.Invoke(res.Completed));
        }

        public void ShowRewardedVerified(string placement, Action<AdRewardResult> onCompleted)
        {
            if (!_canRequestAds || !_sdkReady)
            {
                onCompleted?.Invoke(AdRewardResult.Failed(
                    ProviderAvailabilityStatus.Unavailable,
                    "Rewarded ads are not ready right now."));
                return;
            }
            if (_pendingRewardCallback != null)
            {
                onCompleted?.Invoke(AdRewardResult.Failed(
                    ProviderAvailabilityStatus.Available,
                    "Another ad is already playing."));
                return;
            }

            _pendingRewardCallback = onCompleted;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("showRewarded", activity, placement ?? string.Empty);
                }
            }
            catch (Exception e)
            {
                var cb = _pendingRewardCallback;
                _pendingRewardCallback = null;
                cb?.Invoke(AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, e.Message));
            }
#else
            var cb2 = _pendingRewardCallback;
            _pendingRewardCallback = null;
            cb2?.Invoke(AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, "Android device required."));
#endif
        }

        /// <summary>
        /// Pure cooldown check (unit-testable). Prevents interrupting players with back-to-back interstitials.
        /// </summary>
        public bool CanShowInterstitialNow(int cooldownSeconds, bool isNoAdsActive, DateTime nowUtc)
        {
            if (isNoAdsActive) return false;
            int safeCooldown = Math.Max(30, cooldownSeconds);
            if (_lastInterstitialUtc == DateTime.MinValue) return true;
            return (nowUtc - _lastInterstitialUtc).TotalSeconds >= safeCooldown;
        }

        public void MarkInterstitialShown(DateTime nowUtc) => _lastInterstitialUtc = nowUtc;

        /// <summary>
        /// Post-match only, cooldown-capped, skipped whenever No-Ads is active.
        /// </summary>
        public bool TryShowPostMatchInterstitial()
        {
            if (!_canRequestAds || !_sdkReady) return false;
            bool noAds = _isNoAdsActive != null && _isNoAdsActive();
            int cooldown = _config != null ? _config.InterstitialCooldownSeconds : 120;
            DateTime now = _utcNow();
            if (!CanShowInterstitialNow(cooldown, noAds, now)) return false;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (!bridge.CallStatic<bool>("isInterstitialReady"))
                        return false;
                    MarkInterstitialShown(now);
                    bridge.CallStatic("showInterstitial", activity);
                    return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] Interstitial failed: {e.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        /// <summary>
        /// Policy-safe banner control: call with true ONLY on Lobby/Shop/Inventory, never active gameplay boards.
        /// </summary>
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
#endif
        }

        // =================== UnitySendMessage Callbacks from LudoraAdsBridge.java ===================

        public void OnConsentResolved(string json)
        {
            try
            {
                var p = JsonUtility.FromJson<ConsentEventPayload>(json);
                if (p != null)
                {
                    _canRequestAds = p.canRequestAds;
                    _privacyOptionsRequired = p.privacyOptionsRequired;
                    _onConsentChanged?.Invoke(_canRequestAds, _privacyOptionsRequired);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Ads] OnConsentResolved parse error: {e.Message}");
            }
        }

        public void OnAdsSdkReady(string json)
        {
            _sdkReady = true;
            Debug.Log($"[LudoVibe.Ads] Ready (AdMob + Unity Ads mediation): {json}");
        }

        public void OnRewardedLoaded(string json)
        {
            // Readiness is queried live via isRewardedReady()
        }

        public void OnRewardedResult(string json)
        {
            var cb = _pendingRewardCallback;
            _pendingRewardCallback = null;
            if (cb == null) return;

            try
            {
                var p = JsonUtility.FromJson<RewardEventPayload>(json);
                if (p != null && p.completed && !string.IsNullOrEmpty(p.token))
                    cb(AdRewardResult.Success(ProviderAvailabilityStatus.Available, p.token));
                else
                    cb(AdRewardResult.Failed(ProviderAvailabilityStatus.Available,
                        p != null && !string.IsNullOrEmpty(p.reason) ? p.reason : "Ad not completed."));
            }
            catch (Exception e)
            {
                cb(AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, e.Message));
            }
        }

        public void OnInterstitialClosed(string json) { }

        public void OnAdImpression(string json)
        {
            try
            {
                var p = JsonUtility.FromJson<ImpressionEventPayload>(json);
                if (p != null)
                    _onImpression?.Invoke(p.format ?? string.Empty, p.adapter ?? string.Empty);
            }
            catch { }
        }
    }
}
