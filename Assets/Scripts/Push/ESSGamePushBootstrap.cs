using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ESS.MultiGameNotifications.Core;
using ESS.MultiGameNotifications.Networking;
using ESS.MultiGameNotifications.Utilities;
using UnityEngine;

namespace ESS.GamePush
{
    /// <summary>
    /// LUDORA bootstrap for the shared ESS Multi-Game Push Notifications SDK (com.ess.multigame-notifications v1.1.0).
    /// Runs automatically after the first scene loads; never blocks gameplay.
    /// Android only at runtime (the SDK no-ops in the Editor / other platforms).
    /// </summary>
    public static class ESSGamePushBootstrap
    {
        // ======================= LUDORA PER-GAME CONSTANTS =======================
        public const string GameDisplayName       = "Ludora";
        public const string ExpectedPackageName   = "com.emperorsmartsolutions.ludora";
        public const string ExpectedFirebaseAppId = "1:403886749307:android:fe9c8d7e89ea61c696d4de";
        public const string DefaultChannelId      = "ess_ludora_alerts";
        public const string DefaultChannelName    = "Ludora Alerts";
        public const string GameDeepLinkScheme    = "ludora";

        // Shared central ESS infrastructure (never change for approved games)
        public const string CentralFirebaseProjectId = "ess-multigame-notifications";
        public const string CentralBackendBaseUrl    = "https://push-api.emperorsmartsolutions.com";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializePushNotifications()
        {
#if !UNITY_ANDROID || UNITY_EDITOR
            // Push registration only makes sense on a real Android device build.
            return;
#else
            ESSNotificationSettings settings = ScriptableObject.CreateInstance<ESSNotificationSettings>();
            ApplyLudoraSettings(settings);
#if DEVELOPMENT_BUILD
            settings.EnableDebugLogging = true;
#endif

            IESSAttestationProvider attestationProvider = null;

#if DEVELOPMENT_BUILD
            // Compiled ONLY into local Development QA builds; stripped from Play Store release AABs.
            // Never commit `ess_pilot_dev_override.json` or leave it inside Assets/Resources/.
            TextAsset devOverride = Resources.Load<TextAsset>("ess_pilot_dev_override");
            if (devOverride != null && !string.IsNullOrWhiteSpace(devOverride.text))
            {
                Dictionary<string, object> parsed = ESSJsonCodec.ParseObject(devOverride.text, out _);
                string tunnelUrl = ESSJsonCodec.GetString(parsed, "backendBaseUrl");
                string devToken  = ESSJsonCodec.GetString(parsed, "devAttestationToken");
                if (!string.IsNullOrWhiteSpace(tunnelUrl) && tunnelUrl.StartsWith("https://"))
                {
                    settings.BackendBaseUrl = tunnelUrl.Trim();
                    ESSNotificationLogger.Info($"{GameDisplayName} [DEV]: Using QA HTTPS backend {settings.BackendBaseUrl}");
                }
                if (!string.IsNullOrWhiteSpace(devToken))
                {
                    attestationProvider = new DevQaAttestationProvider(devToken.Trim());
                }
            }
#endif

            ESSNotificationManager manager = ESSNotificationManager.EnsureInstance(settings, autoInitialize: false);

            manager.OnRegistrationUpdated += reg =>
                ESSNotificationLogger.Info(
                    $"{GameDisplayName} push registered ({reg.RegistrationType}, {ESSNotificationLogger.MaskIdentifier(reg.Identifier)}).");

            manager.OnRegistrationFailed += err =>
                ESSNotificationLogger.Warn($"{GameDisplayName} push registration deferred: [{err.Code}] {err.Message}");

            manager.OnForegroundNotification += payload =>
                ESSNotificationLogger.Info($"{GameDisplayName} foreground push: {payload.Title}");

            manager.OnNotificationOpened += payload =>
                ESSNotificationLogger.Info($"{GameDisplayName} opened from push campaign '{payload.CampaignId}'.");

            manager.OnDeepLinkRequested += (deepLink, _) =>
                ESSNotificationLogger.Info($"{GameDisplayName} validated push deep link: {deepLink}");

            // Async, non-blocking. Play Integrity App Check provider is auto-wired by SDK v1.1.0.
            _ = manager.InitializeAsync(settings, attestationProvider);
#endif
        }

        /// <summary>Single source of truth for LUDORA push settings (used by runtime and the Editor helper).</summary>
        public static void ApplyLudoraSettings(ESSNotificationSettings s)
        {
            s.GameDisplayName               = GameDisplayName;
            s.ExpectedPackageName           = ExpectedPackageName;
            s.ExpectedFirebaseProjectId     = CentralFirebaseProjectId;
            s.ExpectedFirebaseAppId         = ExpectedFirebaseAppId;

            s.BackendBaseUrl                = CentralBackendBaseUrl;
            s.RegistrationEndpointPath      = "/api/v1/installations/register";
            s.RevocationEndpointPath        = "/api/v1/installations/revoke";
            s.TelemetryEndpointPath         = "/api/v1/events/ingest";
            s.AllowCleartextHttpInDevBuilds = false;

            s.EnableNotifications           = true;
            s.EnableBackendRegistration     = true;
            s.EnableTelemetryReporting      = true;
            s.EnableDebugLogging            = false;
            s.ProviderPreference            = ESSPushProviderPreference.NativeAndroidFidBridge;

            // Production Play Integrity App Check (zero static secrets inside the APK/AAB)
            s.EnablePlayIntegrityAppCheck   = true;
            s.AllowDebugAppCheckInDevBuilds = false;

            // Android 13+ POST_NOTIFICATIONS prompt shown once on first launch; never nags if denied.
            s.PermissionPromptMode          = ESSPermissionPromptMode.PromptOnceOnFirstInit;
            s.DefaultChannelId              = DefaultChannelId;
            s.DefaultChannelName            = DefaultChannelName;
            s.DefaultChannelDescription     = $"Daily rewards, events, and updates for {GameDisplayName}.";
            s.AllowedDeepLinkSchemes        = new[] { "essgame", GameDeepLinkScheme, "https" };
            s.ReservedNonPushDeepLinkPrefixes = new[] { "carromclash://oauth" };
        }

        /// <summary>Use only if PermissionPromptMode is switched to ManualOnly. Safe no-op if already decided.</summary>
        public static void RequestPermissionAtGoodMoment()
        {
            ESSNotificationManager.Instance?.RequestNotificationPermission();
        }

#if DEVELOPMENT_BUILD && UNITY_ANDROID && !UNITY_EDITOR
        private sealed class DevQaAttestationProvider : IESSAttestationProvider
        {
            private readonly string _token;

            public DevQaAttestationProvider(string token) => _token = token;

            public Task<ESSAttestationProof> GetAttestationProofAsync(string packageName, CancellationToken cancellationToken)
            {
                return Task.FromResult(new ESSAttestationProof
                {
                    HeaderName   = "X-ESS-Dev-Attestation",
                    TokenValue   = _token,
                    ProviderType = "DEV_PILOT"
                });
            }
        }
#endif
    }
}
