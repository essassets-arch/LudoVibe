using System;

namespace LudoVibe
{
    public enum AdBlockReason
    {
        None = 0,
        UnknownPlacement,
        PlacementDisabled,
        WrongFormat,
        ForceUpdateActive,
        AdsDisabledByConfig,
        ConsentNotGranted,
        NoAdsActive,
        IneligibleScreen,
        BlockedDuringGameplay,
        FullScreenAdInFlight,
        InterstitialCooldownActive,
        PostRewardedGraceActive,
        LiveOpsDisabled
    }

    public readonly struct AdPolicyDecision
    {
        public readonly bool Allowed;
        public readonly AdBlockReason Reason;

        public AdPolicyDecision(bool allowed, AdBlockReason reason)
        {
            Allowed = allowed;
            Reason = reason;
        }

        public static AdPolicyDecision Allow() => new AdPolicyDecision(true, AdBlockReason.None);
        public static AdPolicyDecision Deny(AdBlockReason reason) => new AdPolicyDecision(false, reason);
    }

    public struct AdPolicyContext
    {
        public bool IsDevelopmentBuild;
        public bool GlobalAdsEnabled;
        public bool ConsentCanRequestAds;
        public bool IsNoAdsActive;
        public bool IsForceUpdateRequired;
        public bool LiveOpsEnabled;
        public ScreenId ActiveScreen;
        public GameRunState RunState;
        public bool IsFullScreenAdShowing;
        public DateTime LastInterstitialShownUtc;
        public DateTime LastRewardedCompletedUtc;
        public int InterstitialCooldownSeconds;
        public int PostRewardedGraceSeconds;
        public bool AllowZeroCooldownInDev;
        public DateTime NowUtc;
    }

    /// <summary>
    /// Pure, stateless, centrally governed advertisement policy engine.
    /// Evaluates Banner, Interstitial, and Rewarded eligibility in strict fail-closed order.
    /// </summary>
    public sealed class AdPolicyEngine
    {
        public const int MinimumReleaseInterstitialCooldownSeconds = 30;
        private readonly AdPlacementRegistry _registry;

        public AdPolicyEngine(AdPlacementRegistry registry)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

        public static int ResolveEffectiveInterstitialCooldown(AdPolicyContext ctx)
        {
            if (ctx.IsDevelopmentBuild && ctx.AllowZeroCooldownInDev)
                return 0;
            return Math.Max(MinimumReleaseInterstitialCooldownSeconds, ctx.InterstitialCooldownSeconds);
        }

        public static int ResolveEffectivePostRewardedGrace(AdPolicyContext ctx)
        {
            if (ctx.IsDevelopmentBuild && ctx.AllowZeroCooldownInDev)
                return 0;
            return Math.Max(0, ctx.PostRewardedGraceSeconds);
        }

        public AdPolicyDecision EvaluateBanner(string placementId, AdPolicyContext ctx)
        {
            var common = EvaluateCommon(placementId, AdFormat.Banner, ctx, out var def);
            if (!common.Allowed) return common;

            if (def.SuppressedByNoAds && ctx.IsNoAdsActive)
                return AdPolicyDecision.Deny(AdBlockReason.NoAdsActive);

            if (IsGameplayScreen(ctx.ActiveScreen) || ctx.RunState == GameRunState.Playing || ctx.RunState == GameRunState.Paused)
                return AdPolicyDecision.Deny(AdBlockReason.BlockedDuringGameplay);

            if (!def.IsEligibleOnScreen(ctx.ActiveScreen))
                return AdPolicyDecision.Deny(AdBlockReason.IneligibleScreen);

            if (ctx.IsFullScreenAdShowing)
                return AdPolicyDecision.Deny(AdBlockReason.FullScreenAdInFlight);

            return AdPolicyDecision.Allow();
        }

