using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace LudoVibe.Tests
{
    public sealed class IosComplianceTests
    {
        [Test]
        public void IosComplianceArtifacts_PassTn3181AndBridgeChecks()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            string privacyPath = Path.Combine(projectRoot, "Assets", "Plugins", "iOS", "PrivacyInfo.xcprivacy");
            Assert.IsTrue(File.Exists(privacyPath), "Missing mandatory Apple PrivacyInfo.xcprivacy.");
            string privacyXml = File.ReadAllText(privacyPath);
            Assert.IsTrue(privacyXml.Contains("NSPrivacyAccessedAPICategoryUserDefaults"), "Missing UserDefaults CA92.1 reason.");
            Assert.IsTrue(privacyXml.Contains("CA92.1"), "Missing CA92.1 code.");
            Assert.IsFalse(privacyXml.Contains("<key>NSPrivacyTrackingDomains</key>"), "ITMS-91064 forbids empty NSPrivacyTrackingDomains when NSPrivacyTracking=false.");
            Assert.IsFalse(privacyXml.Contains("<key>NSPrivacyTracking</key>\n\t<true/>") || privacyXml.Contains("<key>NSPrivacyTracking</key>\r\n\t<true/>"));

            string authBridgePath = Path.Combine(projectRoot, "Assets", "Plugins", "iOS", "LudoraIosAuthBridge.mm");
            Assert.IsTrue(File.Exists(authBridgePath), "Missing native iOS Sign in with Apple bridge.");
            string authMm = File.ReadAllText(authBridgePath);
            Assert.IsTrue(authMm.Contains("ASAuthorizationAppleIDProvider"));
            Assert.IsTrue(authMm.Contains("LudoraIos_StartSignInWithApple"));

            string adsBridgePath = Path.Combine(projectRoot, "Assets", "Plugins", "iOS", "LudoraIosAdsBridge.mm");
            Assert.IsTrue(File.Exists(adsBridgePath), "Missing native iOS Ads bridge.");
            string adsMm = File.ReadAllText(adsBridgePath);
            Assert.IsTrue(adsMm.Contains("ATTrackingManager"));
            Assert.IsTrue(adsMm.Contains("LudoraIosAds_Initialize"));

            string builderPath = Path.Combine(projectRoot, "Assets", "Editor", "LudoraIosBuildPipeline.cs");
            Assert.IsTrue(File.Exists(builderPath), "Missing LudoraIosBuildPipeline.cs.");
        }

        [Test]
        public void IosAppIcon_IsOpaque1024x1024Rgb24Png()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string iconPath = Path.Combine(projectRoot, "Assets", "Settings", "LudoraIosIcon_1024.png");
            Assert.IsTrue(File.Exists(iconPath), $"Missing opaque iOS icon at {iconPath}");

            byte[] bytes = File.ReadAllBytes(iconPath);
            Assert.Greater(bytes.Length, 32);
            // PNG IHDR big-endian width (16..19), height (20..23), colorType (25)
            int width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            int height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            byte colorType = bytes[25];

            Assert.AreEqual(1024, width, "Apple App Store icon must be 1024px wide.");
            Assert.AreEqual(1024, height, "Apple App Store icon must be 1024px tall.");
            Assert.AreEqual(2, colorType, "Apple App Store icon must be opaque 24-bit RGB (PNG ColorType=2, no alpha channel).");
        }

        [Test]
        public void IosMonetizationConfig_BlocksGoogleTestIds_AndAcceptsRealIosIds()
        {
            var cfg = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            cfg.IosEnableAdsInRelease = true;
            cfg.IosAdMobAppId = LudoraMonetizationConfig.GoogleTestAndroidAppId;
            cfg.IosRewardedAdUnitId = LudoraMonetizationConfig.GoogleTestRewardedUnitId;
            cfg.IosBannerAdUnitId = LudoraMonetizationConfig.GoogleTestBannerUnitId;
            cfg.IosInterstitialAdUnitId = LudoraMonetizationConfig.GoogleTestInterstitialUnitId;

            Assert.IsFalse(cfg.HasValidIosProductionAdsConfig(out var badErrors));
            Assert.GreaterOrEqual(badErrors.Count, 4);
            Assert.IsFalse(cfg.CanRunRealIosAds(isDevelopmentBuild: false));

            cfg.IosAdMobAppId = "ca-app-pub-9661048212416719~1234567890";
            cfg.IosBannerAdUnitId = "ca-app-pub-9661048212416719/1234567891";
            cfg.IosInterstitialAdUnitId = "ca-app-pub-9661048212416719/1234567892";
            cfg.IosRewardedAdUnitId = "ca-app-pub-9661048212416719/1234567893";
            cfg.IosUnityAdsGameId = "800546377";

            Assert.IsTrue(cfg.HasValidIosProductionAdsConfig(out var okErrors));
            Assert.IsEmpty(okErrors);
            Assert.IsTrue(cfg.CanRunRealIosAds(isDevelopmentBuild: false));
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void IosForceUpdateUrl_PointsToAppleAppStore_NotGooglePlay()
        {
            Assert.AreEqual("https://apps.apple.com/app/id6850165122", ForceUpdateService.DefaultIosAppStoreUrl);
            Assert.IsFalse(ForceUpdateService.DefaultIosAppStoreUrl.Contains("play.google.com"));
        }

        [Test]
        public void CodemagicYaml_ConfiguredForLudoraAppStoreConnect()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string cmPath = Path.Combine(projectRoot, "codemagic.yaml");
            Assert.IsTrue(File.Exists(cmPath), "codemagic.yaml must exist at repo root for macOS iOS .ipa builds.");
            string yaml = File.ReadAllText(cmPath);
            Assert.IsTrue(yaml.Contains("com.emperorsmartsolutions.ludora"));
            Assert.IsTrue(yaml.Contains("emperor_app_store_connect"));
            Assert.IsTrue(yaml.Contains("LudoVibe.Editor.LudoraIosBuildPipeline.BuildIosXcodeProject"));
            Assert.IsTrue(yaml.Contains("xcode-project build-ipa"));
            Assert.IsFalse(yaml.Contains("28a52e82"), "No secret API keys may appear in codemagic.yaml.");
        }
    }
}
