using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Non-secret client configuration for AdMob + Unity Ads (mediated) and Google Analytics (GA4).
    /// Saved at Assets/Resources/LudoraMonetizationConfig.asset via Emperor -> Monetization.
    /// Production builds FAIL CLOSED if EnableAds is false or real production IDs are missing/test IDs.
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

        [Header("Master Switches")]
        [Tooltip("Enable live AdMob + Unity Ads mediation in Release builds (requires real production IDs below).")]
        public bool EnableAdsInRelease = false;

        [Tooltip("Enable Google's official sample test ads inside local Development builds for QA.")]
        public bool UseTestAdsInDevelopmentBuilds = true;

        [Tooltip("Enable Google Analytics (Firebase Analytics / GA4) event forwarding after consent resolves.")]
        public bool EnableGoogleAnalytics = true;

        [Header("AdMob Production IDs (Android)")]
        public string AdMobAndroidAppId = string.Empty;
        public string BannerAdUnitId = string.Empty;
        public string InterstitialAdUnitId = string.Empty;
        public string RewardedAdUnitId = string.Empty;

        [Header("Unity Ads Mediation Reference (Configured in AdMob Console)")]
        public string UnityAdsAndroidGameId = string.Empty;

        [Header("Frequency Caps & Policy")]
        [Min(30)]
        public int InterstitialCooldownSeconds = 120;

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

            if (!string.IsNullOrWhiteSpace(BannerAdUnitId))
            {
                if (!IsValidUnitId(BannerAdUnitId))
                    errors.Add("BannerAdUnitId format is invalid.");
                else if (IsGoogleTestId(BannerAdUnitId))
                    errors.Add("BannerAdUnitId MUST NOT use Google's test publisher ID in Release builds.");
            }

            if (!string.IsNullOrWhiteSpace(InterstitialAdUnitId))
            {
                if (!IsValidUnitId(InterstitialAdUnitId))
                    errors.Add("InterstitialAdUnitId format is invalid.");
                else if (IsGoogleTestId(InterstitialAdUnitId))
                    errors.Add("InterstitialAdUnitId MUST NOT use Google's test publisher ID in Release builds.");
            }

            return errors.Count == 0;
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
            if (isDevelopmentBuild && UseTestAdsInDevelopmentBuilds && !HasValidProductionAdsConfig(out _))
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
            usingTestIds = IsGoogleTestId(appId) || IsGoogleTestId(rewardedUnitId);
        }
    }
}
