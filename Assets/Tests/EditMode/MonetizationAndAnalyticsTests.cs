using System;
using System.Collections.Generic;
using System.IO;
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
            cfg.UnityAdsAndroidGameId = "800546376";

            Assert.IsTrue(cfg.HasValidProductionAdsConfig(out var errors));
            Assert.IsEmpty(errors);
            Assert.IsTrue(cfg.CanRunRealAds(isDevelopmentBuild: false));
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void DevBuild_AlwaysUsesGoogleSampleTestIds_EvenWhenProductionIdsConfigured()
        {
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.EnableAdsInRelease = true;
            cfg.UseTestAdsInDevelopmentBuilds = true;
            cfg.AdMobAndroidAppId = "ca-app-pub-9661048212416719~9957609312";
            cfg.BannerAdUnitId = "ca-app-pub-9661048212416719/9229659030";
            cfg.InterstitialAdUnitId = "ca-app-pub-9661048212416719/1295328691";
            cfg.RewardedAdUnitId = "ca-app-pub-9661048212416719/2041434150";
            cfg.UnityAdsAndroidGameId = "800546376";
            cfg.UnityAdsBannerPlacementId = "BP_Banner_Android";
            cfg.UnityAdsInterstitialPlacementId = "BP_Interstitial_Android";
            cfg.UnityAdsRewardedPlacementId = "BP_Rewarded_Android";

            Assert.IsTrue(cfg.CanRunRealAds(isDevelopmentBuild: false));
            Assert.IsTrue(cfg.CanRunRealAds(isDevelopmentBuild: true));

            // Development MUST stay on Google sample test IDs + Unity testMode=true (invalid-traffic policy safety)
            cfg.ResolveEffectiveIds(true, out string devAppId, out string devBanner, out string devInter, out string devRew, out bool devUsingTest);
            Assert.IsTrue(devUsingTest);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestAndroidAppId, devAppId);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestBannerUnitId, devBanner);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestInterstitialUnitId, devInter);
            Assert.AreEqual(LudoraMonetizationConfig.GoogleTestRewardedUnitId, devRew);

            cfg.ResolveEffectiveUnityFallback(true, out string devGameId, out string devUBanner, out string devUInter, out string devURew, out bool devUnityTest);
            Assert.IsTrue(devUnityTest);
            Assert.AreEqual("800546376", devGameId);
            Assert.AreEqual("BP_Banner_Android", devUBanner);
            Assert.AreEqual("BP_Interstitial_Android", devUInter);
            Assert.AreEqual("BP_Rewarded_Android", devURew);

            // Release MUST resolve to real production IDs + Unity testMode=false
            cfg.ResolveEffectiveIds(false, out string relAppId, out string relBanner, out string relInter, out string relRew, out bool relUsingTest);
            Assert.IsFalse(relUsingTest);
            Assert.AreEqual("ca-app-pub-9661048212416719~9957609312", relAppId);
            Assert.AreEqual("ca-app-pub-9661048212416719/9229659030", relBanner);
            Assert.AreEqual("ca-app-pub-9661048212416719/1295328691", relInter);
            Assert.AreEqual("ca-app-pub-9661048212416719/2041434150", relRew);

            cfg.ResolveEffectiveUnityFallback(false, out _, out _, out _, out _, out bool relUnityTest);
            Assert.IsFalse(relUnityTest);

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
        public void InterstitialCooldown_OnlyConsumedWhenActuallyShown_AndRespectsNoAds()
        {
            var go = new GameObject("TestAdsSvc");
            var svc = go.AddComponent<AdMobMediatedAdService>();
            var t0 = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
            DateTime fakeNow = t0;
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.InterstitialCooldownSeconds = 120;
            svc.Initialize(cfg, () => false, null, null, isDevelopmentBuild: true, utcNow: () => fakeNow);

            Assert.IsTrue(svc.CanShowInterstitialNow(120, isNoAdsActive: false, t0));
            Assert.IsFalse(svc.CanShowInterstitialNow(120, isNoAdsActive: true, t0));

            // Failed show MUST NOT start the 120-second cooldown
            svc.OnInterstitialFailed("{\"reason\":\"not_ready\"}");
            Assert.AreEqual(DateTime.MinValue, svc.LastInterstitialShownUtc);
            Assert.IsTrue(svc.CanShowInterstitialNow(120, isNoAdsActive: false, t0.AddSeconds(1)));

            // Confirmed show DOES start the cooldown
            svc.OnInterstitialShown("{\"network\":\"admob\"}");
            Assert.AreEqual(t0, svc.LastInterstitialShownUtc);
            Assert.IsFalse(svc.CanShowInterstitialNow(120, isNoAdsActive: false, t0.AddSeconds(60)));
            Assert.IsTrue(svc.CanShowInterstitialNow(120, isNoAdsActive: false, t0.AddSeconds(120)));

            // Unity Ads fallback show updates cooldown identically
            fakeNow = t0.AddSeconds(125);
            svc.OnInterstitialShown("{\"network\":\"unity_fallback\"}");
            Assert.AreEqual(fakeNow, svc.LastInterstitialShownUtc);
            Assert.IsFalse(svc.CanShowInterstitialNow(120, isNoAdsActive: false, fakeNow.AddSeconds(119)));
            Assert.IsTrue(svc.CanShowInterstitialNow(120, isNoAdsActive: false, fakeNow.AddSeconds(120)));

            UnityEngine.Object.DestroyImmediate(cfg);
            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void InterstitialCooldown_ZeroInDevelopment_SafeFloorInRelease()
        {
            var t0 = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.InterstitialCooldownSeconds = 45;
            cfg.DisableInterstitialCooldownInDevelopment = true;

            var devGo = new GameObject("TestDevAds");
            var devSvc = devGo.AddComponent<AdMobMediatedAdService>();
            devSvc.Initialize(cfg, () => false, null, null, isDevelopmentBuild: true, utcNow: () => t0);
            Assert.AreEqual(0, devSvc.ResolveEffectiveInterstitialCooldownSeconds(), "Dev APK should use 0s cooldown for button testing");
            devSvc.MarkInterstitialShown(t0);
            Assert.IsTrue(devSvc.CanShowInterstitialNow(0, isNoAdsActive: false, t0.AddSeconds(1), allowZeroCooldownInDev: true));
            Assert.IsFalse(devSvc.CanShowInterstitialNow(0, isNoAdsActive: true, t0.AddSeconds(1), allowZeroCooldownInDev: true), "No-Ads must still suppress ads even in Dev");

            var relGo = new GameObject("TestRelAds");
            var relSvc = relGo.AddComponent<AdMobMediatedAdService>();
            relSvc.Initialize(cfg, () => false, null, null, isDevelopmentBuild: false, utcNow: () => t0);
            Assert.AreEqual(45, relSvc.ResolveEffectiveInterstitialCooldownSeconds(), "Release AAB must enforce safe 45s cooldown");
            relSvc.MarkInterstitialShown(t0);
            Assert.IsFalse(relSvc.CanShowInterstitialNow(45, isNoAdsActive: false, t0.AddSeconds(44), allowZeroCooldownInDev: false));
            Assert.IsTrue(relSvc.CanShowInterstitialNow(45, isNoAdsActive: false, t0.AddSeconds(45), allowZeroCooldownInDev: false));

            UnityEngine.Object.DestroyImmediate(cfg);
            UnityEngine.Object.DestroyImmediate(devGo);
            UnityEngine.Object.DestroyImmediate(relGo);
        }

        [Test]
        public void InterstitialCompletionCallback_DeferredUntilCloseOrFail_NeverDoubleInvoked()
        {
            var go = new GameObject("TestInterstitialSeq");
            var svc = go.AddComponent<AdMobMediatedAdService>();
            var t0 = new DateTime(2026, 12, 21, 16, 0, 0, DateTimeKind.Utc);
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.InterstitialCooldownSeconds = 120;
            svc.Initialize(cfg, () => false, null, null, isDevelopmentBuild: true, utcNow: () => t0);

            // 1. When SDK isn't ready, TryShowPostMatchInterstitial invokes callback immediately (zero hang)
            int immediateCalls = 0;
            Assert.IsFalse(svc.TryShowPostMatchInterstitial(() => immediateCalls++));
            Assert.AreEqual(1, immediateCalls);

            // 2. When armed for a live interstitial show, callback waits until OnInterstitialClosed and runs once
            int closeCalls = 0;
            svc.ArmInterstitialCompletion(() => closeCalls++);
            svc.OnInterstitialShown("{\"network\":\"admob\"}");
            Assert.AreEqual(0, closeCalls, "Transition must wait until interstitial closes.");
            Assert.AreEqual(t0, svc.LastInterstitialShownUtc, "Cooldown starts on confirmed display.");

            svc.OnInterstitialClosed("{\"network\":\"admob\"}");
            svc.OnInterstitialClosed("{\"network\":\"admob\"}");
            Assert.AreEqual(1, closeCalls, "Completion callback must fire exactly once on close.");

            // 3. When a live show fails before displaying, callback resumes cleanly without consuming cooldown
            int failCalls = 0;
            var svc2Go = new GameObject("TestInterstitialFail");
            var svc2 = svc2Go.AddComponent<AdMobMediatedAdService>();
            svc2.Initialize(cfg, () => false, null, null, isDevelopmentBuild: true, utcNow: () => t0);
            svc2.ArmInterstitialCompletion(() => failCalls++);
            svc2.OnInterstitialFailed("{\"reason\":\"show_failed\"}");
            Assert.AreEqual(1, failCalls);
            Assert.AreEqual(DateTime.MinValue, svc2.LastInterstitialShownUtc, "Failed show must not consume cooldown.");

            UnityEngine.Object.DestroyImmediate(cfg);
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(svc2Go);
        }

        [Test]
        public void LiveAdsRelease_CurrentRepoAssets_PassAllAdMobAndUnityFallbackChecks()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var errors = new List<string>();

            var cfg = LudoraMonetizationConfig.LoadOrDefault();
            Assert.IsTrue(cfg.EnableAdsInRelease, "Release ads must be enabled for LUDORA live AdMob + Unity Ads fallback release.");
            Assert.IsTrue(cfg.UseTestAdsInDevelopmentBuilds, "Development builds must keep Google sample test ads enabled.");
            Assert.AreEqual("ca-app-pub-9661048212416719~9957609312", cfg.AdMobAndroidAppId);
            Assert.AreEqual("ca-app-pub-9661048212416719/9229659030", cfg.BannerAdUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/1295328691", cfg.InterstitialAdUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/2041434150", cfg.RewardedAdUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/9919924170", cfg.RewardedInterstitialAdUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/8846515652", cfg.NativeAdvancedAdUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/9912185317", cfg.AppOpenAdUnitId);
            Assert.AreEqual("800546376", cfg.UnityAdsAndroidGameId);
            Assert.AreEqual("BP_Banner_Android", cfg.UnityAdsBannerPlacementId);
            Assert.AreEqual("BP_Interstitial_Android", cfg.UnityAdsInterstitialPlacementId);
            Assert.AreEqual("BP_Rewarded_Android", cfg.UnityAdsRewardedPlacementId);

            string assetRaw = File.ReadAllText(Path.Combine(projectRoot, "Assets", "Resources", "LudoraMonetizationConfig.asset"));
            Assert.IsFalse(assetRaw.Contains("28a52e82"), "Private Unity Stats API Key must NEVER be stored in client assets.");

            string gradlePath = Path.Combine(projectRoot, "Assets", "Plugins", "Android", "mainTemplate.gradle");
            Assert.IsTrue(File.Exists(gradlePath));
            string gradle = File.ReadAllText(gradlePath);
            Assert.IsTrue(gradle.Contains("implementation 'com.google.android.gms:play-services-ads:"), "AdMob SDK must be packaged in Release.");
            Assert.IsTrue(gradle.Contains("implementation 'com.google.android.ump:user-messaging-platform:"), "UMP SDK must be packaged in Release.");
            Assert.IsTrue(gradle.Contains("implementation 'com.google.ads.mediation:unity:"), "Unity Ads Mediation adapter must be packaged in Release.");
            Assert.IsTrue(gradle.Contains("implementation 'com.unity3d.ads:unity-ads:"), "Unity Ads fallback SDK must be packaged in Release.");
            Assert.IsTrue(gradle.Contains("implementation 'com.google.firebase:firebase-analytics'"), "Firebase Analytics must remain intact.");
            Assert.IsTrue(gradle.Contains("implementation 'com.google.firebase:firebase-messaging'"), "ESS Push messaging must remain intact.");
            Assert.IsTrue(gradle.Contains("implementation 'com.google.firebase:firebase-appcheck-playintegrity'"), "Play Integrity App Check must remain intact.");
            Assert.IsTrue(gradle.Contains("implementation 'androidx.credentials:credentials:"), "Google Sign-In Credentials must remain intact.");

            string manifestPath = Path.Combine(projectRoot, "Assets", "Plugins", "Android", "AndroidManifest.xml");
            Assert.IsTrue(File.Exists(manifestPath));
            string manifest = File.ReadAllText(manifestPath);

            string proguardPath = Path.Combine(projectRoot, "Assets", "Plugins", "Android", "proguard-user.txt");
            Assert.IsTrue(File.Exists(proguardPath));
            string proguard = File.ReadAllText(proguardPath);
            Assert.IsTrue(proguard.Contains("-keep class com.ludovibe.analytics.**"), "Firebase Analytics bridge keep rule must remain intact.");
            Assert.IsTrue(proguard.Contains("-keep class com.ludovibe.auth.**"), "Google Sign-In bridge keep rule must remain intact.");
            Assert.IsTrue(proguard.Contains("-keep class com.ess.notifications.ESSAndroidNotificationBridge"), "ESS Push bridge keep rule must remain intact.");
            Assert.IsTrue(proguard.Contains("-keep class com.ludovibe.ads.**"), "Ads bridge keep rule must be present.");
            Assert.IsTrue(proguard.Contains("-keep class com.unity3d.ads.**"), "Unity Ads fallback keep rule must be present.");
            Assert.IsTrue(proguard.Contains("-keep class com.unity3d.services.**"), "Unity Ads BannerView keep rule must be present.");

            string bridgeTemplatePath = Path.Combine(projectRoot, "Assets", "Editor", "AndroidTemplates", "DebugOnly", "LudoraAdsBridge.java.txt");
            Assert.IsTrue(File.Exists(bridgeTemplatePath), "LudoraAdsBridge.java.txt template must exist.");
            string bridgeJava = File.ReadAllText(bridgeTemplatePath);
            Assert.IsTrue(bridgeJava.Contains("UnityAds.initialize"), "Bridge must initialize Unity Ads direct fallback.");
            Assert.IsTrue(bridgeJava.Contains("tryShowUnityInterstitialOnUiThread"), "Bridge must fail over Interstitials to Unity Ads.");
            Assert.IsTrue(bridgeJava.Contains("tryShowUnityRewardedOnUiThread"), "Bridge must fail over Rewarded ads to Unity Ads.");
            Assert.IsTrue(bridgeJava.Contains("showUnityFallbackBanner"), "Bridge must fail over Banners to Unity Ads.");
            Assert.IsTrue(bridgeJava.Contains("OnInterstitialShown"), "Bridge must notify C# when interstitial actually displays.");

            LudoraReleaseComplianceValidator.ValidateLiveAdsRelease(cfg, gradle, manifest, proguard, errors);
            Assert.IsEmpty(errors, "Unexpected Live Ads compliance errors:\n" + string.Join("\n", errors));
        }

        [Test]
        public void ReleaseCompliance_DetectsForbiddenImplementationAdSdksAndAdId_InFreeOnlyMode()
        {
            var errors = new List<string>();
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.EnableAdsInRelease = true;
            LudoraReleaseComplianceValidator.ValidateFreeOnlyReleaseConfig(cfg, errors);
            UnityEngine.Object.DestroyImmediate(cfg);

            LudoraReleaseComplianceValidator.ValidateGradleText(
                "dependencies {\n" +
                "  implementation 'com.google.android.gms:play-services-ads:25.5.0'\n" +
                "  releaseImplementation 'com.unity3d.ads:unity-ads:4.22.0'\n" +
                "}",
                errors);

            LudoraReleaseComplianceValidator.ValidateMainManifestText(
                "<manifest><uses-permission android:name=\"com.google.android.gms.permission.AD_ID\" />" +
                "<application><meta-data android:name=\"com.google.android.gms.ads.APPLICATION_ID\" android:value=\"test\" /></application></manifest>",
                errors);

            LudoraReleaseComplianceValidator.ValidateProguardText(
                "-keep class com.google.android.gms.ads.** { *; }\n-keep class com.ludovibe.ads.** { *; }",
                errors);

            Assert.GreaterOrEqual(errors.Count, 7, "Expected all Free-Only compliance violations to be detected.");
        }

        [Test]
        public void ReleaseCompliance_AllowsDebugImplementationAndToolsRemove_InFreeOnlyMode()
        {
            var errors = new List<string>();
            LudoraReleaseComplianceValidator.ValidateGradleText(
                "dependencies {\n" +
                "  implementation 'com.google.firebase:firebase-analytics'\n" +
                "  debugImplementation 'com.google.android.gms:play-services-ads:25.5.0'\n" +
                "  debugImplementation 'com.google.android.ump:user-messaging-platform:4.0.0'\n" +
                "  debugImplementation 'com.google.ads.mediation:unity:4.22.0.0'\n" +
                "  debugImplementation 'com.unity3d.ads:unity-ads:4.22.0'\n" +
                "}",
                errors);

            LudoraReleaseComplianceValidator.ValidateMainManifestText(
                "<manifest xmlns:tools=\"http://schemas.android.com/tools\">" +
                "<uses-permission android:name=\"android.permission.POST_NOTIFICATIONS\" />" +
                "<uses-permission android:name=\"com.google.android.gms.permission.AD_ID\" tools:node=\"remove\" />" +
                "</manifest>",
                errors);

            LudoraReleaseComplianceValidator.ValidateProguardText(
                "# comment mentioning com.google.android.gms.ads\n" +
                "-keep class com.ludovibe.analytics.** { *; }\n" +
                "-keep class com.google.firebase.analytics.** { *; }",
                errors);

            Assert.IsEmpty(errors);
        }
    }
}
