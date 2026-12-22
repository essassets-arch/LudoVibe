using System;

namespace LudoVibe
{
    /// <summary>
    /// Single centralized advertisement facade for LUDORA:
    /// IAdService -> AdManager -> AdPolicyEngine -> AdNetworkRouter -> RewardVerificationService
    ///            -> AdPlacementRegistry -> NoAdsEntitlementService -> MonetizationAnalytics.
    /// Zero UI screen or modal talks directly to AdMob, Unity Ads, or concrete SDK classes.
    /// </summary>
    public sealed class AdManager : IAdService
    {
        private readonly LudoraMonetizationConfig _config;
        private readonly Func<DateTime> _utcNow;
        private readonly Func<ScreenId> _getScreen;
        private readonly Func<GameRunState> _getRunState;
        private readonly Func<bool> _getForceUpdate;
        private readonly Func<bool> _getLiveOpsEnabled;
        private readonly Func<string> _getAnonymousUserId;
        private readonly bool _isDevelopmentBuild;

        private DateTime _lastInterstitialShownUtc = DateTime.MinValue;
        private DateTime _lastRewardedCompletedUtc = DateTime.MinValue;
        private bool _interstitialInFlight;
        private bool _rewardedInFlight;

        public AdPlacementRegistry Registry { get; }
        public AdPolicyEngine Policy { get; }
        public AdNetworkRouter Router { get; }
        public RewardVerificationService Verifier { get; }
        public NoAdsEntitlementService NoAds { get; }
        public MonetizationAnalytics Analytics { get; }

        public DateTime LastInterstitialShownUtc => _lastInterstitialShownUtc;
        public DateTime LastRewardedCompletedUtc => _lastRewardedCompletedUtc;

        // IAdService surface for full backward compatibility
        public string ProviderName => Router.ActiveProviderName;
        public ProviderAvailabilityStatus Availability => Router.EffectiveAvailability;
        public bool IsAdsEnabled => Availability != ProviderAvailabilityStatus.Unavailable;
        public bool PrivacyOptionsRequired => Router.PrivacyOptionsRequired;
        public bool ShouldReserveNativeBannerSpace => IsAdsEnabled && !NoAds.IsActive && Router.IsNativeBannerSupported;

        public AdManager(
            LudoraMonetizationConfig config,
            GameStateManager state,
            GameplayAnalytics gameplayAnalytics,
            IAdNetworkAdapter primaryAdapter,
            bool isDevelopmentBuild,
            Func<ScreenId> getScreen,
            Func<GameRunState> getRunState,
            Func<bool> getForceUpdate,
            Func<bool> getLiveOpsEnabled,
            Func<string> getAnonymousUserId = null,
            Func<DateTime> utcNow = null,
            IAdNetworkAdapter fallbackAdapter = null)
        {
            _config = config;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _getScreen = getScreen ?? (() => ScreenId.Lobby);
            _getRunState = getRunState ?? (() => GameRunState.Title);
            _getForceUpdate = getForceUpdate ?? (() => false);
            _getLiveOpsEnabled = getLiveOpsEnabled ?? (() => true);
            _getAnonymousUserId = getAnonymousUserId ?? (() => string.Empty);
            _isDevelopmentBuild = isDevelopmentBuild;

            string env = isDevelopmentBuild ? "development" : "release";
            Registry = new AdPlacementRegistry();
            Policy = new AdPolicyEngine(Registry);
            Analytics = new MonetizationAnalytics(gameplayAnalytics, env);
            NoAds = new NoAdsEntitlementService(state, _utcNow);
            Verifier = new RewardVerificationService(state, _utcNow);
            Router = new AdNetworkRouter(primaryAdapter, fallbackAdapter, Analytics);

            NoAds.OnActivated += (placementId, hours, _) =>
            {
                Analytics.TrackNoAdsActivated(placementId, hours);
                SyncBannerForCurrentState();
            };
            NoAds.OnExpired += () =>
            {
                Analytics.TrackNoAdsExpired();
                SyncBannerForCurrentState();
            };
        }

