using System;

namespace LudoVibe
{
    public readonly struct RewardedCallbackPayload
    {
        public readonly AdRewardResult Result;
        public readonly string ReturnedPlacement;
        public readonly string ReturnedNonce;
        public readonly string Network;

        public RewardedCallbackPayload(AdRewardResult result, string returnedPlacement, string returnedNonce, string network)
        {
            Result = result;
            ReturnedPlacement = returnedPlacement ?? string.Empty;
            ReturnedNonce = returnedNonce ?? string.Empty;
            Network = network ?? string.Empty;
        }
    }

    /// <summary>
    /// Unified network adapter interface implemented by both production native mobile bridges
    /// (AdMobMediatedAdService) and deterministic test/sandbox doubles (never calling live networks in tests).
    /// </summary>
    public interface IAdNetworkAdapter
    {
        string ProviderName { get; }
        ProviderAvailabilityStatus Availability { get; }
        bool IsNativeBannerSupported { get; }
        bool CanRequestAds { get; }
        bool PrivacyOptionsRequired { get; }
        bool IsFullScreenShowing { get; }

        bool IsInterstitialReady();
        bool IsRewardedReady(string placement);
        void WarmupInterstitial();
        void SetBannerVisible(bool visible);
        void ShowPrivacyOptionsForm();
        void RetryConsentIfNeeded();

        bool ShowInterstitial(
            string placementId,
            Action<string> onShown,
            Action<string> onClosed,
            Action<string, string> onFailed);

        void ShowRewarded(
            string placementId,
            string requestNonce,
            string ssvUserId,
            Action<string> onStarted,
            Action<RewardedCallbackPayload> onFinished);
    }

    /// <summary>
    /// Wraps any basic IAdService (UnavailableAdService, SandboxAdService, or test mock) into IAdNetworkAdapter
    /// so existing code and tests assigning LudoVibeApp.Ads work identically through AdManager.
    /// </summary>
    public sealed class BasicAdServiceAdapter : IAdNetworkAdapter
    {
        private readonly IAdService _service;

        public IAdService InnerService => _service;
        public string ProviderName => _service != null ? _service.ProviderName : nameof(UnavailableAdService);
        public ProviderAvailabilityStatus Availability => _service != null ? _service.Availability : ProviderAvailabilityStatus.Unavailable;
        public bool IsNativeBannerSupported => false;
        public bool CanRequestAds => Availability != ProviderAvailabilityStatus.Unavailable;
        public bool PrivacyOptionsRequired => false;
        public bool IsFullScreenShowing { get; private set; }

        public BasicAdServiceAdapter(IAdService service)
        {
            _service = service ?? new UnavailableAdService();
        }

        public bool IsInterstitialReady() => false;
        public bool IsRewardedReady(string placement) => _service != null && _service.IsRewardedReady(placement);
        public void WarmupInterstitial() { }
        public void SetBannerVisible(bool visible) { }
        public void ShowPrivacyOptionsForm() { }
        public void RetryConsentIfNeeded() { }

        public bool ShowInterstitial(
            string placementId,
            Action<string> onShown,
            Action<string> onClosed,
            Action<string, string> onFailed)
        {
            onFailed?.Invoke(ProviderName, "not_supported_in_basic_adapter");
            return false;
        }

        public void ShowRewarded(
            string placementId,
            string requestNonce,
            string ssvUserId,
            Action<string> onStarted,
            Action<RewardedCallbackPayload> onFinished)
        {
            if (_service == null || _service.Availability == ProviderAvailabilityStatus.Unavailable)
            {
                onFinished?.Invoke(new RewardedCallbackPayload(
                    AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, "Rewarded ads are currently unavailable."),
                    placementId,
                    requestNonce,
                    ProviderName));
                return;
            }

