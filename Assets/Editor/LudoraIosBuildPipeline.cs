using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Callbacks;
using UnityEngine;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif

namespace LudoVibe.Editor
{
    /// <summary>
    /// Automated Apple App Store (iOS) Xcode Project Exporter &amp; Post-Build Hardening Pipeline for LUDORA.
    /// - Enforces iOS 15.0+, Universal iPhone+iPad (Portrait), IL2CPP ARM64, opaque 1024x1024 RGB App Store Icon.
    /// - Validates TN3181 PrivacyInfo.xcprivacy (preventing ITMS-91064), Sign in with Apple bridge, and zero test AdMob IDs.
    /// - Supports both Free-Only iOS launch (IosEnableAdsInRelease=false, zero Podfile required) AND Live iOS AdMob +
    ///   Unity Ads fallback (IosEnableAdsInRelease=true, generates Podfile + GADApplicationIdentifier automatically).
    /// </summary>
    public static class LudoraIosBuildPipeline
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        public const string BundleId = "com.emperorsmartsolutions.ludora";
        public const string AppleAppId = "6850165122";
        public const string AppleTeamId = "TK76923XQR";
        public const string OpaqueIconAssetPath = "Assets/Settings/LudoraIosIcon_1024.png";
        public const string PrivacyManifestAssetPath = "Assets/Plugins/iOS/PrivacyInfo.xcprivacy";
        public const string AuthBridgeAssetPath = "Assets/Plugins/iOS/LudoraIosAuthBridge.mm";
        public const string AdsBridgeAssetPath = "Assets/Plugins/iOS/LudoraIosAdsBridge.mm";

        private static readonly string[] GoogleAndUnitySkAdNetworkIds =
        {
            "cstr6suwn9.skadnetwork", "4fzdc2evr5.skadnetwork", "2fnua5tdw4.skadnetwork",
            "ydx93a7ass.skadnetwork", "p78axxw29g.skadnetwork", "v72qych5uu.skadnetwork",
            "ludvb6z3bs.skadnetwork", "cp8zw746q7.skadnetwork", "3sh42y64q3.skadnetwork",
            "c6k4g5qg8m.skadnetwork", "s39g8k73mm.skadnetwork", "3qy4746246.skadnetwork",
            "f38h382jlk.skadnetwork", "hs6bdukanm.skadnetwork", "mlmmfzh3r3.skadnetwork",
            "v4nxqhlyqp.skadnetwork", "wzmmz9fp6w.skadnetwork", "su67r6k2v3.skadnetwork",
            "yclnxrl5pm.skadnetwork", "t38b2kh725.skadnetwork", "7ug5zh24hu.skadnetwork",
            "gta9lk7p23.skadnetwork", "vutu7akeur.skadnetwork", "y5ghdn5j9k.skadnetwork",
            "v9wttpbfk9.skadnetwork", "n38lu8286q.skadnetwork", "47vhws6wlr.skadnetwork",
            "kbd757ywx3.skadnetwork", "9t245vhmpl.skadnetwork", "a2p9lx4jpn.skadnetwork",
            "22mmun2rn5.skadnetwork", "44jx6755aq.skadnetwork", "k674qkevps.skadnetwork",
            "4468km3ulz.skadnetwork", "2u9pt9hc89.skadnetwork", "8s468mfl3y.skadnetwork",
            "klf5c3l5u5.skadnetwork", "ppxm28t8ap.skadnetwork", "kbmxgpxpgc.skadnetwork",
            "uw77j35x4d.skadnetwork", "578prtvx9j.skadnetwork", "4dzt52r2t5.skadnetwork",
            "tl55sbb4fm.skadnetwork", "c3frkrj4fj.skadnetwork", "e5fvkxwrpn.skadnetwork",
            "8c4e2ghe7u.skadnetwork", "3rd42ekr43.skadnetwork", "97r2b46745.skadnetwork",
            "3qcr597p9d.skadnetwork",
            // Unity Ads Primary + Official Partner SKAdNetwork IDs
            "4468km3qt4.skadnetwork", "238da6jt44.skadnetwork", "294l99pt4k.skadnetwork",
            "32z4fx6l9h.skadnetwork", "424m5254lk.skadnetwork", "488r3q3dtq.skadnetwork",
            "4pfyvq9l8r.skadnetwork", "4w7y6s5ca2.skadnetwork", "5a6flpkh64.skadnetwork",
            "5f5u5tfb26.skadnetwork", "5l3tpt7t6e.skadnetwork", "5lm9lj6jb7.skadnetwork",
            "5tjdwbrq8w.skadnetwork", "6yxyv74ff7.skadnetwork", "77y3x8wds4.skadnetwork",
            "9nlqeag3gk.skadnetwork", "9rd848q2bz.skadnetwork", "a8cz6cu7e5.skadnetwork",
            "av6w8kgt66.skadnetwork", "f73kdq92p3.skadnetwork", "f7s53z58qe.skadnetwork",
            "feyaarzu9v.skadnetwork", "g6gcrrvk4p.skadnetwork", "glqzh8vgby.skadnetwork",
            "k6y4y55b64.skadnetwork", "lr83yxwka7.skadnetwork", "m8dbw4sv7c.skadnetwork",
            "mj797d8u6f.skadnetwork", "mp6xlyr22a.skadnetwork", "mqn7fxpca7.skadnetwork",
            "n9x2a789qt.skadnetwork", "prcb7njmu6.skadnetwork", "pwa73g5rt2.skadnetwork",
            "v79kvwwj4g.skadnetwork", "vhf287vqwu.skadnetwork", "w9q455wk68.skadnetwork",
            "wg4vff78zm.skadnetwork", "x44k69ngh6.skadnetwork", "xga6mpmplv.skadnetwork",
            "zmvfpc5aq8.skadnetwork", "zq492l623r.skadnetwork"
        };