        public void SetServiceOverride(IAdService service)
        {
            if (service is IAdNetworkAdapter adapter)
                Router.SetPrimaryAdapter(adapter);
            else
                Router.SetPrimaryAdapter(new BasicAdServiceAdapter(service));
        }

        public AdPolicyContext BuildPolicyContext()
        {
            bool globalEnabled = Router.EffectiveAvailability != ProviderAvailabilityStatus.Unavailable;
            return new AdPolicyContext
            {
                IsDevelopmentBuild = _isDevelopmentBuild,
                GlobalAdsEnabled = globalEnabled,
                ConsentCanRequestAds = Router.CanRequestAds,
                IsNoAdsActive = NoAds.IsActive,
                IsForceUpdateRequired = _getForceUpdate(),
                LiveOpsEnabled = _getLiveOpsEnabled(),
                ActiveScreen = _getScreen(),
                RunState = _getRunState(),
                IsFullScreenAdShowing = _interstitialInFlight || _rewardedInFlight || Router.IsFullScreenShowing,
                LastInterstitialShownUtc = _lastInterstitialShownUtc,
                LastRewardedCompletedUtc = _lastRewardedCompletedUtc,
                InterstitialCooldownSeconds = _config != null ? _config.InterstitialCooldownSeconds : 60,
                PostRewardedGraceSeconds = _config != null ? _config.PostRewardedInterstitialGraceSeconds : 45,
                AllowZeroCooldownInDev = _config == null || _config.DisableInterstitialCooldownInDevelopment,
                NowUtc = _utcNow()
            };
        }

        public bool SyncBannerForCurrentState()
        {
            var decision = Policy.EvaluateBanner(AdPlacementRegistry.BannerMenuBottom, BuildPolicyContext());
            Router.SetBannerVisible(decision.Allowed);
            return decision.Allowed;
        }

        public void WarmupInterstitialForGameplay()
        {
            if (!IsAdsEnabled || NoAds.IsActive) return;
            Router.WarmupInterstitial();
        }

        public void ShowPrivacyOptionsForm() => Router.ShowPrivacyOptionsForm();

