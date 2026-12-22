using System;
using System.Collections.Generic;

namespace LudoVibe
{
    public enum AdFormat
    {
        Banner = 0,
        Interstitial = 1,
        Rewarded = 2
    }

    /// <summary>
    /// Immutable specification for a single registered advertisement placement in LUDORA.
    /// Every Banner, Interstitial, and Rewarded placement must be declared in AdPlacementRegistry.
    /// </summary>
    public sealed class AdPlacementDefinition
    {
        public string PlacementId { get; }
        public AdFormat Format { get; }
        public bool EnabledByDefault { get; }
        public ScreenId[] EligibleScreens { get; }
        public bool AllowedDuringGameplay { get; }
        public bool SuppressedByNoAds { get; }
        public bool RequiresLiveOps { get; }
        public int RewardCooldownSeconds { get; }
        public int RequiredCompletions { get; }
        public string ProgressKey { get; }
        public string AdMobUnitKey { get; }
        public string UnityFallbackPlacementKey { get; }
        public string AnalyticsCategory { get; }
        public string RewardSummary { get; }

        public AdPlacementDefinition(
            string placementId,
            AdFormat format,
            bool enabledByDefault,
            ScreenId[] eligibleScreens,
            bool allowedDuringGameplay,
            bool suppressedByNoAds,
            bool requiresLiveOps,
            int rewardCooldownSeconds,
            int requiredCompletions,
            string progressKey,
            string adMobUnitKey,
            string unityFallbackPlacementKey,
            string analyticsCategory,
            string rewardSummary)
        {
            PlacementId = placementId ?? string.Empty;
            Format = format;
            EnabledByDefault = enabledByDefault;
            EligibleScreens = eligibleScreens ?? Array.Empty<ScreenId>();
            AllowedDuringGameplay = allowedDuringGameplay;
            SuppressedByNoAds = suppressedByNoAds;
            RequiresLiveOps = requiresLiveOps;
            RewardCooldownSeconds = Math.Max(0, rewardCooldownSeconds);
            RequiredCompletions = Math.Max(0, requiredCompletions);
            ProgressKey = progressKey ?? string.Empty;
            AdMobUnitKey = adMobUnitKey ?? string.Empty;
            UnityFallbackPlacementKey = unityFallbackPlacementKey ?? string.Empty;
            AnalyticsCategory = analyticsCategory ?? string.Empty;
            RewardSummary = rewardSummary ?? string.Empty;
        }

        public bool IsEligibleOnScreen(ScreenId screen)
        {
            if (EligibleScreens == null || EligibleScreens.Length == 0) return false;
            for (int i = 0; i < EligibleScreens.Length; i++)
                if (EligibleScreens[i] == screen) return true;
            return false;
        }
    }

    /// <summary>
    /// Single source of truth for all LUDORA ad placements (1 Banner, 8 Interstitials, 14 Rewarded placements).
    /// Supports per-placement runtime enable/disable overrides without mutating immutable catalog definitions.
    /// </summary>
    public sealed class AdPlacementRegistry
    {
        // Canonical Banner Placement
        public const string BannerMenuBottom = "menu_bottom_banner";

        // Canonical Interstitial Placements
        public const string InterPostMatchExit    = "inter_post_match_exit";
        public const string InterPostMatchRematch = "inter_post_match_rematch";
        public const string InterModeLaunch       = "inter_mode_launch";
        public const string InterMenuNav          = "inter_menu_nav";
        public const string InterPopupOpen        = "inter_popup_open";
        public const string InterRewardCollect    = "inter_reward_collect";
        public const string InterRenewNoAdsClose  = "inter_renew_noads_close";
        public const string InterCosmeticEquip    = "inter_cosmetic_equip";

        // Canonical 12 Existing Rewarded Placements + 2 Ad-Based GET Shop Placements
        public const string RewUnlockSkin       = "unlock_skin";
        public const string RewChristmasSale    = "christmas_sale";
        public const string RewRemoveAds16h     = "remove_ads_16h";
        public const string RewRemoveAds5d      = "remove_ads_5d";
        public const string RewRemoveAds15d     = "remove_ads_15d";
        public const string RewShopFreeCoins    = "shop_free_coins";
        public const string RewShopPack6k       = "shop_pack_6k";
        public const string RewShopPack15k      = "shop_pack_15k";
        public const string RewShopPack50k      = "shop_pack_50k";
        public const string RewRewardRush       = "reward_rush";
        public const string RewMatchSetup500    = "match_setup_500";
        public const string RewVictoryDouble    = "victory_double";
        public const string RewShopStarterPack  = "shop_starter_pack";
        public const string RewShopCoinChest50k = "shop_coin_chest_50k";

