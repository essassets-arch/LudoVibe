using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Non-secret client configuration for AdMob + Unity Ads (mediation + direct fallback) and Google Analytics (GA4).
    /// Saved at Assets/Resources/LudoraMonetizationConfig.asset via Emperor -> Monetization.
    /// - Development builds (UseTestAdsInDevelopmentBuilds = true) ALWAYS use Google's official sample test IDs
    ///   and Unity Ads testMode = true so QA never risks invalid ad traffic on the live publisher account.
    /// - Release builds FAIL CLOSED if EnableAdsInRelease is true and any production ID is missing, malformed,
    ///   or uses Google's sample test prefix.
    /// - NEVER store private server/reporting credentials (such as Unity Stats API Key) in this client asset.
    /// </summary>
    public sealed class LudoraMonetizationConfig : ScriptableObject
    {
        public const string ResourceName = "LudoraMonetizationConfig";
        public const string GoogleTestPublisherPrefix = "ca-app-pub-3940256099942544";

        // Official Google AdMob Android sample IDs (used ONLY in local Development builds)
        public const string GoogleTestAndroidAppId        = "ca-app-pub-3940256099942544~3347511713";
        public const string GoogleTestBannerUnitId        = "ca-app-pub-3940256099942544/9214589741";
        public const string GoogleTestInterstitialUnitId  = "ca-app-pub-3940256099942544/1033173712";
        public const string GoogleTestRewardedUnitId      = "ca-app-pub-3940256099942544/5224354917";

        private static readonly Regex AppIdRegex =
            new Regex(@"^ca-app-pub-\d{16}~\d{10}$", RegexOptions.Compiled);
        private static readonly Regex UnitIdRegex =
            new Regex(@"^ca-app-pub-\d{16}/\d{10}$", RegexOptions.Compiled);
        private static readonly Regex NumericGameIdRegex =
            new Regex(@"^\d{5,15}$", RegexOptions.Compiled);

        [Header("Master Switches")]
        [Tooltip("Enable live AdMob + Unity Ads fallback in Release builds (requires valid production IDs below).")]
        public bool EnableAdsInRelease = false;

        [Tooltip("Force Google's official sample test AdMob IDs + Unity testMode inside Development builds for safe QA.")]
        public bool UseTestAdsInDevelopmentBuilds = true;

        [Tooltip("Enable Google Analytics (Firebase Analytics / GA4) event forwarding after independent privacy consent.")]
        public bool EnableGoogleAnalytics = true;

        [Header("AdMob Production IDs (Android — Active Formats)")]
        public string AdMobAndroidAppId = string.Empty;
        public string BannerAdUnitId = string.Empty;
        public string InterstitialAdUnitId = string.Empty;
        public string RewardedAdUnitId = string.Empty;

        [Header("AdMob Production IDs (Android — Reserved for Future Expansion)")]
        public string RewardedInterstitialAdUnitId = string.Empty;
        public string NativeAdvancedAdUnitId = string.Empty;
        public string AppOpenAdUnitId = string.Empty;

        [Header("Unity Ads Fallback & Mediation IDs (Android — Non-Secret Client IDs Only)")]
        public string UnityAdsAndroidGameId = string.Empty;
        public string UnityAdsBannerPlacementId = string.Empty;
        public string UnityAdsInterstitialPlacementId = string.Empty;
        public string UnityAdsRewardedPlacementId = string.Empty;

        [Header("iOS App Store Ads (Separate iOS AdMob & Unity Ads IDs — Fail-Closed Until Populated)")]
        [Tooltip("Keep false until real iOS AdMob + iOS Unity Ads IDs are configured below.")]
        public bool IosEnableAdsInRelease = false;
        public string IosAdMobAppId = string.Empty;
        public string IosBannerAdUnitId = string.Empty;
        public string IosInterstitialAdUnitId = string.Empty;
        public string IosRewardedAdUnitId = string.Empty;
        public string IosUnityAdsGameId = string.Empty;
        public string IosUnityAdsBannerPlacementId = "BP_Banner_iOS";
        public string IosUnityAdsInterstitialPlacementId = "BP_Interstitial_iOS";
        public string IosUnityAdsRewardedPlacementId = "BP_Rewarded_iOS";

        [Header("Frequency Caps & Policy")]
        [Min(30)]
        public int InterstitialCooldownSeconds = 60;

        [Min(0)]
        [Tooltip("Grace period after a completed Rewarded Video before any Interstitial may display in Release (prevents back-to-back fullscreen ads).")]
        public int PostRewardedInterstitialGraceSeconds = 45;

        [Tooltip("Development / QA builds use 0s cooldown so every button tap shows a Google Test Interstitial immediately. Release builds ALWAYS enforce InterstitialCooldownSeconds (min 30s) for AdMob policy safety.")]
        public bool DisableInterstitialCooldownInDevelopment = true;

        [Tooltip("When true, Android Development builds use the exact same 100% Ad-Based GET flow as Release (UnavailableIapService) instead of SandboxIapService.")]
        public bool UseAdBasedGetInDevelopment = true;

        [Header("Community Links")]
        [Tooltip("Optional official LUDORA Facebook Group URL. Leave empty to hide the unverified FB Group tile until the real community link is ready.")]
        public string FacebookGroupUrl = string.Empty;

        public static LudoraMonetizationConfig LoadOrDefault()
        {
            var asset = Resources.Load<LudoraMonetizationConfig>(ResourceName);
            return asset != null ? asset : CreateInstance<LudoraMonetizationConfig>();
        }

        public static bool IsGoogleTestId(string id) =>
            !string.IsNullOrWhiteSpace(id) &&
            id.Trim().StartsWith(GoogleTestPublisherPrefix, StringComparison.OrdinalIgnoreCase);

        public static bool IsValidAppId(string id) =>
            !string.IsNullOrWhiteSpace(id) && AppIdRegex.IsMatch(id.Trim());

        public static bool IsValidUnitId(string id) =>
            !string.IsNullOrWhiteSpace(id) && UnitIdRegex.IsMatch(id.Trim());

        public static bool IsValidUnityGameId(string id) =>
            !string.IsNullOrWhiteSpace(id) && NumericGameIdRegex.IsMatch(id.Trim());

        public bool HasValidProductionAdsConfig(out List<string> errors)
        {
            errors = new List<string>();
            if (!IsValidAppId(AdMobAndroidAppId))
                errors.Add("AdMobAndroidAppId must match ca-app-pub-XXXXXXXXXXXXXXXX~YYYYYYYYYY.");
            else if (IsGoogleTestId(AdMobAndroidAppId))
                errors.Add("AdMobAndroidAppId MUST NOT use Google's test publisher ID in Release builds.");

            if (!IsValidUnitId(RewardedAdUnitId))
                errors.Add("RewardedAdUnitId must match ca-app-pub-XXXXXXXXXXXXXXXX/YYYYYYYYYY.");
            else if (IsGoogleTestId(RewardedAdUnitId))
                errors.Add("RewardedAdUnitId MUST NOT use Google's test publisher ID in Release builds.");

            ValidateOptionalUnitId(BannerAdUnitId, "BannerAdUnitId", errors);
            ValidateOptionalUnitId(InterstitialAdUnitId, "InterstitialAdUnitId", errors);
            ValidateOptionalUnitId(RewardedInterstitialAdUnitId, "RewardedInterstitialAdUnitId", errors);
            ValidateOptionalUnitId(NativeAdvancedAdUnitId, "NativeAdvancedAdUnitId", errors);
            ValidateOptionalUnitId(AppOpenAdUnitId, "AppOpenAdUnitId", errors);

            if (!string.IsNullOrWhiteSpace(UnityAdsAndroidGameId) && !IsValidUnityGameId(UnityAdsAndroidGameId))
            {
                errors.Add("UnityAdsAndroidGameId must be a numeric Unity Ads Game ID (5-15 digits).");
            }

            return errors.Count == 0;
        }

        private static void ValidateOptionalUnitId(string value, string fieldName, List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            if (!IsValidUnitId(value))
                errors.Add($"{fieldName} format is invalid.");
            else if (IsGoogleTestId(value))
                errors.Add($"{fieldName} MUST NOT use Google's test publisher ID in Release builds.");
        }

        public bool CanRunRealAds(bool isDevelopmentBuild)
        {
            if (isDevelopmentBuild && UseTestAdsInDevelopmentBuilds)
                return true;

            return EnableAdsInRelease && HasValidProductionAdsConfig(out _);
        }

        public void ResolveEffectiveIds(
            bool isDevelopmentBuild,
            out string appId,
            out string bannerUnitId,
            out string interstitialUnitId,
            out string rewardedUnitId,
            out bool usingTestIds)
        {
            // SAFETY POLICY: Development builds with UseTestAdsInDevelopmentBuilds=true ALWAYS use Google's
            // official sample test IDs even when real production IDs are populated, preventing invalid traffic.
            if (isDevelopmentBuild && UseTestAdsInDevelopmentBuilds)
            {
                appId = GoogleTestAndroidAppId;
                bannerUnitId = GoogleTestBannerUnitId;
                interstitialUnitId = GoogleTestInterstitialUnitId;
                rewardedUnitId = GoogleTestRewardedUnitId;
                usingTestIds = true;
                return;
            }

            appId = (AdMobAndroidAppId ?? string.Empty).Trim();
            bannerUnitId = (BannerAdUnitId ?? string.Empty).Trim();
            interstitialUnitId = (InterstitialAdUnitId ?? string.Empty).Trim();
            rewardedUnitId = (RewardedAdUnitId ?? string.Empty).Trim();
            usingTestIds = IsGoogleTestId(appId) || IsGoogleTestId(rewardedUnitId) ||
                           IsGoogleTestId(interstitialUnitId) || IsGoogleTestId(bannerUnitId);
        }

        public void ResolveEffectiveUnityFallback(
            bool isDevelopmentBuild,
            out string gameId,
            out string bannerPlacement,
            out string interstitialPlacement,
            out string rewardedPlacement,
            out bool testMode)
        {
            gameId = (UnityAdsAndroidGameId ?? string.Empty).Trim();
            bannerPlacement = (UnityAdsBannerPlacementId ?? string.Empty).Trim();
            interstitialPlacement = (UnityAdsInterstitialPlacementId ?? string.Empty).Trim();
            rewardedPlacement = (UnityAdsRewardedPlacementId ?? string.Empty).Trim();
            testMode = isDevelopmentBuild && UseTestAdsInDevelopmentBuilds;
        }

        public bool HasValidIosProductionAdsConfig(out List<string> errors)
        {
            errors = new List<string>();
            if (!IsValidAppId(IosAdMobAppId))
                errors.Add("IosAdMobAppId must match ca-app-pub-XXXXXXXXXXXXXXXX~YYYYYYYYYY.");
            else if (IsGoogleTestId(IosAdMobAppId))
                errors.Add("IosAdMobAppId MUST NOT use Google's test publisher ID in Release builds.");

            if (!IsValidUnitId(IosRewardedAdUnitId))
                errors.Add("IosRewardedAdUnitId must match ca-app-pub-XXXXXXXXXXXXXXXX/YYYYYYYYYY.");
            else if (IsGoogleTestId(IosRewardedAdUnitId))
                errors.Add("IosRewardedAdUnitId MUST NOT use Google's test publisher ID in Release builds.");

            ValidateOptionalUnitId(IosBannerAdUnitId, "IosBannerAdUnitId", errors);
            ValidateOptionalUnitId(IosInterstitialAdUnitId, "IosInterstitialAdUnitId", errors);

            if (!string.IsNullOrWhiteSpace(IosUnityAdsGameId) && !IsValidUnityGameId(IosUnityAdsGameId))
                errors.Add("IosUnityAdsGameId must be a numeric Unity Ads Game ID (5-15 digits).");

            return errors.Count == 0;
        }

        public bool CanRunRealIosAds(bool isDevelopmentBuild)
        {
            return IosEnableAdsInRelease && HasValidIosProductionAdsConfig(out _);
        }

        public void ResolveEffectiveIosIds(
            out string appId,
            out string bannerUnitId,
            out string interstitialUnitId,
            out string rewardedUnitId)
        {
            appId = (IosAdMobAppId ?? string.Empty).Trim();
            bannerUnitId = (IosBannerAdUnitId ?? string.Empty).Trim();
            interstitialUnitId = (IosInterstitialAdUnitId ?? string.Empty).Trim();
            rewardedUnitId = (IosRewardedAdUnitId ?? string.Empty).Trim();
        }

        public void ResolveEffectiveIosUnityFallback(
            bool isDevelopmentBuild,
            out string gameId,
            out string bannerPlacement,
            out string interstitialPlacement,
            out string rewardedPlacement,
            out bool testMode)
        {
            gameId = (IosUnityAdsGameId ?? string.Empty).Trim();
            bannerPlacement = (IosUnityAdsBannerPlacementId ?? string.Empty).Trim();
            interstitialPlacement = (IosUnityAdsInterstitialPlacementId ?? string.Empty).Trim();
            rewardedPlacement = (IosUnityAdsRewardedPlacementId ?? string.Empty).Trim();
            testMode = isDevelopmentBuild && UseTestAdsInDevelopmentBuilds;
        }
    }

    /// <summary>
    /// Pure, unit-testable Release compliance validator supporting BOTH LUDORA release modes:
    /// - Live Ads Release (EnableAdsInRelease == true): enforces valid non-test production AdMob IDs,
    ///   implementation-scoped AdMob + UMP + Unity Ads dependencies, full R8 keep rules, and variant-scoped
    ///   manifests (never leaking Google test IDs into Release).
    /// - Free-Only Release (EnableAdsInRelease == false): enforces zero compiled Release ad SDKs,
    ///   zero unconditional AD_ID/AdServices permissions, and zero Release ad R8 keep rules.
    /// </summary>
    public static class LudoraReleaseComplianceValidator
    {
        private static readonly string[] AdGradleArtifacts =
        {
            "com.google.android.gms:play-services-ads",
            "com.google.android.ump:user-messaging-platform",
            "com.google.ads.mediation:",
            "com.unity3d.ads:unity-ads"
        };

        private static readonly string[] ForbiddenMainManifestPermissions =
        {
            "com.google.android.gms.permission.AD_ID",
            "android.permission.ACCESS_ADSERVICES_AD_ID",
            "android.permission.ACCESS_ADSERVICES_ATTRIBUTION",
            "android.permission.ACCESS_ADSERVICES_TOPICS"
        };

        private static readonly string[] AdProguardPrefixes =
        {
            "com.ludovibe.ads",
            "com.google.android.gms.ads",
            "com.google.android.ump",
            "com.google.ads.mediation",
            "com.unity3d.ads"
        };

        private static readonly Regex XmlCommentRegex =
            new Regex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex UsesPermissionTagRegex =
            new Regex(@"<uses-permission\b[^>]*>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static void ValidateFreeOnlyReleaseConfig(LudoraMonetizationConfig cfg, List<string> errors)
        {
            if (errors == null) return;
            if (cfg != null && cfg.EnableAdsInRelease)
            {
                errors.Add("LudoraMonetizationConfig.EnableAdsInRelease must be false for Free-Only Release builds.");
            }
        }

        public static void ValidateLiveAdsRelease(
            LudoraMonetizationConfig cfg,
            string gradleText,
            string mainManifestXml,
            string proguardText,
            List<string> errors)
        {
            if (errors == null) return;
            if (cfg == null)
            {
                errors.Add("LudoraMonetizationConfig is missing.");
                return;
            }

            if (!cfg.HasValidProductionAdsConfig(out var cfgErrors))
            {
                errors.AddRange(cfgErrors);
            }

            if (string.IsNullOrWhiteSpace(cfg.InterstitialAdUnitId))
                errors.Add("InterstitialAdUnitId must be configured when EnableAdsInRelease is true.");
            if (string.IsNullOrWhiteSpace(cfg.BannerAdUnitId))
                errors.Add("BannerAdUnitId must be configured when EnableAdsInRelease is true.");

            if (!string.IsNullOrWhiteSpace(cfg.UnityAdsAndroidGameId))
            {
                if (string.IsNullOrWhiteSpace(cfg.UnityAdsInterstitialPlacementId))
                    errors.Add("UnityAdsInterstitialPlacementId must be set when UnityAdsAndroidGameId is configured.");
                if (string.IsNullOrWhiteSpace(cfg.UnityAdsRewardedPlacementId))
                    errors.Add("UnityAdsRewardedPlacementId must be set when UnityAdsAndroidGameId is configured.");
            }

            // Gradle must compile AdMob, UMP, Unity Mediation, and Unity Ads into Release via implementation
            if (!string.IsNullOrWhiteSpace(gradleText))
            {
                string[] lines = gradleText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < AdGradleArtifacts.Length; k++)
                {
                    string artifact = AdGradleArtifacts[k];
                    bool hasImplementation = false;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        int commentIdx = line.IndexOf("//", StringComparison.Ordinal);
                        if (commentIdx >= 0) line = line.Substring(0, commentIdx);
                        string trimmed = line.Trim();
                        if (trimmed.StartsWith("implementation ", StringComparison.Ordinal) &&
                            trimmed.IndexOf(artifact, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hasImplementation = true;
                            break;
                        }
                    }

                    if (!hasImplementation)
                    {
                        errors.Add($"mainTemplate.gradle must declare 'implementation' for '{artifact}' when EnableAdsInRelease is true.");
                    }
                }
            }

            // Main manifest must never hardcode Google's sample test App ID (variant manifests inject Dev vs Release IDs)
            if (!string.IsNullOrWhiteSpace(mainManifestXml))
            {
                string stripped = XmlCommentRegex.Replace(mainManifestXml, string.Empty);
                if (stripped.IndexOf(LudoraMonetizationConfig.GoogleTestPublisherPrefix, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    errors.Add("Assets/Plugins/Android/AndroidManifest.xml must not hardcode Google test AdMob IDs.");
                }
            }

            // ProGuard / R8 must keep JNI bridge, AdMob, UMP, and Unity Ads fallback classes
            if (!string.IsNullOrWhiteSpace(proguardText))
            {
                for (int k = 0; k < AdProguardPrefixes.Length; k++)
                {
                    string pfx = AdProguardPrefixes[k];
                    if (proguardText.IndexOf(pfx, StringComparison.Ordinal) < 0)
                    {
                        errors.Add($"proguard-user.txt must include R8 keep rule for '{pfx}' when EnableAdsInRelease is true.");
                    }
                }
                if (proguardText.IndexOf("com.unity3d.services", StringComparison.Ordinal) < 0)
                {
                    errors.Add("proguard-user.txt must include R8 keep rule for 'com.unity3d.services' (Unity Ads BannerView fallback).");
                }
            }
        }

        public static void ValidateGradleText(string gradleText, List<string> errors)
        {
            if (errors == null || string.IsNullOrWhiteSpace(gradleText)) return;
            string[] lines = gradleText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int commentIdx = line.IndexOf("//", StringComparison.Ordinal);
                if (commentIdx >= 0) line = line.Substring(0, commentIdx);
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                for (int k = 0; k < AdGradleArtifacts.Length; k++)
                {
                    string artifact = AdGradleArtifacts[k];
                    if (trimmed.IndexOf(artifact, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    if (!trimmed.StartsWith("debugImplementation", StringComparison.Ordinal))
                    {
                        errors.Add($"mainTemplate.gradle line {i + 1}: '{artifact}' must use debugImplementation (found: '{trimmed}').");
                    }
                }
            }
        }

        public static void ValidateMainManifestText(string manifestXml, List<string> errors)
        {
            if (errors == null || string.IsNullOrWhiteSpace(manifestXml)) return;
            string stripped = XmlCommentRegex.Replace(manifestXml, string.Empty);

            if (stripped.IndexOf("com.google.android.gms.ads.APPLICATION_ID", StringComparison.Ordinal) >= 0)
            {
                errors.Add("Assets/Plugins/Android/AndroidManifest.xml must not declare com.google.android.gms.ads.APPLICATION_ID unconditionally (use variant manifests only).");
            }

            foreach (Match m in UsesPermissionTagRegex.Matches(stripped))
            {
                string tag = m.Value;
                bool isRemoval = tag.IndexOf("tools:node=\"remove\"", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isRemoval) continue;

                for (int k = 0; k < ForbiddenMainManifestPermissions.Length; k++)
                {
                    string perm = ForbiddenMainManifestPermissions[k];
                    if (tag.IndexOf(perm, StringComparison.Ordinal) >= 0)
                    {
                        errors.Add($"Assets/Plugins/Android/AndroidManifest.xml must not declare '{perm}' unconditionally (use variant manifests).");
                    }
                }
            }
        }

        public static void ValidateProguardText(string proguardText, List<string> errors)
        {
            if (errors == null || string.IsNullOrWhiteSpace(proguardText)) return;
            string[] lines = proguardText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#", StringComparison.Ordinal))
                    continue;

                bool isKeepRule = trimmed.StartsWith("-keep", StringComparison.OrdinalIgnoreCase);
                if (!isKeepRule) continue;

                for (int k = 0; k < AdProguardPrefixes.Length; k++)
                {
                    string pfx = AdProguardPrefixes[k];
                    if (trimmed.IndexOf(pfx, StringComparison.Ordinal) >= 0)
                    {
                        errors.Add($"proguard-user.txt line {i + 1}: advertising R8 keep rule '{pfx}' must not be present in Release Free-Only builds.");
                    }
                }
            }
        }
    }
}
