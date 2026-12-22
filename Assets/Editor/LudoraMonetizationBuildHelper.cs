using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using UnityEditor;
#if UNITY_ANDROID
using UnityEditor.Android;
#endif
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LudoVibe.EditorTools
{
    /// <summary>
    /// Enforces LUDORA Android Monetization &amp; Play Store compliance for both Live Ads and Free-Only modes:
    /// - Development builds ALWAYS stage Google's official sample test AdMob App ID into
    ///   launcher/src/debug/AndroidManifest.xml so QA never risks invalid ad traffic.
    /// - Release builds with EnableAdsInRelease == true:
    ///   * Pre-build validates real non-test production AdMob IDs, Unity Ads fallback IDs, Gradle
    ///     implementation deps, and R8 keep rules.
    ///   * Stages LudoraAdsBridge.java into unityLibrary/src/main/java (shared cleanly across variants)
    ///     and writes the production AdMob APPLICATION_ID + AD_ID permission into launcher/src/release/AndroidManifest.xml.
    /// - Release builds with EnableAdsInRelease == false (Free-Only):
    ///   * Blocks if any ad SDK leaks onto Release Gradle classpaths or proguard-user.txt, keeps
    ///     LudoraAdsBridge strictly in src/debug/java, and strips AD_ID/AdServices from Release.
    /// </summary>
    public sealed class LudoraMonetizationBuildHelper : IPreprocessBuildWithReport
#if UNITY_ANDROID
        , IPostGenerateGradleAndroidProject
#endif
    {
        public const string ConfigAssetPath = "Assets/Resources/LudoraMonetizationConfig.asset";
        public const string AdsBridgeTemplatePath = "Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt";
        public const string ForbiddenMainAdsBridgePath = "Assets/Plugins/Android/LudoraAdsBridge.java";
        public const string MainGradleTemplatePath = "Assets/Plugins/Android/mainTemplate.gradle";
        public const string MainManifestPath = "Assets/Plugins/Android/AndroidManifest.xml";
        public const string ProguardUserPath = "Assets/Plugins/Android/proguard-user.txt";

        public int callbackOrder => 30;

        [MenuItem("Emperor/Monetization/1. Create or Select LudoraMonetizationConfig.asset")]
        public static LudoraMonetizationConfig EnsureConfigAsset()
        {
            Directory.CreateDirectory(Path.GetFullPath(Path.Combine(Application.dataPath, "Resources")));
            var asset = AssetDatabase.LoadAssetAtPath<LudoraMonetizationConfig>(ConfigAssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
                asset.EnableAdsInRelease = false;
                asset.UseTestAdsInDevelopmentBuilds = true;
                asset.EnableGoogleAnalytics = true;
                AssetDatabase.CreateAsset(asset, ConfigAssetPath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log($"[LudoVibe.Monetization] Created {ConfigAssetPath}.");
            }
            Selection.activeObject = asset;
            return asset;
        }

        [MenuItem("Emperor/Monetization/2. Validate Monetization & Analytics Config")]
        public static void ValidateMenu()
        {
            var cfg = EnsureConfigAsset();
            bool valid = ValidateProjectForAndroidBuild(cfg, isRelease: true, out string report);
            Debug.Log(report);
            if (!valid)
                Debug.LogError("[LudoVibe.Monetization] Release validation FAILED. Fix errors before building Release AAB.");
        }

        public static bool ValidateForBuild(LudoraMonetizationConfig cfg, bool isRelease, out string summary)
        {
            return ValidateProjectForAndroidBuild(cfg, isRelease, out summary);
        }

        public static bool ValidateProjectForAndroidBuild(LudoraMonetizationConfig cfg, bool isRelease, out string summary)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var errors = new List<string>();

            string bridgeTemplate = Path.Combine(projectRoot, AdsBridgeTemplatePath);
            string mainGradlePath = Path.Combine(projectRoot, MainGradleTemplatePath);
            string mainManifestPath = Path.Combine(projectRoot, MainManifestPath);
            string proguardPath = Path.Combine(projectRoot, ProguardUserPath);

            string gradleText = File.Exists(mainGradlePath) ? File.ReadAllText(mainGradlePath) : string.Empty;
            string manifestText = File.Exists(mainManifestPath) ? File.ReadAllText(mainManifestPath) : string.Empty;
            string proguardText = File.Exists(proguardPath) ? File.ReadAllText(proguardPath) : string.Empty;

            if (isRelease)
            {
                bool liveAdsRelease = cfg != null && cfg.EnableAdsInRelease;
                if (liveAdsRelease)
                {
                    if (!File.Exists(bridgeTemplate))
                    {
                        errors.Add($"Live Ads Release requires '{AdsBridgeTemplatePath}', but file is missing.");
                    }

                    LudoraReleaseComplianceValidator.ValidateLiveAdsRelease(
                        cfg, gradleText, manifestText, proguardText, errors);

                    if (errors.Count > 0)
                    {
                        summary = "[LudoVibe.Monetization] RELEASE BUILD BLOCKED — Live Ads compliance violations:\n- "
                                  + string.Join("\n- ", errors);
                        return false;
                    }

                    summary = $"[LudoVibe.Monetization] PASS: Release Live Ads verified (AdMob AppId={cfg.AdMobAndroidAppId}, UnityFallbackGameId={cfg.UnityAdsAndroidGameId}, Google Analytics={cfg.EnableGoogleAnalytics}).";
                    return true;
                }

                // Free-Only Release compliance mode
                LudoraReleaseComplianceValidator.ValidateFreeOnlyReleaseConfig(cfg, errors);

                string forbiddenBridge = Path.Combine(projectRoot, ForbiddenMainAdsBridgePath);
                if (File.Exists(forbiddenBridge))
                {
                    errors.Add($"Forbidden unconditional ad bridge found at '{ForbiddenMainAdsBridgePath}'. Keep it strictly in '{AdsBridgeTemplatePath}'.");
                }

                LudoraReleaseComplianceValidator.ValidateGradleText(gradleText, errors);
                LudoraReleaseComplianceValidator.ValidateMainManifestText(manifestText, errors);
                LudoraReleaseComplianceValidator.ValidateProguardText(proguardText, errors);

                if (errors.Count > 0)
                {
                    summary = "[LudoVibe.Monetization] RELEASE BUILD BLOCKED — Free-Only compliance violations:\n- "
                              + string.Join("\n- ", errors);
                    return false;
                }

                summary = "[LudoVibe.Monetization] PASS: Release Free-Only compliance verified (zero Release ad SDKs/AD_ID/ad keep rules). Google Analytics="
                          + (cfg == null || cfg.EnableGoogleAnalytics);
                return true;
            }

            // Development build validation: ensure test-ad bridge template is available when enabled.
            if (cfg == null || cfg.UseTestAdsInDevelopmentBuilds || cfg.EnableAdsInRelease)
            {
                if (!File.Exists(bridgeTemplate))
                {
                    errors.Add($"Development ads require '{AdsBridgeTemplatePath}', but file is missing.");
                }
            }

            if (errors.Count > 0)
            {
                summary = "[LudoVibe.Monetization] DEV BUILD BLOCKED:\n- " + string.Join("\n- ", errors);
                return false;
            }

            summary = "[LudoVibe.Monetization] DEV BUILD PASS: Development build will stage Google sample test AdMob App ID + Unity Ads testMode=true.";
            return true;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.Android) return;
            var cfg = Resources.Load<LudoraMonetizationConfig>(LudoraMonetizationConfig.ResourceName);
            bool isRelease = (report.summary.options & BuildOptions.Development) == 0;

            if (!ValidateProjectForAndroidBuild(cfg, isRelease, out string summary))
            {
                throw new BuildFailedException(summary);
            }
            Debug.Log(summary);
        }

#if UNITY_ANDROID
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            var cfg = Resources.Load<LudoraMonetizationConfig>(LudoraMonetizationConfig.ResourceName)
                      ?? ScriptableObject.CreateInstance<LudoraMonetizationConfig>();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string launcherDir = Path.GetFullPath(Path.Combine(unityLibraryPath, "..", "launcher"));
            if (!Directory.Exists(launcherDir))
            {
                throw new BuildFailedException($"[LudoVibe.Monetization] Expected Gradle launcher directory not found at '{launcherDir}'.");
            }

            bool liveAdsRelease = cfg.EnableAdsInRelease && cfg.HasValidProductionAdsConfig(out _);
            string templateSrc = Path.Combine(projectRoot, AdsBridgeTemplatePath);
            string mainBridgeDest = Path.Combine(unityLibraryPath, "src", "main", "java", "com", "ludovibe", "ads", "LudoraAdsBridge.java");
            string debugBridgeDest = Path.Combine(unityLibraryPath, "src", "debug", "java", "com", "ludovibe", "ads", "LudoraAdsBridge.java");
            string releaseBridgeDest = Path.Combine(unityLibraryPath, "src", "release", "java", "com", "ludovibe", "ads", "LudoraAdsBridge.java");

            // 1. Clean stale bridge copies across all source sets first (prevents duplicate class errors)
            DeleteFileIfExists(mainBridgeDest);
            DeleteFileIfExists(debugBridgeDest);
            DeleteFileIfExists(releaseBridgeDest);

            // 2. Stage LudoraAdsBridge.java into src/main (when Release ads are enabled) OR src/debug ONLY (Free-Only Release)
            if (File.Exists(templateSrc))
            {
                string dest = liveAdsRelease ? mainBridgeDest : debugBridgeDest;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(templateSrc, dest, overwrite: true);
                Debug.Log($"[LudoVibe.Monetization] Staged LudoraAdsBridge.java ({(liveAdsRelease ? "ALL VARIANTS" : "DEBUG ONLY")}) -> {dest}");
            }

            // 3. Ensure unityLibrary/src/main/AndroidManifest.xml has zero leftover unconditional ad meta-data
            string unityMainManifest = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            if (File.Exists(unityMainManifest))
            {
                CleanAdNodesFromMainManifest(unityMainManifest);
            }

            // 4. Write launcher/src/debug/AndroidManifest.xml (Development ALWAYS uses Google sample test App ID)
            string debugManifestPath = Path.Combine(launcherDir, "src", "debug", "AndroidManifest.xml");
            WriteDebugVariantManifest(debugManifestPath, cfg);

            // 5. Write launcher/src/release/AndroidManifest.xml (Production App ID when live ads enabled, else Free-Only stripping)
            string releaseManifestPath = Path.Combine(launcherDir, "src", "release", "AndroidManifest.xml");
            WriteReleaseVariantManifest(releaseManifestPath, cfg, liveAdsRelease);
        }

        private static void WriteDebugVariantManifest(string debugManifestPath, LudoraMonetizationConfig cfg)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(debugManifestPath));
            cfg.ResolveEffectiveIds(
                isDevelopmentBuild: true,
                out string debugAppId,
                out _,
                out _,
                out _,
                out bool usingTestIds);

            string xml;
            if (!string.IsNullOrWhiteSpace(debugAppId))
            {
                xml =
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<!-- Auto-generated by LudoraMonetizationBuildHelper: Development/Debug test ads ONLY -->\n" +
                    "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">\n" +
                    "    <uses-permission android:name=\"com.google.android.gms.permission.AD_ID\" />\n" +
                    "    <application>\n" +
                    $"        <meta-data android:name=\"com.google.android.gms.ads.APPLICATION_ID\" android:value=\"{EscapeXmlAttr(debugAppId)}\" />\n" +
                    "    </application>\n" +
                    "</manifest>\n";
                Debug.Log($"[LudoVibe.Monetization] Wrote Debug variant manifest ({(usingTestIds ? "DEV_SAMPLE_TEST" : "CUSTOM_DEV")}) -> {debugManifestPath}");
            }
            else
            {
                xml =
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<!-- Auto-generated by LudoraMonetizationBuildHelper: Debug ads disabled -->\n" +
                    "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\"\n" +
                    "    xmlns:tools=\"http://schemas.android.com/tools\">\n" +
                    "    <application>\n" +
                    "        <provider android:name=\"com.google.android.gms.ads.MobileAdsInitProvider\"\n" +
                    "            android:authorities=\"${applicationId}.mobileadsinitprovider\"\n" +
                    "            android:exported=\"false\"\n" +
                    "            tools:node=\"remove\" />\n" +
                    "    </application>\n" +
                    "</manifest>\n";
                Debug.Log($"[LudoVibe.Monetization] Wrote Debug variant manifest (ads disabled) -> {debugManifestPath}");
            }

            File.WriteAllText(debugManifestPath, xml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static void WriteReleaseVariantManifest(string releaseManifestPath, LudoraMonetizationConfig cfg, bool liveAdsRelease)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(releaseManifestPath));
            string xml;
            if (liveAdsRelease)
            {
                cfg.ResolveEffectiveIds(
                    isDevelopmentBuild: false,
                    out string releaseAppId,
                    out _,
                    out _,
                    out _,
                    out bool usingTestIds);

                if (string.IsNullOrWhiteSpace(releaseAppId) || usingTestIds)
                {
                    throw new BuildFailedException("[LudoVibe.Monetization] Refusing to write Release manifest without a valid non-test AdMob APPLICATION_ID.");
                }

                xml =
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<!-- Auto-generated by LudoraMonetizationBuildHelper: LUDORA Release Live AdMob + Unity Ads Fallback -->\n" +
                    "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">\n" +
                    "    <uses-permission android:name=\"com.google.android.gms.permission.AD_ID\" />\n" +
                    "    <application>\n" +
                    $"        <meta-data android:name=\"com.google.android.gms.ads.APPLICATION_ID\" android:value=\"{EscapeXmlAttr(releaseAppId)}\" />\n" +
                    "    </application>\n" +
                    "</manifest>\n";
                Debug.Log($"[LudoVibe.Monetization] Wrote Release Live Ads manifest (AppId={releaseAppId}) -> {releaseManifestPath}");
            }
            else
            {
                xml =
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<!-- Auto-generated by LudoraMonetizationBuildHelper: LUDORA Free-Only Release compliance -->\n" +
                    "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\"\n" +
                    "    xmlns:tools=\"http://schemas.android.com/tools\">\n" +
                    "    <!-- Strip AD_ID and Android Privacy Sandbox AdServices permissions (including transitive firebase-analytics merges) -->\n" +
                    "    <uses-permission android:name=\"com.google.android.gms.permission.AD_ID\" tools:node=\"remove\" />\n" +
                    "    <uses-permission android:name=\"android.permission.ACCESS_ADSERVICES_AD_ID\" tools:node=\"remove\" />\n" +
                    "    <uses-permission android:name=\"android.permission.ACCESS_ADSERVICES_ATTRIBUTION\" tools:node=\"remove\" />\n" +
                    "    <uses-permission android:name=\"android.permission.ACCESS_ADSERVICES_TOPICS\" tools:node=\"remove\" />\n" +
                    "    <application>\n" +
                    "        <!-- Disable Firebase Analytics Advertising ID collection while preserving consent-gated GA4 analytics -->\n" +
                    "        <meta-data android:name=\"google_analytics_adid_collection_enabled\" android:value=\"false\" />\n" +
                    "        <uses-library android:name=\"android.ext.adservices\" android:required=\"false\" tools:node=\"remove\" />\n" +
                    "    </application>\n" +
                    "</manifest>\n";
                Debug.Log($"[LudoVibe.Monetization] Wrote Free-Only Release variant manifest -> {releaseManifestPath}");
            }

            File.WriteAllText(releaseManifestPath, xml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static void CleanAdNodesFromMainManifest(string manifestPath)
        {
            const string androidNs = "http://schemas.android.com/apk/res/android";
            var doc = new XmlDocument();
            doc.Load(manifestPath);
            bool modified = false;

            var manifestNode = doc.SelectSingleNode("/manifest") as XmlElement;
            if (manifestNode != null)
            {
                var toRemove = new List<XmlNode>();
                foreach (XmlNode child in manifestNode.ChildNodes)
                {
                    if (child is XmlElement el && el.Name == "uses-permission")
                    {
                        string name = el.GetAttribute("name", androidNs);
                        if (name == "com.google.android.gms.permission.AD_ID")
                            toRemove.Add(el);
                    }
                }
                foreach (var n in toRemove) { manifestNode.RemoveChild(n); modified = true; }
            }

            var appNode = doc.SelectSingleNode("/manifest/application") as XmlElement;
            if (appNode != null)
            {
                var toRemove = new List<XmlNode>();
                foreach (XmlNode child in appNode.ChildNodes)
                {
                    if (child is XmlElement el)
                    {
                        string name = el.GetAttribute("name", androidNs);
                        if ((el.Name == "meta-data" && name == "com.google.android.gms.ads.APPLICATION_ID") ||
                            (el.Name == "provider" && name == "com.google.android.gms.ads.MobileAdsInitProvider"))
                        {
                            toRemove.Add(el);
                        }
                    }
                }
                foreach (var n in toRemove) { appNode.RemoveChild(n); modified = true; }
            }

            if (modified)
            {
                doc.Save(manifestPath);
            }
        }

        private static void DeleteFileIfExists(string path)
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        private static string EscapeXmlAttr(string value)
        {
            return (value ?? string.Empty)
                .Replace("&", "&amp;")
                .Replace("\"", "&quot;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }
#endif

        public static void BatchEnsureAndValidate()
        {
            try
            {
                var cfg = EnsureConfigAsset();
                bool ok = ValidateProjectForAndroidBuild(cfg, isRelease: true, out string summary);
                Debug.Log(summary);
                EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogError(ex.Message);
                EditorApplication.Exit(1);
            }
        }
    }
}