        public void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) return;
            Router.RetryConsentIfNeeded();
            Tick();
        }

        public bool Tick() => NoAds.Tick();

        public bool TryShowInterstitial(string placementId, Action onCompleted = null)
        {
            var ctx = BuildPolicyContext();
            var decision = Policy.EvaluateInterstitial(placementId, ctx);
            if (!decision.Allowed)
            {
                onCompleted?.Invoke();
                return false;
            }

            if (!Router.IsInterstitialReady())
            {
                Router.WarmupInterstitial();
                onCompleted?.Invoke();
                return false;
            }

            _interstitialInFlight = true;
            bool finished = false;
            void CompleteOnce()
            {
                if (finished) return;
                finished = true;
                _interstitialInFlight = false;
                SyncBannerForCurrentState();
                onCompleted?.Invoke();
            }

            bool started = Router.ShowInterstitial(
                placementId,
                onShown: net =>
                {
                    // Consume central Interstitial cooldown ONLY on confirmed display!
                    _lastInterstitialShownUtc = _utcNow();
                    Analytics.TrackAdOpened(placementId, AdFormat.Interstitial, net);
                },
                onClosed: net =>
                {
                    Analytics.TrackAdClosed(placementId, AdFormat.Interstitial, net);
                    CompleteOnce();
                },
                onFailed: (net, reason) =>
                {
                    Analytics.TrackAdLoadFailed(placementId, AdFormat.Interstitial, net, reason);
                    CompleteOnce();
                });

            if (!started)
            {
                CompleteOnce();
                return false;
            }
            return true;
        }

        public bool IsRewardedReady(string placementId)
        {
            var decision = Policy.EvaluateRewarded(placementId, BuildPolicyContext());
            return decision.Allowed && Router.IsRewardedReady(placementId);
        }

        public void ShowRewarded(string placement, Action<bool> onCompleted)
        {
            RequestRewarded(placement, outcome => onCompleted?.Invoke(outcome.Verified));
        }

        public void ShowRewardedVerified(string placement, Action<AdRewardResult> onCompleted)
        {
            RequestRewarded(placement, outcome =>
            {
                if (outcome.Verified)
                    onCompleted?.Invoke(AdRewardResult.Success(Availability, outcome.VerificationToken));
                else
                    onCompleted?.Invoke(AdRewardResult.Failed(Availability, outcome.FailureReason));
            });
        }

        /// <summary>
        /// Central entry point for every Rewarded Ad placement.
        /// Evaluates AdPolicyEngine, issues a placement-bound nonce ticket, routes via AdNetworkRouter,
        /// verifies via RewardVerificationService, emits standardized analytics, and invokes onOutcome ONCE.
        /// Never substitutes an Interstitial when Rewarded is unavailable.
        /// </summary>
        public void RequestRewarded(string placementId, Action<VerifiedRewardOutcome> onOutcome)
        {
            var ctx = BuildPolicyContext();
            var decision = Policy.EvaluateRewarded(placementId, ctx);
            if (!decision.Allowed)
            {
                string reason = MapBlockReasonToUserMessage(decision.Reason);
                Analytics.TrackRewardRejected(placementId, ProviderName, decision.Reason.ToString());
                onOutcome?.Invoke(VerifiedRewardOutcome.Reject(placementId, ProviderName, reason));
                return;
            }

            if (!Router.IsRewardedReady(placementId))
            {
                Analytics.TrackRewardRejected(placementId, ProviderName, "not_ready");
                onOutcome?.Invoke(VerifiedRewardOutcome.Reject(placementId, ProviderName, "Rewarded ads are currently unavailable."));
                return;
            }

            _rewardedInFlight = true;
            var ticket = Verifier.IssueTicket(placementId);
            string ssvUserId = _getAnonymousUserId != null ? _getAnonymousUserId() : string.Empty;
            bool settled = false;

            Router.ShowRewarded(
                placementId,
                ticket.RequestNonce,
                ssvUserId,
                onStarted: net =>
                {
                    Analytics.TrackAdOpened(placementId, AdFormat.Rewarded, net);
                    Analytics.TrackRewardedStarted(placementId, net);
                },
                onFinished: payload =>
                {
                    if (settled) return;
                    settled = true;
                    _rewardedInFlight = false;
                    Analytics.TrackAdClosed(placementId, AdFormat.Rewarded, payload.Network);

                    if (payload.Result.Completed)
                    {
                        _lastRewardedCompletedUtc = _utcNow();
                        Analytics.TrackRewardedCompleted(placementId, payload.Network);
                    }

                    var outcome = Verifier.VerifyAndConsume(
                        ticket,
                        payload.Result,
                        payload.ReturnedPlacement,
                        payload.ReturnedNonce,
                        payload.Network);

                    if (outcome.Verified)
                        Analytics.TrackRewardVerified(placementId, outcome.Network);
                    else
                        Analytics.TrackRewardRejected(placementId, outcome.Network, outcome.FailureReason);

                    SyncBannerForCurrentState();
                    onOutcome?.Invoke(outcome);
                });
        }

        public void RecordRewardGranted(string placementId, string network, string rewardType)
        {
            Analytics.TrackRewardGranted(placementId, network, rewardType);
        }

        private static string MapBlockReasonToUserMessage(AdBlockReason reason)
        {
            return reason switch
            {
                AdBlockReason.LiveOpsDisabled => "Live events are currently unavailable.",
                AdBlockReason.FullScreenAdInFlight => "Another ad is already playing.",
                AdBlockReason.ConsentNotGranted => "Please review privacy settings to watch reward videos.",
                _ => "Rewarded ads are currently unavailable."
            };
        }
    }
}