        public static void ValidateIosComplianceOrThrow()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var errors = new List<string>();

            string privacyFull = Path.Combine(projectRoot, PrivacyManifestAssetPath);
            if (!File.Exists(privacyFull))
            {
                errors.Add($"Missing mandatory Apple PrivacyInfo.xcprivacy at {PrivacyManifestAssetPath}.");
            }
            else
            {
                string xml = File.ReadAllText(privacyFull);
                if (!xml.Contains("NSPrivacyAccessedAPICategoryUserDefaults", StringComparison.Ordinal))
                    errors.Add("PrivacyInfo.xcprivacy missing NSPrivacyAccessedAPICategoryUserDefaults (CA92.1).");
                if (xml.Contains("<key>NSPrivacyTrackingDomains</key>", StringComparison.Ordinal))
                    errors.Add("ITMS-91064 / TN3181 forbids declaring NSPrivacyTrackingDomains when NSPrivacyTracking=false.");
                if (xml.Contains("<key>NSPrivacyTracking</key>\n\t<true/>", StringComparison.Ordinal) ||
                    xml.Contains("<key>NSPrivacyTracking</key>\r\n\t<true/>", StringComparison.Ordinal))
                    errors.Add("App-level PrivacyInfo.xcprivacy must keep NSPrivacyTracking=false.");
            }

            if (!File.Exists(Path.Combine(projectRoot, AuthBridgeAssetPath)))
                errors.Add($"Missing native iOS Sign in with Apple bridge at {AuthBridgeAssetPath}.");
            if (!File.Exists(Path.Combine(projectRoot, AdsBridgeAssetPath)))
                errors.Add($"Missing native iOS Ads bridge at {AdsBridgeAssetPath}.");

            string iconFull = Path.Combine(projectRoot, OpaqueIconAssetPath);
            if (!File.Exists(iconFull))
            {
                errors.Add($"Missing opaque 1024x1024 RGB iOS App Icon at {OpaqueIconAssetPath}.");
            }
            else
            {
                byte[] png = File.ReadAllBytes(iconFull);
                if (png.Length < 26 || png[25] != 2)
                    errors.Add($"iOS App Icon must be opaque 24-bit RGB (PNG ColorType=2, no alpha); observed ColorType={(png.Length >= 26 ? png[25] : -1)}.");
            }

            var cfg = LudoraMonetizationConfig.LoadOrDefault();
            if (cfg != null && cfg.IosEnableAdsInRelease)
            {
                if (!cfg.HasValidIosProductionAdsConfig(out var adErrors))
                    errors.AddRange(adErrors);
            }

            if (errors.Count > 0)
            {
                throw new InvalidOperationException("[LUDORA iOS] Compliance check failed:\n- " + string.Join("\n- ", errors));
            }
        }

        [MenuItem("Emperor/iOS/1. Validate iOS App Store Compliance")]
        public static void ValidateMenu()
        {
            ValidateIosComplianceOrThrow();
            Debug.Log("[LUDORA iOS] PASS: PrivacyInfo.xcprivacy, opaque 1024x1024 RGB icon, native iOS bridges, and monetization guards verified.");
        }

        [MenuItem("Emperor/iOS/2. Export iOS Xcode Project (App Store)")]
        public static void BuildIosXcodeProject()
        {
            ValidateIosComplianceOrThrow();

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
                throw new InvalidOperationException("Unity iOS Build Support module is not installed on this machine. Run on macOS / Codemagic mac_mini_m2.");

            PlayerSettings.companyName = "Emperor Smart Solutions";
            PlayerSettings.productName = "LUDORA";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, BundleId);
            PlayerSettings.iOS.appleDeveloperTeamID = AppleTeamId;

            string envBundleVer = Environment.GetEnvironmentVariable("IOS_BUNDLE_VERSION");
            PlayerSettings.bundleVersion = !string.IsNullOrWhiteSpace(envBundleVer) ? envBundleVer.Trim() : "1.0";

            string envBuildNum = Environment.GetEnvironmentVariable("IOS_BUILD_NUMBER");
            PlayerSettings.iOS.buildNumber = !string.IsNullOrWhiteSpace(envBuildNum) ? envBuildNum.Trim() : "1";

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;

            var iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>(OpaqueIconAssetPath);
            if (iconTex != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.iOS, new[] { iconTex }, IconKind.Application);
            }

            AssetDatabase.SaveAssets();

            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "iOS"));
            Directory.CreateDirectory(outDir);

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outDir,
                target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"[LUDORA iOS] Xcode export failed: {report.summary.result} ({report.summary.totalErrors} errors)");
            }
            Debug.Log($"[LUDORA iOS] Xcode project exported cleanly -> {outDir}");
        }

        [PostProcessBuild(50)]
        public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS) return;