        public AdPolicyDecision EvaluateInterstitial(string placementId, AdPolicyContext ctx)
        {
            var common = EvaluateCommon(placementId, AdFormat.Interstitial, ctx, out var def);
            if (!common.Allowed) return common;

            if (def.SuppressedByNoAds && ctx.IsNoAdsActive)
                return AdPolicyDecision.Deny(AdBlockReason.NoAdsActive);

            // Never interrupt active gameplay (Playing or Paused); post-match Ended transitions are allowed
            if (!def.AllowedDuringGameplay &&
                IsGameplayScreen(ctx.ActiveScreen) &&
                (ctx.RunState == GameRunState.Playing || ctx.RunState == GameRunState.Paused) &&
                placementId != AdPlacementRegistry.InterPostMatchExit)
            {
                return AdPolicyDecision.Deny(AdBlockReason.BlockedDuringGameplay);
            }

            if (!def.IsEligibleOnScreen(ctx.ActiveScreen))
                return AdPolicyDecision.Deny(AdBlockReason.IneligibleScreen);

            if (ctx.IsFullScreenAdShowing)
                return AdPolicyDecision.Deny(AdBlockReason.FullScreenAdInFlight);

            int cooldown = ResolveEffectiveInterstitialCooldown(ctx);
            if (cooldown > 0 && ctx.LastInterstitialShownUtc != DateTime.MinValue)
            {
                double elapsed = (ctx.NowUtc - ctx.LastInterstitialShownUtc).TotalSeconds;
                if (elapsed < cooldown)
                    return AdPolicyDecision.Deny(AdBlockReason.InterstitialCooldownActive);
            }

            int grace = ResolveEffectivePostRewardedGrace(ctx);
            if (grace > 0 && ctx.LastRewardedCompletedUtc != DateTime.MinValue)
            {
                double sinceReward = (ctx.NowUtc - ctx.LastRewardedCompletedUtc).TotalSeconds;
                if (sinceReward < grace)
                    return AdPolicyDecision.Deny(AdBlockReason.PostRewardedGraceActive);
            }

            return AdPolicyDecision.Allow();
        }

        public AdPolicyDecision EvaluateRewarded(string placementId, AdPolicyContext ctx)
        {
            var common = EvaluateCommon(placementId, AdFormat.Rewarded, ctx, out var def);
            if (!common.Allowed) return common;

            if (def.RequiresLiveOps && !ctx.LiveOpsEnabled)
                return AdPolicyDecision.Deny(AdBlockReason.LiveOpsDisabled);

            if (def.SuppressedByNoAds && ctx.IsNoAdsActive)
                return AdPolicyDecision.Deny(AdBlockReason.NoAdsActive);

            if (!def.AllowedDuringGameplay &&
                IsGameplayScreen(ctx.ActiveScreen) &&
                (ctx.RunState == GameRunState.Playing || ctx.RunState == GameRunState.Paused))
            {
                return AdPolicyDecision.Deny(AdBlockReason.BlockedDuringGameplay);
            }

            if (!def.IsEligibleOnScreen(ctx.ActiveScreen))
                return AdPolicyDecision.Deny(AdBlockReason.IneligibleScreen);

            if (ctx.IsFullScreenAdShowing)
                return AdPolicyDecision.Deny(AdBlockReason.FullScreenAdInFlight);

            return AdPolicyDecision.Allow();
        }

        private AdPolicyDecision EvaluateCommon(
            string placementId,
            AdFormat expectedFormat,
            AdPolicyContext ctx,
            out AdPlacementDefinition def)
        {
            if (!_registry.TryGet(placementId, out def))
                return AdPolicyDecision.Deny(AdBlockReason.UnknownPlacement);

            if (def.Format != expectedFormat)
                return AdPolicyDecision.Deny(AdBlockReason.WrongFormat);

            if (!_registry.IsEnabled(placementId))
                return AdPolicyDecision.Deny(AdBlockReason.PlacementDisabled);

            if (ctx.IsForceUpdateRequired)
                return AdPolicyDecision.Deny(AdBlockReason.ForceUpdateActive);

            if (!ctx.GlobalAdsEnabled)
                return AdPolicyDecision.Deny(AdBlockReason.AdsDisabledByConfig);

            if (!ctx.ConsentCanRequestAds)
                return AdPolicyDecision.Deny(AdBlockReason.ConsentNotGranted);

            return AdPolicyDecision.Allow();
        }

        private static bool IsGameplayScreen(ScreenId screen) =>
            screen == ScreenId.Ludo || screen == ScreenId.SnakeLadder;
    }
}
