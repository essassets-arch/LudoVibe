using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LudoVibe.Tests
{
    public sealed class MonetizationAndAnalyticsTests
    {
        [Test]
        public void ReleaseConfig_BlocksGoogleTestIds()
        {
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.EnableAdsInRelease = true;
            cfg.AdMobAndroidAppId = LudoraMonetizationConfig.GoogleTestAndroidAppId;
            cfg.RewardedAdUnitId = LudoraMonetizationConfig.GoogleTestRewardedUnitId;
            cfg.BannerAdUnitId = LudoraMonetizationConfig.GoogleTestBannerUnitId;
            cfg.InterstitialAdUnitId = LudoraMonetizationConfig.GoogleTestInterstitialUnitId;

            Assert.IsFalse(cfg.HasValidProductionAdsConfig(out var errors));
            Assert.GreaterOrEqual(errors.Count, 4);
            Assert.IsFalse(cfg.CanRunRealAds(isDevelopmentBuild: false));
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void ReleaseConfig_AcceptsValidProductionIds()
        {
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.EnableAdsInRelease = true;
            cfg.AdMobAndroidAppId = "ca-app-pub-1234567890123456~1234567890";
            cfg.RewardedAdUnitId = "ca-app-pub-1234567890123456/2345678901";
            cfg.BannerAdUnitId = "ca-app-pub-1234567890123456/3456789012";
            cfg.InterstitialAdUnitId = "ca-app-pub-1234567890123456/4567890123";

            Assert.IsTrue(cfg.HasValidProductionAdsConfig(out var errors));
            Assert.IsEmpty(errors);
            Assert.IsTrue(cfg.CanRunRealAds(isDevelopmentBuild: false));
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void DevBuild_UsesGoogleSampleTestIds_WhenProdBlank()
        {
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.EnableAdsInRelease = false;
            cfg.UseTestAdsInDevelopmentBuilds = true;

            Assert.IsFalse(cfg.CanRunRealAds(isDevelopmentBuild: false));
            Assert.IsTrue(cfg.CanRunRealAds(isDevelopmentBuild: true));

            cfg.ResolveEffectiveIds(true, out string appId, out string banner, out string inter, out string rew, out bool usingTest);
            Assert.IsTrue(usingTest);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestAndroidAppId, appId);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestBannerUnitId, banner);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestInterstitialUnitId, inter);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestRewardedUnitId, rew);
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void AnalyticsSanitizer_EnforcesGA4Rules_AndStripsPiiKeys()
        {
            Assert.AreEqual("match_started", FirebaseAnalyticsService.SanitizeIdentifier("Match Started!", 40));
            Assert.AreEqual("ev_123_abc", FirebaseAnalyticsService.SanitizeIdentifier("123-ABC", 40));
            Assert.AreEqual(40, FirebaseAnalyticsService.SanitizeIdentifier(new string('a', 60), 40).Length);

            var props = new Dictionary<string, object>
            {
                ["mode"] = "VsComputer",
                ["entry_fee"] = 500,
                ["practice"] = false,
                ["email"] = "secret@example.com",
                ["token"] = "abc123",
                ["player_name"] = "Alice",
                ["fcm_token"] = "xyz"
            };

            string json = FirebaseAnalyticsService.BuildSanitizedParamsJson(props);
            Assert.IsTrue(json.Contains("\"mode\":\"VsComputer\""));
            Assert.IsTrue(json.Contains("\"entry_fee\":500"));
            Assert.IsTrue(json.Contains("\"practice\":false"));
            Assert.IsFalse(json.Contains("secret@example.com"));
            Assert.IsFalse(json.Contains("abc123"));
            Assert.IsFalse(json.Contains("Alice"));
            Assert.IsFalse(json.Contains("xyz"));
        }

        [Test]
        public void InterstitialCooldown_AndNoAds_EnforcedProperly()
        {
            var go = new GameObject("TestAdsSvc");
            var svc = go.AddComponent<AdMobMediatedAdService>();
            var t0 = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

            Assert.IsTrue(svc.CanShowInterstitialNow(120, isNoAdsActive: false, t0));
            Assert.IsFalse(svc.CanShowInterstitialNow(120, isNoAdsActive: true, t0));

            svc.MarkInterstitialShown(t0);
            Assert.IsFalse(svc.CanShowInterstitialNow(120, isNoAdsActive: false, t0.AddSeconds(60)));
            Assert.IsTrue(svc.CanShowInterstitialNow(120, isNoAdsActive: false, t0.AddSeconds(120)));

            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