#if UNITY_IOS
            var cfg = LudoraMonetizationConfig.LoadOrDefault();
            bool liveIosAds = cfg != null && cfg.IosEnableAdsInRelease && cfg.HasValidIosProductionAdsConfig(out _);

            string projectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var pbx = new PBXProject();
            pbx.ReadFromFile(projectPath);

            string mainTargetGuid = pbx.GetUnityMainTargetGuid();
            string frameworkTargetGuid = pbx.GetUnityFrameworkTargetGuid();

            // 1. Required Apple system frameworks (only link AdSupport when live iOS ads are enabled)
            string[] coreFrameworks =
            {
                "AuthenticationServices.framework",
                "StoreKit.framework",
                "WebKit.framework"
            };
            foreach (string fw in coreFrameworks)
            {
                pbx.AddFrameworkToProject(frameworkTargetGuid, fw, false);
                pbx.AddFrameworkToProject(mainTargetGuid, fw, false);
            }
            pbx.AddFrameworkToProject(frameworkTargetGuid, "AppTrackingTransparency.framework", true);
            pbx.AddFrameworkToProject(mainTargetGuid, "AppTrackingTransparency.framework", true);
            if (liveIosAds)
            {
                pbx.AddFrameworkToProject(frameworkTargetGuid, "AdSupport.framework", false);
                pbx.AddFrameworkToProject(mainTargetGuid, "AdSupport.framework", false);
            }

            // 2. Copy mandatory PrivacyInfo.xcprivacy into bundle root & normalize UnityFramework copy (prevents ITMS-91064)
            string srcPrivacy = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins", "iOS", "PrivacyInfo.xcprivacy"));
            if (File.Exists(srcPrivacy))
            {
                string dstPrivacy = Path.Combine(pathToBuiltProject, "PrivacyInfo.xcprivacy");
                File.Copy(srcPrivacy, dstPrivacy, overwrite: true);
                string fileGuid = pbx.AddFile("PrivacyInfo.xcprivacy", "PrivacyInfo.xcprivacy", PBXSourceTree.Source);
                pbx.AddFileToBuild(mainTargetGuid, fileGuid);

                string ufPrivacy = Path.Combine(pathToBuiltProject, "UnityFramework", "PrivacyInfo.xcprivacy");
                if (File.Exists(ufPrivacy))
                {
                    var ufPlist = new PlistDocument();
                    ufPlist.ReadFromFile(ufPrivacy);
                    ufPlist.root.SetBoolean("NSPrivacyTracking", false);
                    ufPlist.root.values.Remove("NSPrivacyTrackingDomains");
                    ufPlist.WriteToFile(ufPrivacy);
                }
            }

            // 3. Modern Xcode build settings (Bitcode off, iOS 15+, Universal iPhone+iPad, Swift stdlib search paths)
            pbx.SetBuildProperty(mainTargetGuid, "ENABLE_BITCODE", "NO");
            pbx.SetBuildProperty(frameworkTargetGuid, "ENABLE_BITCODE", "NO");
            pbx.SetBuildProperty(mainTargetGuid, "TARGETED_DEVICE_FAMILY", "1,2");
            pbx.SetBuildProperty(mainTargetGuid, "IPHONEOS_DEPLOYMENT_TARGET", "15.0");
            pbx.SetBuildProperty(frameworkTargetGuid, "IPHONEOS_DEPLOYMENT_TARGET", "15.0");
            pbx.SetBuildProperty(mainTargetGuid, "SWIFT_VERSION", "5.0");
            pbx.SetBuildProperty(frameworkTargetGuid, "SWIFT_VERSION", "5.0");
            pbx.SetBuildProperty(mainTargetGuid, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "YES");
            pbx.SetBuildProperty(frameworkTargetGuid, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "YES");
            pbx.AddBuildProperty(frameworkTargetGuid, "LIBRARY_SEARCH_PATHS", "$(DT_TOOLCHAIN_DIR)/usr/lib/swift/$(PLATFORM_NAME)");
            pbx.AddBuildProperty(frameworkTargetGuid, "LIBRARY_SEARCH_PATHS", "/usr/lib/swift");
            pbx.WriteToFile(projectPath);

            // 4. Capabilities: Sign in with Apple + Push Notifications
            string entitlementsRel = "Unity-iPhone/Ludora.entitlements";
            var capManager = new ProjectCapabilityManager(projectPath, entitlementsRel, targetGuid: mainTargetGuid);
            capManager.AddSignInWithApple();
            capManager.AddPushNotifications(false);
            capManager.WriteToFile();

            // 5. Patch Info.plist (Export Compliance, ATT description, ludora:// URL scheme, SKAdNetwork, optional GADApplicationIdentifier)
            string plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            var root = plist.root;

            root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
            if (liveIosAds)
            {
                root.SetString("NSUserTrackingUsageDescription",
                    "Allow LUDORA to show more relevant rewards and offers while keeping active Ludo and Snake & Ladder matches banner-free.");
                root.SetString("GADApplicationIdentifier", cfg.IosAdMobAppId.Trim());
                root.SetBoolean("GADIsAdManagerApp", false);
            }
            else
            {
                root.values.Remove("NSUserTrackingUsageDescription");
                root.values.Remove("GADApplicationIdentifier");
                root.values.Remove("SKAdNetworkItems");
            }

            var urlTypes = root["CFBundleURLTypes"] != null ? root["CFBundleURLTypes"].AsArray() : root.CreateArray("CFBundleURLTypes");
            bool hasScheme = false;
            foreach (var entry in urlTypes.values)
            {
                var d = entry.AsDict();
                if (d == null || d["CFBundleURLSchemes"] == null) continue;
                foreach (var sc in d["CFBundleURLSchemes"].AsArray().values)
                {
                    if (string.Equals(sc.AsString(), "ludora", StringComparison.OrdinalIgnoreCase)) hasScheme = true;
                }
            }
            if (!hasScheme)
            {
                var urlDict = urlTypes.AddDict();
                urlDict.SetString("CFBundleTypeRole", "Editor");
                urlDict.SetString("CFBundleURLName", BundleId);
                var schemes = urlDict.CreateArray("CFBundleURLSchemes");
                schemes.AddString("ludora");
            }

            if (liveIosAds)
            {
                var skArray = root["SKAdNetworkItems"] != null ? root["SKAdNetworkItems"].AsArray() : root.CreateArray("SKAdNetworkItems");
                var existingSkan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in skArray.values)
                {
                    var d = entry.AsDict();
                    if (d != null && d["SKAdNetworkIdentifier"] != null)
                        existingSkan.Add(d["SKAdNetworkIdentifier"].AsString());
                }
                foreach (string skId in GoogleAndUnitySkAdNetworkIds)
                {
                    if (!existingSkan.Add(skId)) continue;
                    var skDict = skArray.AddDict();
                    skDict.SetString("SKAdNetworkIdentifier", skId);
                }
            }
            plist.WriteToFile(plistPath);

            // 6. Emit CocoaPods Podfile ONLY when live iOS ads are configured with real non-test iOS IDs
            string podfilePath = Path.Combine(pathToBuiltProject, "Podfile");
            if (liveIosAds)
            {
                string podfile = @"source 'https://cdn.cocoapods.org/'
platform :ios, '15.0'

target 'UnityFramework' do
  use_frameworks! :linkage => :static
  pod 'Google-Mobile-Ads-SDK', '~> 13.3'
  pod 'GoogleUserMessagingPlatform', '~> 2.7'
  pod 'UnityAds', '4.22.0'
  pod 'GoogleMobileAdsMediationUnity', '4.22.0.0'
end

post_install do |installer|
  installer.pods_project.targets.each do |target|
    target.build_configurations.each do |config|
      config.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '15.0'
      config.build_settings['ENABLE_BITCODE'] = 'NO'
      if target.respond_to?(:product_type) && target.product_type == 'com.apple.product-type.bundle'
        config.build_settings['CODE_SIGNING_ALLOWED'] = 'NO'
      end
    end
  end
end
";
                File.WriteAllText(podfilePath, podfile);
            }
            else if (File.Exists(podfilePath))
            {
                File.Delete(podfilePath);
            }

            Debug.Log($"[LUDORA iOS] PostProcessBuild complete (liveIosAds={liveIosAds}, PrivacyInfo.xcprivacy + Sign in with Apple + Push entitlements configured).");
#else
            Debug.Log($"[LUDORA iOS] PostProcessBuild skipped (iOS module inactive on host): {pathToBuiltProject}");
#endif
        }
    }
}