            IsFullScreenShowing = true;
            onStarted?.Invoke(ProviderName);
            bool handled = false;
            _service.ShowRewardedVerified(placementId, res =>
            {
                if (handled) return;
                handled = true;
                IsFullScreenShowing = false;
                onFinished?.Invoke(new RewardedCallbackPayload(res, placementId, requestNonce, ProviderName));
            });
        }
    }

    /// <summary>
    /// Centralized dual-layer network router supporting Primary (AdMob) + On-Demand Fallback (Unity Ads)
    /// without ever requesting both networks simultaneously when primary succeeds.
    /// Also supports single-bridge native adapters (AdMobMediatedAdService, which executes primary -> fallback
    /// inside native Java/Obj-C++ with the same sequential primary-first rule).
    /// </summary>
    public sealed class AdNetworkRouter
    {
        private IAdNetworkAdapter _primary;
        private IAdNetworkAdapter _fallback;
        private readonly MonetizationAnalytics _analytics;
        private bool _bannerCurrentlyVisible;

        public IAdNetworkAdapter Primary => _primary;
        public IAdNetworkAdapter Fallback => _fallback;
        public bool IsBannerVisible => _bannerCurrentlyVisible;

        public string ActiveProviderName =>
            _primary != null && _primary.Availability != ProviderAvailabilityStatus.Unavailable
                ? _primary.ProviderName
                : (_fallback != null && _fallback.Availability != ProviderAvailabilityStatus.Unavailable
                    ? _fallback.ProviderName
                    : nameof(UnavailableAdService));

        public ProviderAvailabilityStatus EffectiveAvailability
        {
            get
            {
                if (_primary != null && _primary.Availability != ProviderAvailabilityStatus.Unavailable)
                    return _primary.Availability;
                if (_fallback != null && _fallback.Availability != ProviderAvailabilityStatus.Unavailable)
                    return _fallback.Availability;
                return ProviderAvailabilityStatus.Unavailable;
            }
        }

        public bool CanRequestAds =>
            (_primary != null && _primary.CanRequestAds) ||
            (_fallback != null && _fallback.CanRequestAds);

        public bool PrivacyOptionsRequired => _primary != null && _primary.PrivacyOptionsRequired;

        public bool IsNativeBannerSupported =>
            (_primary != null && _primary.IsNativeBannerSupported) ||
            (_fallback != null && _fallback.IsNativeBannerSupported);

        public bool IsFullScreenShowing =>
            (_primary != null && _primary.IsFullScreenShowing) ||
            (_fallback != null && _fallback.IsFullScreenShowing);

        public AdNetworkRouter(IAdNetworkAdapter primary, IAdNetworkAdapter fallback, MonetizationAnalytics analytics)
        {
            _primary = primary ?? new BasicAdServiceAdapter(new UnavailableAdService());
            _fallback = fallback;
            _analytics = analytics;
        }

        public void SetPrimaryAdapter(IAdNetworkAdapter primary, IAdNetworkAdapter fallback = null)
        {
            _primary = primary ?? new BasicAdServiceAdapter(new UnavailableAdService());
            _fallback = fallback;
        }

        public bool IsInterstitialReady() =>
            (_primary != null && _primary.IsInterstitialReady()) ||
            (_fallback != null && _fallback.IsInterstitialReady());

        public bool IsRewardedReady(string placementId) =>
            (_primary != null && _primary.IsRewardedReady(placementId)) ||
            (_fallback != null && _fallback.IsRewardedReady(placementId));

        public void WarmupInterstitial()
        {
            // Warmup primary first; only warm fallback if primary is unavailable/not ready
            if (_primary != null && _primary.Availability != ProviderAvailabilityStatus.Unavailable)
            {
                _primary.WarmupInterstitial();
                return;
            }
            _fallback?.WarmupInterstitial();
        }

        public void SetBannerVisible(bool visible)
        {
            _bannerCurrentlyVisible = visible;
            if (!visible)
            {
                _primary?.SetBannerVisible(false);
                _fallback?.SetBannerVisible(false);
                return;
            }

            if (_primary != null && _primary.Availability != ProviderAvailabilityStatus.Unavailable)
            {
                _fallback?.SetBannerVisible(false);
                _primary.SetBannerVisible(true);
            }
            else if (_fallback != null && _fallback.Availability != ProviderAvailabilityStatus.Unavailable)
            {
                _primary?.SetBannerVisible(false);
                _fallback.SetBannerVisible(true);
            }
        }

        public void ShowPrivacyOptionsForm() => _primary?.ShowPrivacyOptionsForm();
        public void RetryConsentIfNeeded() => _primary?.RetryConsentIfNeeded();

        public bool ShowInterstitial(
            string placementId,
            Action<string> onShown,
            Action<string> onClosed,
            Action<string, string> onFailed)
        {
            if (_primary != null && _primary.IsInterstitialReady())
            {
                _analytics?.TrackAdRequest(placementId, AdFormat.Interstitial, _primary.ProviderName);
                bool fallbackAttempted = false;
                bool fallbackStarted = false;
                bool primaryStarted = _primary.ShowInterstitial(
                    placementId,
                    onShown,
                    onClosed,
                    (net, reason) =>
                    {
                        if (_fallback != null && _fallback.IsInterstitialReady())
                        {
                            fallbackAttempted = true;
                            _analytics?.TrackNetworkFallback(placementId, AdFormat.Interstitial, net, _fallback.ProviderName, reason);
                            _analytics?.TrackAdRequest(placementId, AdFormat.Interstitial, _fallback.ProviderName);
                            fallbackStarted = _fallback.ShowInterstitial(placementId, onShown, onClosed, onFailed);
                            return;
                        }
                        onFailed?.Invoke(net, reason);
                    });
                if (primaryStarted) return true;
                if (fallbackAttempted) return fallbackStarted;
                return false;
            }

            if (_fallback != null && _fallback.IsInterstitialReady())
            {
                string primaryName = _primary != null ? _primary.ProviderName : "none";
                _analytics?.TrackNetworkFallback(placementId, AdFormat.Interstitial, primaryName, _fallback.ProviderName, "primary_not_ready");
                _analytics?.TrackAdRequest(placementId, AdFormat.Interstitial, _fallback.ProviderName);
                return _fallback.ShowInterstitial(placementId, onShown, onClosed, onFailed);
            }

            _primary?.WarmupInterstitial();
            onFailed?.Invoke(ActiveProviderName, "not_ready");
            return false;
        }

        public void ShowRewarded(
            string placementId,
            string requestNonce,
            string ssvUserId,
            Action<string> onStarted,
            Action<RewardedCallbackPayload> onFinished)
        {
            if (_primary != null && _primary.IsRewardedReady(placementId))
            {
                _analytics?.TrackAdRequest(placementId, AdFormat.Rewarded, _primary.ProviderName);
                _primary.ShowRewarded(
                    placementId,
                    requestNonce,
                    ssvUserId,
                    onStarted,
                    payload =>
                    {
                        // Fail over to secondary provider ONLY when primary failed to display before completion
                        // (never re-trigger if user intentionally dismissed/cancelled primary!).
                        bool canFailover = !payload.Result.Completed &&
                                           _fallback != null &&
                                           _fallback.IsRewardedReady(placementId) &&
                                           IsDisplayOrFillError(payload.Result.FailureReason);
                        if (canFailover)
                        {
                            _analytics?.TrackNetworkFallback(placementId, AdFormat.Rewarded, payload.Network, _fallback.ProviderName, payload.Result.FailureReason);
                            _analytics?.TrackAdRequest(placementId, AdFormat.Rewarded, _fallback.ProviderName);
                            _fallback.ShowRewarded(placementId, requestNonce, ssvUserId, onStarted, onFinished);
                            return;
                        }
                        onFinished?.Invoke(payload);
                    });
                return;
            }

            if (_fallback != null && _fallback.IsRewardedReady(placementId))
            {
                string primaryName = _primary != null ? _primary.ProviderName : "none";
                _analytics?.TrackNetworkFallback(placementId, AdFormat.Rewarded, primaryName, _fallback.ProviderName, "primary_not_ready");
                _analytics?.TrackAdRequest(placementId, AdFormat.Rewarded, _fallback.ProviderName);
                _fallback.ShowRewarded(placementId, requestNonce, ssvUserId, onStarted, onFinished);
                return;
            }

            onFinished?.Invoke(new RewardedCallbackPayload(
                AdRewardResult.Failed(EffectiveAvailability, "Rewarded ad is not ready right now."),
                placementId,
                requestNonce,
                ActiveProviderName));
        }

        private static bool IsDisplayOrFillError(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) return false;
            string lower = reason.ToLowerInvariant();
            return lower.Contains("not ready") ||
                   lower.Contains("could not be displayed") ||
                   lower.Contains("show_failed") ||
                   lower.Contains("unavailable") ||
                   lower.Contains("no fill");
        }
    }
}
