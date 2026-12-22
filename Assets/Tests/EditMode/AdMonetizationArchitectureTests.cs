using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LudoVibe.Tests
{
    public sealed class AdMonetizationArchitectureTests
    {
        private sealed class FakeAdNetworkAdapter : IAdNetworkAdapter
        {
            public string ProviderName { get; set; } = "admob";
            public ProviderAvailabilityStatus Availability { get; set; } = ProviderAvailabilityStatus.Available;
            public bool IsNativeBannerSupported { get; set; } = true;
            public bool CanRequestAds { get; set; } = true;
            public bool PrivacyOptionsRequired { get; set; }
            public bool IsFullScreenShowing { get; set; }

            public bool InterstitialReady { get; set; } = true;
            public bool RewardedReady { get; set; } = true;
            public bool BannerVisible { get; private set; }
            public int InterstitialShowCalls { get; private set; }
            public int RewardedShowCalls { get; private set; }
            public int WarmupCalls { get; private set; }
            public int RetryConsentCalls { get; private set; }

            public bool FailInterstitialShow { get; set; }
            public bool FailRewardedComplete { get; set; }
            public string RewardedFailureReason { get; set; } = "Watch the full ad to claim your reward.";
            public string ForcedToken { get; set; }
            public string OverrideReturnedPlacement { get; set; }
            public string OverrideReturnedNonce { get; set; }
            public bool FireDuplicateRewardedCallback { get; set; }
            public bool AutoCloseInterstitial { get; set; } = true;

            public bool IsInterstitialReady() => Availability != ProviderAvailabilityStatus.Unavailable && InterstitialReady;
            public bool IsRewardedReady(string placement) => Availability != ProviderAvailabilityStatus.Unavailable && RewardedReady;
            public void WarmupInterstitial() => WarmupCalls++;
            public void SetBannerVisible(bool visible) => BannerVisible = visible;
            public void ShowPrivacyOptionsForm() { }
            public void RetryConsentIfNeeded() => RetryConsentCalls++;

            public bool ShowInterstitial(
                string placementId,
                Action<string> onShown,
                Action<string> onClosed,
                Action<string, string> onFailed)
            {
                InterstitialShowCalls++;
                if (FailInterstitialShow || !IsInterstitialReady())
                {
                    onFailed?.Invoke(ProviderName, "show_failed");
                    return false;
                }
                onShown?.Invoke(ProviderName);
                if (AutoCloseInterstitial)
                    onClosed?.Invoke(ProviderName);
                return true;
            }

            public void ShowRewarded(
                string placementId,
                string requestNonce,
                string ssvUserId,
                Action<string> onStarted,
                Action<RewardedCallbackPayload> onFinished)
            {
                RewardedShowCalls++;
                if (!IsRewardedReady(placementId))
                {
                    onFinished?.Invoke(new RewardedCallbackPayload(
                        AdRewardResult.Failed(ProviderAvailabilityStatus.Unavailable, "Rewarded ad not ready"),
                        placementId, requestNonce, ProviderName));
                    return;
                }
                onStarted?.Invoke(ProviderName);
                var result = FailRewardedComplete
                    ? AdRewardResult.Failed(Availability, RewardedFailureReason)
                    : AdRewardResult.Success(Availability, string.IsNullOrEmpty(ForcedToken) ? $"tok_{Guid.NewGuid():N}" : ForcedToken);

                var payload = new RewardedCallbackPayload(
                    result,
                    OverrideReturnedPlacement ?? placementId,
                    OverrideReturnedNonce ?? requestNonce,
                    ProviderName);

                onFinished?.Invoke(payload);
                if (FireDuplicateRewardedCallback)
                    onFinished?.Invoke(payload);
            }
        }

        private DateTime _fakeUtc;
        private ScreenId _screen;
        private GameRunState _runState;
        private bool _forceUpdate;
        private bool _liveOps;

        [SetUp]
        public void SetUp()
        {
            _fakeUtc = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            _screen = ScreenId.Lobby;
            _runState = GameRunState.Title;
            _forceUpdate = false;
            _liveOps = true;
        }

        private (AdManager mgr, GameStateManager state, GameplayAnalytics ga, LudoraMonetizationConfig cfg) CreateManager(
            IAdNetworkAdapter primary,
            IAdNetworkAdapter fallback = null,
            bool isDev = false)
        {
            var state = new GameStateManager(usePlayerPrefs: false, utcNow: () => _fakeUtc);
            var ga = new GameplayAnalytics();
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.InterstitialCooldownSeconds = 60;
            cfg.PostRewardedInterstitialGraceSeconds = 45;
            cfg.DisableInterstitialCooldownInDevelopment = true;

            var mgr = new AdManager(
                cfg, state, ga, primary, isDev,
                getScreen: () => _screen,
                getRunState: () => _runState,
                getForceUpdate: () => _forceUpdate,
                getLiveOpsEnabled: () => _liveOps,
                getAnonymousUserId: () => "anon_player_1",
                utcNow: () => _fakeUtc,
                fallbackAdapter: fallback);

            return (mgr, state, ga, cfg);
        }

        [Test]
        public void PlacementRegistry_ContainsAll14Rewarded_1Banner_And8InterstitialPlacements()
        {
            var reg = new AdPlacementRegistry();
            string[] expectedRewarded =
            {
                AdPlacementRegistry.RewUnlockSkin,
                AdPlacementRegistry.RewChristmasSale,
                AdPlacementRegistry.RewRemoveAds16h,
                AdPlacementRegistry.RewRemoveAds5d,
                AdPlacementRegistry.RewRemoveAds15d,
                AdPlacementRegistry.RewShopFreeCoins,
                AdPlacementRegistry.RewShopPack6k,
                AdPlacementRegistry.RewShopPack15k,
                AdPlacementRegistry.RewShopPack50k,
                AdPlacementRegistry.RewRewardRush,
                AdPlacementRegistry.RewMatchSetup500,
                AdPlacementRegistry.RewVictoryDouble,
                AdPlacementRegistry.RewShopStarterPack,
                AdPlacementRegistry.RewShopCoinChest50k
            };

            Assert.AreEqual(14, reg.GetByFormat(AdFormat.Rewarded).Count);
            Assert.AreEqual(1, reg.GetByFormat(AdFormat.Banner).Count);
            Assert.AreEqual(8, reg.GetByFormat(AdFormat.Interstitial).Count);

            foreach (string id in expectedRewarded)
            {
                Assert.IsTrue(reg.TryGet(id, out var def), $"Missing registered Rewarded placement: {id}");
                Assert.AreEqual(AdFormat.Rewarded, def.Format);
                Assert.IsNotEmpty(def.EligibleScreens);
                Assert.IsNotEmpty(def.AnalyticsCategory);
                Assert.IsNotEmpty(def.RewardSummary);
                Assert.IsFalse(def.SuppressedByNoAds, $"Opt-in rewarded placement {id} must stay available during No-Ads");
            }

            // Policy-disabled micro-action interstitials must remain registered but disabled by default
            Assert.IsFalse(reg.IsEnabled(AdPlacementRegistry.InterRenewNoAdsClose));
            Assert.IsFalse(reg.IsEnabled(AdPlacementRegistry.InterCosmeticEquip));
        }

        [TestCase(AdPlacementRegistry.RewUnlockSkin,       ScreenId.Inventory, GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewChristmasSale,    ScreenId.Lobby,     GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewRemoveAds16h,     ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewRemoveAds5d,      ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewRemoveAds15d,     ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewShopFreeCoins,    ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewShopPack6k,       ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewShopPack15k,      ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewShopPack50k,      ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewRewardRush,       ScreenId.Lobby,     GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewMatchSetup500,    ScreenId.Lobby,     GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewVictoryDouble,    ScreenId.Ludo,      GameRunState.Ended)]
        [TestCase(AdPlacementRegistry.RewShopStarterPack,  ScreenId.Shop,      GameRunState.Title)]
        [TestCase(AdPlacementRegistry.RewShopCoinChest50k, ScreenId.Shop,      GameRunState.Title)]
        public void EveryRegisteredRewardedPlacement_VerifiesOnce_RejectsFailuresDuplicatesReplaysAndNeverSubstitutesInterstitial(
            string placementId,
            ScreenId eligibleScreen,
            GameRunState runState)
        {
            _screen = eligibleScreen;
            _runState = runState;

            var primary = new FakeAdNetworkAdapter { ProviderName = "admob" };
            var (mgr, _, ga, cfg) = CreateManager(primary);

            // 1. Successful verified completion (even if native fires duplicate callback -> only 1 outcome!)
            primary.FireDuplicateRewardedCallback = true;
            primary.ForcedToken = $"unique_tok_{placementId}";
            int callbackCount = 0;
            VerifiedRewardOutcome lastOutcome = default;
            mgr.RequestRewarded(placementId, o => { callbackCount++; lastOutcome = o; });
            Assert.AreEqual(1, callbackCount, "Duplicate native callback must invoke outcome exactly once");
            Assert.IsTrue(lastOutcome.Verified);
            Assert.AreEqual(placementId, lastOutcome.PlacementId);
            Assert.IsNotEmpty(lastOutcome.TransactionId);
            mgr.RecordRewardGranted(placementId, lastOutcome.Network, "test_reward");
            Assert.AreEqual(0, primary.InterstitialShowCalls, "Rewarded request must never trigger Interstitial");

            // 2. Replaying the exact same provider token on a fresh request MUST be rejected!
            primary.FireDuplicateRewardedCallback = false;
            VerifiedRewardOutcome replayOutcome = default;
            mgr.RequestRewarded(placementId, o => replayOutcome = o);
            Assert.IsFalse(replayOutcome.Verified, "Replayed token must be rejected");
            StringAssert.Contains("Replayed", replayOutcome.FailureReason);

            // 3. User cancellation / early skip -> rejected!
            primary.ForcedToken = $"fresh_tok_{placementId}_cancel";
            primary.FailRewardedComplete = true;
            primary.RewardedFailureReason = "User cancelled ad";
            VerifiedRewardOutcome cancelOutcome = default;
            mgr.RequestRewarded(placementId, o => cancelOutcome = o);
            Assert.IsFalse(cancelOutcome.Verified);

            // 4. Placement mismatch on callback -> rejected!
            primary.FailRewardedComplete = false;
            primary.ForcedToken = $"fresh_tok_{placementId}_mismatch";
            primary.OverrideReturnedPlacement = "wrong_placement";
            VerifiedRewardOutcome mismatchOutcome = default;
            mgr.RequestRewarded(placementId, o => mismatchOutcome = o);
            Assert.IsFalse(mismatchOutcome.Verified);
            StringAssert.Contains("mismatch", mismatchOutcome.FailureReason.ToLowerInvariant());
            primary.OverrideReturnedPlacement = null;

            // 5. Network unavailable -> rejected & NEVER substitutes Interstitial!
            primary.RewardedReady = false;
            primary.InterstitialReady = true;
            VerifiedRewardOutcome unavailOutcome = default;
            mgr.RequestRewarded(placementId, o => unavailOutcome = o);
            Assert.IsFalse(unavailOutcome.Verified);
            Assert.AreEqual(0, primary.InterstitialShowCalls, "Unavailable Rewarded must NEVER substitute an Interstitial");

            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void AdNetworkRouter_PrimaryFirst_NeverDualLoads_AndFallsBackToUnityOnFailure()
        {
            _screen = ScreenId.Shop;
            var admob = new FakeAdNetworkAdapter { ProviderName = "admob", RewardedReady = true, InterstitialReady = true };
            var unity = new FakeAdNetworkAdapter { ProviderName = "unity_fallback", RewardedReady = true, InterstitialReady = true };
            var (mgr, _, ga, cfg) = CreateManager(admob, unity);

            // 1. Primary AdMob ready -> Unity Ads is NOT called at all (zero simultaneous requests!)
            VerifiedRewardOutcome ok1 = default;
            mgr.RequestRewarded(AdPlacementRegistry.RewShopFreeCoins, o => ok1 = o);
            Assert.IsTrue(ok1.Verified);
            Assert.AreEqual("admob", ok1.Network);
            Assert.AreEqual(1, admob.RewardedShowCalls);
            Assert.AreEqual(0, unity.RewardedShowCalls, "Unity fallback must not be called when AdMob succeeds");

            // 2. AdMob fails to fill -> automatically routes to Unity Ads fallback & emits ad_network_fallback!
            admob.RewardedReady = false;
            VerifiedRewardOutcome ok2 = default;
            mgr.RequestRewarded(AdPlacementRegistry.RewShopFreeCoins, o => ok2 = o);
            Assert.IsTrue(ok2.Verified);
            Assert.AreEqual("unity_fallback", ok2.Network);
            Assert.AreEqual(1, unity.RewardedShowCalls);
            Assert.AreEqual(1, mgr.Analytics.Summary.NetworkFallbacks);
            Assert.IsTrue(ga.Log.Any(e => e.EventName == MonetizationAnalytics.EventAdNetworkFallback));

            // 3. Both networks unavailable -> fails closed cleanly
            admob.RewardedReady = false;
            unity.RewardedReady = false;
            VerifiedRewardOutcome failBoth = default;
            mgr.RequestRewarded(AdPlacementRegistry.RewShopFreeCoins, o => failBoth = o);
            Assert.IsFalse(failBoth.Verified);

            // 4. Interstitial fallback: AdMob fails to show -> Unity shows cleanly
            _fakeUtc = _fakeUtc.AddSeconds(120); // clear post-rewarded grace window
            admob.InterstitialReady = true;
            admob.FailInterstitialShow = true;
            unity.InterstitialReady = true;
            bool completed = false;
            Assert.IsTrue(mgr.TryShowInterstitial(AdPlacementRegistry.InterMenuNav, () => completed = true));
            Assert.IsTrue(completed);
            Assert.AreEqual(1, unity.InterstitialShowCalls);
            Assert.AreEqual(_fakeUtc, mgr.LastInterstitialShownUtc);

            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void AdPolicyEngine_EnforcesGameplaySafety_CentralCooldown_PostRewardedGrace_NoAds_AndConsent()
        {
            var admob = new FakeAdNetworkAdapter { ProviderName = "admob" };
            var (mgr, _, _, cfg) = CreateManager(admob, isDev: false);

            // Banner allowed on Lobby/Inventory/Shop, strictly blocked during Ludo/Snake gameplay
            _screen = ScreenId.Lobby;
            _runState = GameRunState.Title;
            Assert.IsTrue(mgr.SyncBannerForCurrentState());
            Assert.IsTrue(admob.BannerVisible);

            _screen = ScreenId.Ludo;
            _runState = GameRunState.Playing;
            Assert.IsFalse(mgr.SyncBannerForCurrentState());
            Assert.IsFalse(admob.BannerVisible);

            // Interstitial strictly blocked during active gameplay
            Assert.IsFalse(mgr.TryShowInterstitial(AdPlacementRegistry.InterPostMatchRematch));
            Assert.AreEqual(0, admob.InterstitialShowCalls);

            // Return to Lobby -> Interstitial allowed and consumes 60s central cooldown
            _screen = ScreenId.Lobby;
            _runState = GameRunState.Title;
            Assert.IsTrue(mgr.TryShowInterstitial(AdPlacementRegistry.InterModeLaunch));
            Assert.AreEqual(1, admob.InterstitialShowCalls);

            // 59s later -> blocked by central 60s cooldown!
            _fakeUtc = _fakeUtc.AddSeconds(59);
            Assert.IsFalse(mgr.TryShowInterstitial(AdPlacementRegistry.InterMenuNav));
            Assert.AreEqual(1, admob.InterstitialShowCalls);

            // 60s later -> allowed again!
            _fakeUtc = _fakeUtc.AddSeconds(1);
            Assert.IsTrue(mgr.TryShowInterstitial(AdPlacementRegistry.InterMenuNav));
            Assert.AreEqual(2, admob.InterstitialShowCalls);

            // After watching a Rewarded Ad -> 45s Post-Rewarded Grace blocks immediate back-to-back Interstitial!
            _fakeUtc = _fakeUtc.AddSeconds(120);
            _screen = ScreenId.Shop;
            mgr.RequestRewarded(AdPlacementRegistry.RewShopFreeCoins, _ => { });
            Assert.IsFalse(mgr.TryShowInterstitial(AdPlacementRegistry.InterRewardCollect), "Post-rewarded grace must block immediate Interstitial");
            _fakeUtc = _fakeUtc.AddSeconds(45);
            Assert.IsTrue(mgr.TryShowInterstitial(AdPlacementRegistry.InterRewardCollect), "Interstitial allowed after 45s post-rewarded grace");

            // Consent denied -> blocks Banner, Interstitial, AND Rewarded
            _fakeUtc = _fakeUtc.AddSeconds(120);
            admob.CanRequestAds = false;
            Assert.IsFalse(mgr.SyncBannerForCurrentState());
            Assert.IsFalse(mgr.TryShowInterstitial(AdPlacementRegistry.InterMenuNav));
            Assert.IsFalse(mgr.IsRewardedReady(AdPlacementRegistry.RewShopFreeCoins));

            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void NoAdsEntitlement_AdditiveStacking_CorruptTickSafety_CloudMerge_AndMidSessionExpiry()
        {
            var admob = new FakeAdNetworkAdapter { ProviderName = "admob" };
            var (mgr, state, ga, cfg) = CreateManager(admob, isDev: false);

            // 1. Additive stacking: 16h + 72h + 120h = 208h
            Assert.IsTrue(mgr.NoAds.GrantHours(16.0, AdPlacementRegistry.RewRemoveAds16h, "tx_16h"));
            Assert.IsFalse(mgr.NoAds.GrantHours(16.0, AdPlacementRegistry.RewRemoveAds16h, "tx_16h"), "Duplicate txId must not stack twice");
            Assert.IsTrue(mgr.NoAds.GrantHours(72.0, AdPlacementRegistry.RewChristmasSale, "tx_72h"));
            Assert.IsTrue(mgr.NoAds.GrantHours(120.0, AdPlacementRegistry.RewRemoveAds5d, "tx_120h"));
            Assert.AreEqual(208.0, mgr.NoAds.RemainingTime.TotalHours, 0.01);
            Assert.IsFalse(mgr.SyncBannerForCurrentState(), "Banner must stay hidden while No-Ads active");
            Assert.IsFalse(mgr.TryShowInterstitial(AdPlacementRegistry.InterMenuNav), "Interstitial must stay blocked while No-Ads active");
            Assert.IsTrue(mgr.IsRewardedReady(AdPlacementRegistry.RewMatchSetup500), "Opt-in Rewarded stays permitted during No-Ads");

            // 2. Advance past 208h -> mid-session Tick fires no_ads_expired & reactivates banner!
            _fakeUtc = _fakeUtc.AddHours(209);
            Assert.IsTrue(mgr.Tick(), "Tick must detect mid-session No-Ads expiration");
            Assert.IsFalse(mgr.NoAds.IsActive);
            Assert.AreEqual(1, mgr.Analytics.Summary.NoAdsExpirations);
            Assert.IsTrue(ga.Log.Any(e => e.EventName == MonetizationAnalytics.EventNoAdsExpired));
            Assert.IsTrue(admob.BannerVisible, "Banner must automatically re-enable on mid-session expiry");

            // 3. Corrupted ticks (negative, pre-2020, long.MaxValue) fail safely without crashing!
            state.Data.NoAdsExpiryUtcTicks = long.MaxValue;
            mgr.NoAds.SanitizeCurrentState();
            Assert.IsFalse(mgr.NoAds.IsActive);
            Assert.AreEqual(0L, state.Data.NoAdsExpiryUtcTicks);

            state.Data.NoAdsExpiryUtcTicks = -999999;
            mgr.NoAds.SanitizeCurrentState();
            Assert.IsFalse(mgr.NoAds.IsActive);

            // Cloud Save merge keeps valid entitlement and rejects corrupt far-future remote tick
            var validLocal = new PlayerSaveData { NoAdsExpiryUtcTicks = DateTime.UtcNow.AddDays(5).Ticks };
            var corruptCloud = new PlayerSaveData { NoAdsExpiryUtcTicks = long.MaxValue };
            var merged = GameStateManager.MergeSaveData(validLocal, corruptCloud);
            Assert.AreEqual(validLocal.NoAdsExpiryUtcTicks, merged.NoAdsExpiryUtcTicks);

            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void DailyRewardsWeek2Reset_AndRewardRushChipCountsWith12hUtcReset()
        {
            var state = new GameStateManager(usePlayerPrefs: false, utcNow: () => _fakeUtc);

            // Complete full 7-day cycle
            for (int d = 1; d <= 7; d++)
            {
                Assert.IsTrue(state.TryClaimDailyDay(d, out _), $"Day {d} should succeed");
                _fakeUtc = _fakeUtc.AddHours(21);
            }
            Assert.AreEqual(7, state.Data.DailyClaimed.Count);

            // After 20h cooldown past Day 7 -> Week 2 Day 1 unlocks cleanly!
            Assert.AreEqual(1, state.GetNextClaimableDailyDay(out _));
            Assert.IsTrue(state.TryClaimDailyDay(1, out _), "Recurring Week 2 Day 1 must succeed after 20h cooldown");
            Assert.AreEqual(1, state.Data.DailyClaimed.Count);

            // Reward Rush: Tier 1 starts unlocked; Tier 2 requires 2 ads (matching 2 chips); Tier 3 requires 3 ads (matching 3 chips)
            state.RefreshRewardRushWindowIfNeeded(out TimeSpan rrRem);
            Assert.AreEqual(12.0, rrRem.TotalHours, 0.01);
            Assert.AreEqual(1, state.Data.RewardRushUnlocked);
            Assert.AreEqual(2, state.GetRewardRushNextTierRequiredAds());

            Assert.IsTrue(state.RecordRewardRushAdWatched(out bool unlocked1, out int cur1, out int req1));
            Assert.IsFalse(unlocked1);
            Assert.AreEqual(1, cur1);
            Assert.AreEqual(2, req1);
            Assert.AreEqual(1, state.Data.RewardRushUnlocked);

            Assert.IsTrue(state.RecordRewardRushAdWatched(out bool unlocked2, out _, out _));
            Assert.IsTrue(unlocked2);
            Assert.AreEqual(2, state.Data.RewardRushUnlocked);

            // Tier 3 requires 3 ads
            Assert.AreEqual(3, state.GetRewardRushNextTierRequiredAds());
            state.RecordRewardRushAdWatched(out bool u3a, out _, out _);
            state.RecordRewardRushAdWatched(out bool u3b, out _, out _);
            Assert.IsFalse(u3a || u3b);
            state.RecordRewardRushAdWatched(out bool u3c, out _, out _);
            Assert.IsTrue(u3c);
            Assert.AreEqual(3, state.Data.RewardRushUnlocked);

            // Advance 12h + 1s -> Reward Rush resets cleanly!
            _fakeUtc = _fakeUtc.AddHours(12).AddSeconds(1);
            Assert.IsTrue(state.RefreshRewardRushWindowIfNeeded(out _));
            Assert.AreEqual(1, state.Data.RewardRushUnlocked);
            Assert.AreEqual(0, state.Data.RewardRushCurrentTierAds);
            CollectionAssert.AreEqual(new[] { 0 }, state.Data.RewardRushClaimed);
        }

        [Test]
        public void MonetizationAnalytics_EmitsAll14RequiredEvents_AndAccurateOperationalSummary()
        {
            var ga = new GameplayAnalytics();
            var ma = new MonetizationAnalytics(ga, "release");

            ma.TrackAdRequest("shop_pack_6k", AdFormat.Rewarded, "admob");
            ma.TrackAdLoaded("shop_pack_6k", AdFormat.Rewarded, "admob");
            ma.TrackAdLoadFailed("shop_pack_6k", AdFormat.Rewarded, "admob", "no_fill");
            ma.TrackAdImpression("shop_pack_6k", AdFormat.Rewarded, "unity_fallback");
            ma.TrackAdOpened("shop_pack_6k", AdFormat.Rewarded, "unity_fallback");
            ma.TrackAdClosed("shop_pack_6k", AdFormat.Rewarded, "unity_fallback");
            ma.TrackRewardedStarted("shop_pack_6k", "unity_fallback");
            ma.TrackRewardedCompleted("shop_pack_6k", "unity_fallback");
            ma.TrackRewardVerified("shop_pack_6k", "unity_fallback");
            ma.TrackRewardGranted("shop_pack_6k", "unity_fallback", "coins_9000");
            ma.TrackRewardRejected("shop_pack_6k", "admob", "user_cancelled");
            ma.TrackNetworkFallback("shop_pack_6k", AdFormat.Rewarded, "admob", "unity_fallback", "no_fill");
            ma.TrackNoAdsActivated("remove_ads_16h", 16.0);
            ma.TrackNoAdsExpired();

            var emittedNames = new HashSet<string>(ga.Log.Select(r => r.EventName));
            foreach (string required in MonetizationAnalytics.AllEventNames)
                Assert.IsTrue(emittedNames.Contains(required), $"Missing required analytics event: {required}");

            Assert.AreEqual(1, ma.Summary.TotalRequests);
            Assert.AreEqual(1, ma.Summary.TotalImpressions);
            Assert.AreEqual(1, ma.Summary.RewardedCompleted);
            Assert.AreEqual(1, ma.Summary.RewardsGranted);
            Assert.AreEqual(1, ma.Summary.RewardsRejected);
            Assert.AreEqual(1, ma.Summary.NetworkFallbacks);
            Assert.AreEqual(1, ma.Summary.NoAdsActivations);
            Assert.AreEqual(1, ma.Summary.NoAdsExpirations);
            Assert.AreEqual(1, ma.Summary.ImpressionsByNetwork["unity_fallback"]);
        }
    }
}