        private static readonly ScreenId[] MenuScreens = { ScreenId.Lobby, ScreenId.Inventory, ScreenId.Shop };
        private static readonly ScreenId[] AllScreens  = { ScreenId.Lobby, ScreenId.Inventory, ScreenId.Shop, ScreenId.Ludo, ScreenId.SnakeLadder };
        private static readonly ScreenId[] GameplayScreens = { ScreenId.Ludo, ScreenId.SnakeLadder };

        private readonly Dictionary<string, AdPlacementDefinition> _definitions =
            new Dictionary<string, AdPlacementDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> _enabledOverrides =
            new Dictionary<string, bool>(StringComparer.Ordinal);

        public IReadOnlyCollection<AdPlacementDefinition> All => _definitions.Values;

        public AdPlacementRegistry()
        {
            RegisterDefaults();
        }

        private void Register(AdPlacementDefinition def)
        {
            _definitions[def.PlacementId] = def;
        }

        private void RegisterDefaults()
        {
            // 1. Banner (Lobby / Inventory / Shop only — never during active gameplay)
            Register(new AdPlacementDefinition(
                BannerMenuBottom, AdFormat.Banner, true, MenuScreens,
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "BannerAdUnitId", unityFallbackPlacementKey: "UnityAdsBannerPlacementId",
                analyticsCategory: "menu_banner", rewardSummary: "None (menu bottom adaptive banner)"));

            // 2. Interstitials (Policy-governed natural breaks; micro-action triggers disabled by default)
            Register(new AdPlacementDefinition(
                InterPostMatchExit, AdFormat.Interstitial, true, AllScreens,
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "post_match", rewardSummary: "None (post-match exit to Lobby)"));

            Register(new AdPlacementDefinition(
                InterPostMatchRematch, AdFormat.Interstitial, true, GameplayScreens,
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "post_match", rewardSummary: "None (post-match PLAY AGAIN transition)"));

            Register(new AdPlacementDefinition(
                InterModeLaunch, AdFormat.Interstitial, true, new[] { ScreenId.Lobby },
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "mode_launch", rewardSummary: "None (Lobby mode selection)"));

            Register(new AdPlacementDefinition(
                InterMenuNav, AdFormat.Interstitial, true, MenuScreens,
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "menu_nav", rewardSummary: "None (Lobby / Inventory / Shop navigation)"));

            Register(new AdPlacementDefinition(
                InterPopupOpen, AdFormat.Interstitial, true, MenuScreens,
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "popup_open", rewardSummary: "None (non-rewarded popup launch)"));

            Register(new AdPlacementDefinition(
                InterRewardCollect, AdFormat.Interstitial, true, MenuScreens,
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "reward_collect", rewardSummary: "None (free-reward collect transition only)"));

            // Registered for explicit policy auditability, disabled by default for Google AdMob UX compliance
            Register(new AdPlacementDefinition(
                InterRenewNoAdsClose, AdFormat.Interstitial, false, MenuScreens,
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "modal_close", rewardSummary: "None (disabled by policy — no ad on dismiss X)"));

            Register(new AdPlacementDefinition(
                InterCosmeticEquip, AdFormat.Interstitial, false, new[] { ScreenId.Inventory, ScreenId.Lobby },
                allowedDuringGameplay: false, suppressedByNoAds: true, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 0, progressKey: string.Empty,
                adMobUnitKey: "InterstitialAdUnitId", unityFallbackPlacementKey: "UnityAdsInterstitialPlacementId",
                analyticsCategory: "cosmetic_equip", rewardSummary: "None (disabled by policy — micro-action)"));

            // 3. All 12 Existing Rewarded Placements + 2 Ad-Based GET Placements (14 Total)
            Register(new AdPlacementDefinition(
                RewUnlockSkin, AdFormat.Rewarded, true, new[] { ScreenId.Inventory, ScreenId.Lobby },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 5, progressKey: "t_*|d_*",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "cosmetic_unlock", rewardSummary: "Unlock & equip locked Token (16) or Dice (4) after 5 ads"));

            Register(new AdPlacementDefinition(
                RewChristmasSale, AdFormat.Rewarded, true, MenuScreens,
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: true,
                rewardCooldownSeconds: 0, requiredCompletions: 10, progressKey: "christmas_sale",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "special_bundle", rewardSummary: "Holiday Lantern + Christmas Dice + Festive Flame + 3D No-Ads + 6,000 Coins (10 ads)"));

            Register(new AdPlacementDefinition(
                RewRemoveAds16h, AdFormat.Rewarded, true, new[] { ScreenId.Shop },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 5, progressKey: "noads_16h",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "no_ads_pass", rewardSummary: "16 Hours No-Ads (5 ads)"));

            Register(new AdPlacementDefinition(
                RewRemoveAds5d, AdFormat.Rewarded, true, new[] { ScreenId.Shop, ScreenId.Lobby },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 15, progressKey: "noads_5d",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "no_ads_pass", rewardSummary: "5 Days (120h) No-Ads (15 ads, shared with Renew No-Ads)"));

            Register(new AdPlacementDefinition(
                RewRemoveAds15d, AdFormat.Rewarded, true, new[] { ScreenId.Shop },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 30, progressKey: "noads_15d",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "no_ads_pass", rewardSummary: "15 Days (360h) No-Ads (30 ads)"));

            Register(new AdPlacementDefinition(
                RewShopFreeCoins, AdFormat.Rewarded, true, new[] { ScreenId.Shop },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 120, requiredCompletions: 1, progressKey: string.Empty,
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "free_coins", rewardSummary: "+200 / +500 / +600 Coins (1 ad, 2m UTC cooldown)"));

            Register(new AdPlacementDefinition(
                RewShopPack6k, AdFormat.Rewarded, true, new[] { ScreenId.Shop },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 5, progressKey: "coin_pack_6k",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "coin_pack", rewardSummary: "+9,000 Coins (6K + 3K Extra, 5 ads)"));

            Register(new AdPlacementDefinition(
                RewShopPack15k, AdFormat.Rewarded, true, new[] { ScreenId.Shop },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 10, progressKey: "coin_pack_15k",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "coin_pack", rewardSummary: "+22,500 Coins (15K + 7.5K Extra, 10 ads)"));

            Register(new AdPlacementDefinition(
                RewShopPack50k, AdFormat.Rewarded, true, new[] { ScreenId.Shop },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 20, progressKey: "coin_pack_50k",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "coin_pack", rewardSummary: "+75,000 Coins (50K + 25K Extra, 20 ads)"));

            Register(new AdPlacementDefinition(
                RewRewardRush, AdFormat.Rewarded, true, new[] { ScreenId.Lobby },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: true,
                rewardCooldownSeconds: 0, requiredCompletions: 1, progressKey: "reward_rush_tier_ads",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "reward_rush", rewardSummary: "Unlock Reward Rush tiers matching 1/2/3 ad chips (+1,200 / +1,800 / +2,500 Coins, 12h UTC reset)"));

            Register(new AdPlacementDefinition(
                RewMatchSetup500, AdFormat.Rewarded, true, new[] { ScreenId.Lobby },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 900, requiredCompletions: 1, progressKey: string.Empty,
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "low_coin_bonus", rewardSummary: "+500 Coins when Coins < Entry Fee (1 ad, 15m UTC cooldown)"));

            Register(new AdPlacementDefinition(
                RewVictoryDouble, AdFormat.Rewarded, true, GameplayScreens,
                allowedDuringGameplay: true, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 1, progressKey: string.Empty,
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "victory_double", rewardSummary: "+100% Match Pot Bonus (1 ad, once per won MatchId)"));

            Register(new AdPlacementDefinition(
                RewShopStarterPack, AdFormat.Rewarded, true, new[] { ScreenId.Shop },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 15, progressKey: "starter_pack",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "starter_pack", rewardSummary: "+20,000 Coins + 3 Days (72h) No-Ads (15 ads)"));

            Register(new AdPlacementDefinition(
                RewShopCoinChest50k, AdFormat.Rewarded, true, new[] { ScreenId.Shop, ScreenId.Lobby },
                allowedDuringGameplay: false, suppressedByNoAds: false, requiresLiveOps: false,
                rewardCooldownSeconds: 0, requiredCompletions: 15, progressKey: "coin_chest_50k",
                adMobUnitKey: "RewardedAdUnitId", unityFallbackPlacementKey: "UnityAdsRewardedPlacementId",
                analyticsCategory: "special_chest", rewardSummary: "+50,000 Coins Special Chest (15 ads)"));
        }

        public bool TryGet(string placementId, out AdPlacementDefinition definition)
        {
            if (string.IsNullOrEmpty(placementId))
            {
                definition = null;
                return false;
            }
            return _definitions.TryGetValue(placementId, out definition);
        }

        public bool IsEnabled(string placementId)
        {
            if (!TryGet(placementId, out var def)) return false;
            return _enabledOverrides.TryGetValue(placementId, out bool over) ? over : def.EnabledByDefault;
        }

        public void SetPlacementEnabled(string placementId, bool enabled)
        {
            if (string.IsNullOrEmpty(placementId) || !_definitions.ContainsKey(placementId)) return;
            _enabledOverrides[placementId] = enabled;
        }

        public List<AdPlacementDefinition> GetByFormat(AdFormat format)
        {
            var result = new List<AdPlacementDefinition>();
            foreach (var def in _definitions.Values)
                if (def.Format == format) result.Add(def);
            return result;
        }
    }
}
