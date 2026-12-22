using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace LudoVibe.Tests
{
    public sealed class PrivacyConsentTests
    {
        private sealed class SpyAnalyticsBridge : IAnalyticsBridge
        {
            public readonly List<(bool Analytics, bool Ads, bool AdPersonalization)> ConsentCalls = new();
            public readonly List<(string Name, string ParamsJson)> LoggedEvents = new();
            public readonly List<(string Key, string Value)> UserProperties = new();
            public int ResetCount { get; private set; }

            public void SetConsent(bool analyticsGranted, bool adsGranted, bool adPersonalizationGranted)
            {
                ConsentCalls.Add((analyticsGranted, adsGranted, adPersonalizationGranted));
            }

            public void ResetAnalyticsData()
            {
                ResetCount++;
            }

            public void LogEvent(string eventName, string paramsJson)
            {
                LoggedEvents.Add((eventName, paramsJson));
            }

            public void SetUserProperty(string propertyName, string value)
            {
                UserProperties.Add((propertyName, value));
            }
        }

        [Test]
        public void FirstLaunch_UnknownState_FailsClosedAndBlocksAllAnalytics()
        {
            var store = new InMemoryPrivacyConsentStore();
            var spy = new SpyAnalyticsBridge();
            var gameplay = new GameplayAnalytics();
            using var service = new FirebaseAnalyticsService(enabled: true, bridge: spy, allowAdConsentFlags: false);
            service.Attach(gameplay);

            var manager = new PrivacyConsentManager(store);
            Assert.AreEqual(AnalyticsConsentState.Unknown, manager.AnalyticsState);
            Assert.IsTrue(manager.NeedsUserDecision);
            Assert.IsFalse(manager.IsAnalyticsGranted);
            Assert.IsFalse(manager.WasCorruptStateDetected);

            manager.BindAnalyticsService(service);

            Assert.IsFalse(service.AnalyticsConsentGranted);
            Assert.IsFalse(service.AdsConsentGranted);
            Assert.IsFalse(service.AdPersonalizationGranted);
            Assert.AreEqual(1, spy.ConsentCalls.Count);
            Assert.AreEqual((false, false, false), spy.ConsentCalls[0]);
            Assert.AreEqual(0, spy.ResetCount, "Initial Unknown state must not call resetAnalyticsData unnecessarily.");

            gameplay.Track("match_started", "m1", new Dictionary<string, object> { ["mode"] = "VsComputer" });
            service.LogEvent("custom_event", new Dictionary<string, object> { ["step"] = 1 });
            service.SetUserProperty("edition", "free_v1");

            Assert.IsEmpty(spy.LoggedEvents, "No events may be sent while consent is Unknown.");
            Assert.IsEmpty(spy.UserProperties, "No user properties may be sent while consent is Unknown.");
        }

        [Test]
        public void ExplicitGrant_EnablesAnalyticsOnly_KeepsReleaseAdFlagsDenied_AndLogsAppOpenOnce()
        {
            var store = new InMemoryPrivacyConsentStore();
            var spy = new SpyAnalyticsBridge();
            var gameplay = new GameplayAnalytics();
            using var service = new FirebaseAnalyticsService(enabled: true, bridge: spy, allowAdConsentFlags: false);
            service.Attach(gameplay);

            var manager = new PrivacyConsentManager(store);
            manager.BindAnalyticsService(service);

            // Event fired before consent must be dropped and NEVER replayed after grant.
            gameplay.Track("pre_consent_event", "m0");
            Assert.IsEmpty(spy.LoggedEvents);

            manager.GrantAnalyticsConsent();

            Assert.AreEqual(AnalyticsConsentState.Granted, manager.AnalyticsState);
            Assert.IsTrue(manager.IsAnalyticsGranted);
            Assert.IsFalse(manager.NeedsUserDecision);
            Assert.IsTrue(service.AnalyticsConsentGranted);
            Assert.IsFalse(service.AdsConsentGranted, "Release Free-Only must keep AD_STORAGE denied even when analytics is granted.");
            Assert.IsFalse(service.AdPersonalizationGranted, "Release Free-Only must keep AD_PERSONALIZATION denied.");
            Assert.AreEqual((true, false, false), spy.ConsentCalls[spy.ConsentCalls.Count - 1]);
            Assert.AreEqual(1, spy.LoggedEvents.Count, "app_open should log once on grant (without replaying pre-consent events).");
            Assert.AreEqual("app_open", spy.LoggedEvents[0].Name);

            // Repeated LogAppOpenOnce must not duplicate app_open in the same session.
            Assert.IsFalse(service.LogAppOpenOnce());
            Assert.AreEqual(1, spy.LoggedEvents.Count);

            // Gameplay events now flow cleanly with PII keys stripped.
            gameplay.Track("match_completed", "m2", new Dictionary<string, object>
            {
                ["mode"] = "VsComputer",
                ["email"] = "private@example.com",
                ["awarded_coins"] = 500
            });
            Assert.AreEqual(2, spy.LoggedEvents.Count);
            Assert.AreEqual("match_completed", spy.LoggedEvents[1].Name);
            Assert.IsTrue(spy.LoggedEvents[1].ParamsJson.Contains("\"awarded_coins\":500"));
            Assert.IsFalse(spy.LoggedEvents[1].ParamsJson.Contains("private@example.com"));
        }

        [Test]
        public void ExplicitDeny_PersistsAndBlocksAllCollectionWithoutResettingOnFirstLaunch()
        {
            var store = new InMemoryPrivacyConsentStore();
            var spy = new SpyAnalyticsBridge();
            var gameplay = new GameplayAnalytics();
            using var service = new FirebaseAnalyticsService(enabled: true, bridge: spy, allowAdConsentFlags: false);
            service.Attach(gameplay);

            var manager = new PrivacyConsentManager(store);
            manager.BindAnalyticsService(service);
            manager.DenyAnalyticsConsent();

            Assert.AreEqual(AnalyticsConsentState.Denied, manager.AnalyticsState);
            Assert.IsFalse(manager.NeedsUserDecision);
            Assert.IsFalse(manager.IsAnalyticsGranted);
            Assert.IsFalse(service.AnalyticsConsentGranted);
            Assert.AreEqual((false, false, false), spy.ConsentCalls[spy.ConsentCalls.Count - 1]);
            Assert.AreEqual(0, spy.ResetCount, "Denying directly from Unknown does not need resetAnalyticsData.");

            gameplay.Track("match_started", "m3");
            service.SetUserProperty("edition", "free_v1");
            Assert.IsEmpty(spy.LoggedEvents);
            Assert.IsEmpty(spy.UserProperties);
        }

        [Test]
        public void ConsentWithdrawal_GrantedToDenied_DisablesCollectionAndResetsAnalyticsData()
        {
            var store = new InMemoryPrivacyConsentStore();
            var spy = new SpyAnalyticsBridge();
            var gameplay = new GameplayAnalytics();
            using var service = new FirebaseAnalyticsService(enabled: true, bridge: spy, allowAdConsentFlags: false);
            service.Attach(gameplay);

            var manager = new PrivacyConsentManager(store);
            manager.BindAnalyticsService(service);

            manager.GrantAnalyticsConsent();
            gameplay.Track("match_started", "m4");
            int eventsWhileGranted = spy.LoggedEvents.Count;
            Assert.AreEqual(2, eventsWhileGranted); // app_open + match_started
            Assert.AreEqual(0, spy.ResetCount);

            // Withdraw consent!
            manager.DenyAnalyticsConsent();

            Assert.AreEqual(AnalyticsConsentState.Denied, manager.AnalyticsState);
            Assert.IsFalse(service.AnalyticsConsentGranted);
            Assert.AreEqual((false, false, false), spy.ConsentCalls[spy.ConsentCalls.Count - 1]);
            Assert.AreEqual(1, spy.ResetCount, "Withdrawing previously granted consent must invoke resetAnalyticsData().");

            // Further events must be dropped.
            gameplay.Track("match_completed", "m4");
            service.LogEvent("after_withdraw");
            service.SetUserProperty("tier", "gold");
            Assert.AreEqual(eventsWhileGranted, spy.LoggedEvents.Count);
            Assert.IsEmpty(spy.UserProperties);

            // Re-granting later re-enables collection cleanly.
            manager.GrantAnalyticsConsent();
            Assert.AreEqual(AnalyticsConsentState.Granted, manager.AnalyticsState);
            Assert.IsTrue(service.AnalyticsConsentGranted);
            gameplay.Track("after_regrant", "m5");
            Assert.Greater(spy.LoggedEvents.Count, eventsWhileGranted);
        }

        [Test]
        public void RestartPersistence_RestoresGrantedDeniedAndUnknownConsistently()
        {
            var sharedStore = new InMemoryPrivacyConsentStore();
            var fixedNow = new DateTime(2026, 12, 21, 14, 0, 0, DateTimeKind.Utc);

            // Session 1: user grants consent.
            var session1Mgr = new PrivacyConsentManager(sharedStore, () => fixedNow);
            session1Mgr.GrantAnalyticsConsent();

            // Session 2 (app restart): new manager + new analytics service restore Granted automatically without prompting.
            var spy2 = new SpyAnalyticsBridge();
            using var svc2 = new FirebaseAnalyticsService(enabled: true, bridge: spy2, allowAdConsentFlags: false);
            var session2Mgr = new PrivacyConsentManager(sharedStore);
            Assert.AreEqual(AnalyticsConsentState.Granted, session2Mgr.AnalyticsState);
            Assert.IsFalse(session2Mgr.NeedsUserDecision);
            Assert.AreEqual(fixedNow.Ticks, session2Mgr.LastUpdatedUtcTicks);

            session2Mgr.BindAnalyticsService(svc2);
            Assert.IsTrue(svc2.AnalyticsConsentGranted);
            Assert.AreEqual((true, false, false), spy2.ConsentCalls[0]);
            Assert.AreEqual(1, spy2.LoggedEvents.Count);
            Assert.AreEqual("app_open", spy2.LoggedEvents[0].Name);

            // Session 2: user withdraws consent -> Session 3 restart must restore Denied and keep analytics OFF.
            session2Mgr.DenyAnalyticsConsent();
            Assert.AreEqual(1, spy2.ResetCount);

            var spy3 = new SpyAnalyticsBridge();
            using var svc3 = new FirebaseAnalyticsService(enabled: true, bridge: spy3, allowAdConsentFlags: false);
            var session3Mgr = new PrivacyConsentManager(sharedStore);
            Assert.AreEqual(AnalyticsConsentState.Denied, session3Mgr.AnalyticsState);
            Assert.IsFalse(session3Mgr.NeedsUserDecision);

            session3Mgr.BindAnalyticsService(svc3);
            Assert.IsFalse(svc3.AnalyticsConsentGranted);
            Assert.AreEqual((false, false, false), spy3.ConsentCalls[0]);
            Assert.IsEmpty(spy3.LoggedEvents);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("granted")]
        [TestCase("{bad json")]
        [TestCase("{\"SchemaVersion\":0,\"AnalyticsConsent\":\"granted\",\"UpdatedUtcTicks\":123}")]
        [TestCase("{\"SchemaVersion\":99,\"AnalyticsConsent\":\"granted\",\"UpdatedUtcTicks\":123}")]
        [TestCase("{\"SchemaVersion\":1,\"AnalyticsConsent\":\"yes\",\"UpdatedUtcTicks\":123}")]
        [TestCase("{\"SchemaVersion\":1,\"AnalyticsConsent\":\"true\",\"UpdatedUtcTicks\":123}")]
        [TestCase("{\"SchemaVersion\":1,\"AnalyticsConsent\":\"1\",\"UpdatedUtcTicks\":123}")]
        [TestCase("{\"SchemaVersion\":1,\"AnalyticsConsent\":\"GRANTED\",\"UpdatedUtcTicks\":123}")]
        [TestCase("{\"SchemaVersion\":1,\"AnalyticsConsent\":\"\",\"UpdatedUtcTicks\":123}")]
        public void CorruptOrInvalidPersistedConsent_AlwaysFailsClosedToUnknown(string corruptPayload)
        {
            var store = new InMemoryPrivacyConsentStore();
            store.SetString(PrivacyConsentManager.PrefsKey, corruptPayload);

            var spy = new SpyAnalyticsBridge();
            using var svc = new FirebaseAnalyticsService(enabled: true, bridge: spy, allowAdConsentFlags: false);
            var mgr = new PrivacyConsentManager(store);

            Assert.AreEqual(AnalyticsConsentState.Unknown, mgr.AnalyticsState);
            Assert.IsTrue(mgr.NeedsUserDecision);
            Assert.IsTrue(mgr.WasCorruptStateDetected);
            Assert.IsFalse(mgr.IsAnalyticsGranted);

            mgr.BindAnalyticsService(svc);
            Assert.IsFalse(svc.AnalyticsConsentGranted);
            Assert.AreEqual((false, false, false), spy.ConsentCalls[0]);

            svc.LogEvent("should_not_send");
            Assert.IsEmpty(spy.LoggedEvents);
        }

        [Test]
        public void DevAndReleaseParity_AdConsentNeverOverridesOrBypassesAnalyticsConsent()
        {
            // 1. Development mode (allowAdConsentFlags = true): UMP granting ads MUST NOT grant analytics!
            var devStore = new InMemoryPrivacyConsentStore();
            var devSpy = new SpyAnalyticsBridge();
            using var devSvc = new FirebaseAnalyticsService(enabled: true, bridge: devSpy, allowAdConsentFlags: true);
            var devMgr = new PrivacyConsentManager(devStore);
            devMgr.BindAnalyticsService(devSvc);

            devSvc.ApplyAdConsent(adsGranted: true, adPersonalizationGranted: true);
            Assert.IsFalse(devSvc.AnalyticsConsentGranted, "UMP ad consent must NEVER grant Firebase Analytics consent.");
            Assert.IsTrue(devSvc.AdsConsentGranted);
            Assert.AreEqual((false, true, true), devSpy.ConsentCalls[devSpy.ConsentCalls.Count - 1]);
            devSvc.LogEvent("blocked_despite_ump");
            Assert.IsEmpty(devSpy.LoggedEvents);

            // When user grants analytics, UMP later denying ads MUST NOT revoke analytics!
            devMgr.GrantAnalyticsConsent();
            Assert.IsTrue(devSvc.AnalyticsConsentGranted);
            devSvc.ApplyAdConsent(adsGranted: false, adPersonalizationGranted: false);
            Assert.IsTrue(devSvc.AnalyticsConsentGranted, "UMP revoking ads must NOT revoke independent analytics consent.");
            Assert.IsFalse(devSvc.AdsConsentGranted);
            Assert.AreEqual((true, false, false), devSpy.ConsentCalls[devSpy.ConsentCalls.Count - 1]);

            // 2. Release Free-Only mode (allowAdConsentFlags = false): ad flags are permanently locked false.
            var relStore = new InMemoryPrivacyConsentStore();
            var relSpy = new SpyAnalyticsBridge();
            using var relSvc = new FirebaseAnalyticsService(enabled: true, bridge: relSpy, allowAdConsentFlags: false);
            var relMgr = new PrivacyConsentManager(relStore);
            relMgr.BindAnalyticsService(relSvc);
            relMgr.GrantAnalyticsConsent();

            relSvc.ApplyAdConsent(adsGranted: true, adPersonalizationGranted: true);
            Assert.IsTrue(relSvc.AnalyticsConsentGranted);
            Assert.IsFalse(relSvc.AdsConsentGranted, "Release Free-Only must force AD_STORAGE=false.");
            Assert.IsFalse(relSvc.AdPersonalizationGranted, "Release Free-Only must force AD_PERSONALIZATION=false.");
            Assert.AreEqual((true, false, false), relSpy.ConsentCalls[relSpy.ConsentCalls.Count - 1]);
        }

        [Test]
        public void ConfigKillSwitchDisabled_PreventsCollectionEvenWhenUserGrants()
        {
            var store = new InMemoryPrivacyConsentStore();
            var spy = new SpyAnalyticsBridge();
            using var disabledSvc = new FirebaseAnalyticsService(enabled: false, bridge: spy, allowAdConsentFlags: false);
            var mgr = new PrivacyConsentManager(store);
            mgr.BindAnalyticsService(disabledSvc);

            mgr.GrantAnalyticsConsent();
            disabledSvc.LogEvent("blocked_by_killswitch");
            disabledSvc.SetUserProperty("edition", "free_v1");

            Assert.AreEqual(AnalyticsConsentState.Granted, mgr.AnalyticsState);
            Assert.IsFalse(disabledSvc.AnalyticsConsentGranted);
            Assert.IsEmpty(spy.ConsentCalls);
            Assert.IsEmpty(spy.LoggedEvents);
            Assert.IsEmpty(spy.UserProperties);
        }

        [Test]
        public void NoGameplayOrEconomyCoupling_ConsentStatesDoNotMutateLocalSaveOrGameState()
        {
            var store = new InMemoryPrivacyConsentStore();
            var state = new GameStateManager(usePlayerPrefs: false);
            int initialCoins = state.Data.Coins;

            var mgr = new PrivacyConsentManager(store);
            mgr.DenyAnalyticsConsent();
            Assert.AreEqual(initialCoins, state.Data.Coins);

            var txMgr = new MatchTransactionManager(state);
            Assert.IsTrue(txMgr.BeginMatchEntry(GameMode.VsComputer, 2, 100, out var tx, out _));
            Assert.IsTrue(txMgr.MarkMatchActive(tx.MatchId));
            Assert.IsTrue(txMgr.SettleMatch(tx.MatchId, localOwnerWon: true, out int awarded));
            Assert.AreEqual(200, awarded);
            Assert.AreEqual(initialCoins + 100, state.Data.Coins);

            mgr.GrantAnalyticsConsent();
            mgr.DenyAnalyticsConsent();
            Assert.AreEqual(initialCoins + 100, state.Data.Coins, "Toggling privacy consent must never alter coins or progression.");
        }
    }
}
