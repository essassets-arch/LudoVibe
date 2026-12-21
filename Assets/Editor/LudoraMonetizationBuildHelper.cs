using System;
using System.IO;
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
    /// Creates/validates Assets/Resources/LudoraMonetizationConfig.asset and injects
    /// com.google.android.gms.ads.APPLICATION_ID into the generated Gradle AndroidManifest.xml.
    /// - Blocks Google test AdMob IDs from ever entering Release AABs.
    /// - In Development builds, injects Google's official sample test IDs automatically when blank.
    /// </summary>
    public sealed class LudoraMonetizationBuildHelper : IPreprocessBuildWithReport
#if UNITY_ANDROID
        , IPostGenerateGradleAndroidProject
#endif
    {
        public const string ConfigAssetPath = "Assets/Resources/LudoraMonetizationConfig.asset";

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
                Debug.Log($"[LudoVibe.Monetization] Created {ConfigAssetPath}. Paste real AdMob + Unity Ads IDs before setting EnableAdsInRelease = true.");
            }
            Selection.activeObject = asset;
            return asset;
        }

        [MenuItem("Emperor/Monetization/2. Validate Monetization & Analytics Config")]
        public static void ValidateMenu()
        {
            var cfg = EnsureConfigAsset();
            bool valid = ValidateForBuild(cfg, isRelease: true, out string report);
            Debug.Log(report);
            if (!valid)
                Debug.LogWarning("[LudoVibe.Monetization] Release ads remain safely disabled (fail-closed) until real production IDs are entered.");
        }

        public static bool ValidateForBuild(LudoraMonetizationConfig cfg, bool isRelease, out string summary)
        {
            if (cfg == null)
            {
                summary = "[LudoVibe.Monetization] No config asset found; ads stay disabled.";
                return true;
            }

            if (isRelease && cfg.EnableAdsInRelease)
            {
                if (!cfg.HasValidProductionAdsConfig(out var errors))
                {
                    summary = "[LudoVibe.Monetization] RELEASE BUILD BLOCKED:\n- " + string.Join("\n- ", errors);
                    return false;
                }
                summary = "[LudoVibe.Monetization] PASS: Valid production AdMob + Unity Ads mediation config.";
                return true;
            }

            if (!isRelease && cfg.UseTestAdsInDevelopmentBuilds)
            {
                summary = "[LudoVibe.Monetization] DEV BUILD: Google sample test AdMob IDs will be injected into generated manifest only.";
                return true;
            }

            summary = "[LudoVibe.Monetization] Release ads disabled (fail-closed). Google Analytics=" + cfg.EnableGoogleAnalytics;
            return true;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.Android) return;
            var cfg = Resources.Load<LudoraMonetizationConfig>(LudoraMonetizationConfig.ResourceName);
            bool isRelease = (report.summary.options & BuildOptions.Development) == 0;

            if (!ValidateForBuild(cfg, isRelease, out string summary))
            {
                throw new BuildFailedException(summary);
            }
            Debug.Log(summary);
        }

#if UNITY_ANDROID
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            var cfg = Resources.Load<LudoraMonetizationConfig>(LudoraMonetizationConfig.ResourceName);
            if (cfg == null) return;

            bool isDev = EditorUserBuildSettings.development;
            cfg.ResolveEffectiveIds(
                isDev,
                out string appId,
                out _,
                out _,
                out _,
                out bool usingTestIds);

            string manifestPath = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath)) return;

            if (string.IsNullOrWhiteSpace(appId))
            {
                // play-services-ads merges MobileAdsInitProvider which crashes on cold start without APPLICATION_ID.
                // Remove it ONLY while ads are intentionally disabled (EnableAdsInRelease = false and no prod ID).
                RemoveAdMobInitProviderWhileDisabled(manifestPath);
                Debug.Log($"[LudoVibe.Monetization] Ads disabled — removed MobileAdsInitProvider from {manifestPath} to prevent cold-start crash.");
                return;
            }

            // Defense in depth: never inject Google's test App ID into a non-Development build manifest
            if (!isDev && (usingTestIds || LudoraMonetizationConfig.IsGoogleTestId(appId)))
            {
                RemoveAdMobInitProviderWhileDisabled(manifestPath);
                Debug.LogWarning("[LudoVibe.Monetization] Refusing to inject test AdMob App ID into Release manifest; removed MobileAdsInitProvider.");
                return;
            }

            InjectAdMobAppId(manifestPath, appId);
            Debug.Log($"[LudoVibe.Monetization] Injected AdMob APPLICATION_ID ({(usingTestIds ? "DEV_TEST" : "PROD")}) into {manifestPath}");
        }

        private static void RemoveAdMobInitProviderWhileDisabled(string manifestPath)
        {
            const string androidNs = "http://schemas.android.com/apk/res/android";
            const string toolsNs = "http://schemas.android.com/tools";
            const string providerName = "com.google.android.gms.ads.MobileAdsInitProvider";

            var doc = new XmlDocument();
            doc.Load(manifestPath);

            var root = doc.DocumentElement;
            if (root != null && string.IsNullOrEmpty(root.GetAttribute("xmlns:tools")))
            {
                root.SetAttribute("xmlns:tools", toolsNs);
            }

            var appNode = doc.SelectSingleNode("/manifest/application") as XmlElement;
            if (appNode == null) return;

            XmlElement existing = null;
            foreach (XmlNode child in appNode.ChildNodes)
            {
                if (child is XmlElement el &&
                    el.Name == "provider" &&
                    el.GetAttribute("name", androidNs) == providerName)
                {
                    existing = el;
                    break;
                }
            }

            if (existing == null)
            {
                existing = doc.CreateElement("provider");
                existing.SetAttribute("name", androidNs, providerName);
                existing.SetAttribute("authorities", androidNs, "${applicationId}.mobileadsinitprovider");
                existing.SetAttribute("exported", androidNs, "false");
                appNode.AppendChild(existing);
            }
            existing.SetAttribute("node", toolsNs, "remove");
            doc.Save(manifestPath);
        }
#endif

        private static void InjectAdMobAppId(string manifestPath, string appId)
        {
            const string androidNs = "http://schemas.android.com/apk/res/android";
            const string metaName = "com.google.android.gms.ads.APPLICATION_ID";

            var doc = new XmlDocument();
            doc.Load(manifestPath);

            var appNode = doc.SelectSingleNode("/manifest/application") as XmlElement;
            if (appNode == null) return;

            XmlElement existing = null;
            foreach (XmlNode child in appNode.ChildNodes)
            {
                if (child is XmlElement el &&
                    el.Name == "meta-data" &&
                    el.GetAttribute("name", androidNs) == metaName)
                {
                    existing = el;
                    break;
                }
            }

            if (existing == null)
            {
                existing = doc.CreateElement("meta-data");
                existing.SetAttribute("name", androidNs, metaName);
                appNode.AppendChild(existing);
            }
            existing.SetAttribute("value", androidNs, appId.Trim());
            doc.Save(manifestPath);
        }

        public static void BatchEnsureAndValidate()
        {
            try
            {
                var cfg = EnsureConfigAsset();
                ValidateForBuild(cfg, isRelease: true, out string summary);
                Debug.Log(summary);
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError(ex.Message);
                EditorApplication.Exit(1);
            }
        }
    }
}
