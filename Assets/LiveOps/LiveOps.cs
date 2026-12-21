using System;
using System.Threading.Tasks;
using Unity.Services.RemoteConfig;
using UnityEngine;

public readonly struct LiveOpsAppConfig
{
    public readonly bool FromRemote;
    public readonly bool LiveOpsEnabled;
    public readonly bool ForceUpdateEnabled;
    public readonly long MinSupportedVersionCode;
    public readonly string MinSupportedVersionName;
    public readonly string LatestVersionName;
    public readonly string UpdateMessage;
    public readonly string PlayStoreUrl;

    public LiveOpsAppConfig(
        bool fromRemote,
        bool liveOpsEnabled,
        bool forceUpdateEnabled,
        long minSupportedVersionCode,
        string minSupportedVersionName,
        string latestVersionName,
        string updateMessage,
        string playStoreUrl)
    {
        FromRemote = fromRemote;
        LiveOpsEnabled = liveOpsEnabled;
        ForceUpdateEnabled = forceUpdateEnabled;
        MinSupportedVersionCode = minSupportedVersionCode;
        MinSupportedVersionName = minSupportedVersionName ?? string.Empty;
        LatestVersionName = latestVersionName ?? string.Empty;
        UpdateMessage = updateMessage ?? string.Empty;
        PlayStoreUrl = playStoreUrl ?? string.Empty;
    }

    public static LiveOpsAppConfig DefaultFallback => new LiveOpsAppConfig(
        fromRemote: false,
        liveOpsEnabled: true,
        forceUpdateEnabled: false,
        minSupportedVersionCode: 0L,
        minSupportedVersionName: string.Empty,
        latestVersionName: string.Empty,
        updateMessage: string.Empty,
        playStoreUrl: string.Empty);
}

// Added by `unity projects create` and extended for mandatory app update settings.
// Reads Remote Config once per startup/focus so liveops_enabled and force-update
// rules stay in sync without duplicate network calls.
public static class LiveOps
{
    public const string EnabledKey                 = "liveops_enabled";
    public const string ForceUpdateEnabledKey      = "android_force_update_enabled";
    public const string MinSupportedVersionCodeKey = "android_min_supported_version_code";
    public const string MinSupportedVersionNameKey = "android_min_supported_version_name";
    public const string LatestVersionNameKey       = "android_latest_version_name";
    public const string UpdateMessageKey           = "android_update_message";
    public const string PlayStoreUrlKey            = "android_play_store_url";

    struct UserAttributes { }
    struct AppAttributes { }

    public static async Task<LiveOpsAppConfig> FetchAppConfigAsync()
    {
        try
        {
            if (!await PlayerAuthentication.SignedIn)
            {
                return LiveOpsAppConfig.DefaultFallback;
            }

            var config = await RemoteConfigService.Instance.FetchConfigsAsync(
                new UserAttributes(), new AppAttributes());

            bool isRemote = config.origin == ConfigOrigin.Remote;
            return new LiveOpsAppConfig(
                fromRemote: isRemote,
                liveOpsEnabled: config.GetBool(EnabledKey, true),
                forceUpdateEnabled: config.GetBool(ForceUpdateEnabledKey, false),
                minSupportedVersionCode: Math.Max(0L, config.GetLong(MinSupportedVersionCodeKey, 0L)),
                minSupportedVersionName: config.GetString(MinSupportedVersionNameKey, string.Empty) ?? string.Empty,
                latestVersionName: config.GetString(LatestVersionNameKey, string.Empty) ?? string.Empty,
                updateMessage: config.GetString(UpdateMessageKey, string.Empty) ?? string.Empty,
                playStoreUrl: config.GetString(PlayStoreUrlKey, string.Empty) ?? string.Empty);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Remote Config fetch failed, using safe fallback: {e.Message}");
            return LiveOpsAppConfig.DefaultFallback;
        }
    }

    // Whether the live features are on. A missing key, a failed sign-in or a
    // failed fetch reads as on, so an outage never turns the game off. Call
    // it in Play mode: the sign-in it waits for starts when a scene loads.
    public static async Task<bool> IsEnabledAsync()
    {
        LiveOpsAppConfig cfg = await FetchAppConfigAsync();
        return cfg.LiveOpsEnabled;
    }
}
