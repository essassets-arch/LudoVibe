using System;
using System.IO;
using UnityEngine;
using UnityEngine.CrashReportHandler;

namespace LudoVibe
{
    /// <summary>
    /// Privacy-safe crash diagnostics wrapper powered by Unity Cloud Diagnostics (CrashReportHandler)
    /// plus local last-exception persistence for physical QA troubleshooting.
    /// Strictly records non-PII technical metadata only (never email addresses, tokens, or player names).
    /// Disabled automatically when LudoVibeApp.SuppressLiveServicesForTests is true.
    /// </summary>
    public static class CrashDiagnosticsService
    {
        private static bool _initialized;
        private static string _lastRecordedException = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (_initialized)
                Application.logMessageReceived -= OnLogMessageReceived;
            _initialized = false;
            _lastRecordedException = string.Empty;
        }

        public static string LastRecordedException => _lastRecordedException;

        public static void Initialize(bool suppressForTests)
        {
            if (suppressForTests)
            {
                SafeSetCaptureEnabled(false);
                return;
            }

            SafeSetCaptureEnabled(!Application.isEditor);
            SetMetadata("app_version", Application.version);
            SetMetadata("platform", Application.platform.ToString());
            SetMetadata("release_edition", "free_v1");
            SetMetadata("build_kind", Debug.isDebugBuild ? "development" : "release");

            if (!_initialized)
            {
                Application.logMessageReceived += OnLogMessageReceived;
                _initialized = true;
            }
        }

        public static void SetContext(string screen, string mode, string authKind, string onlineRole = "offline")
        {
            if (LudoVibeApp.SuppressLiveServicesForTests) return;
            SetMetadata("active_screen", SanitizeValue(screen));
            SetMetadata("game_mode", SanitizeValue(mode));
            SetMetadata("auth_kind", SanitizeValue(authKind));
            SetMetadata("online_role", SanitizeValue(onlineRole));
        }

        public static void SetMetadata(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key) || LudoVibeApp.SuppressLiveServicesForTests) return;
            try
            {
                CrashReportHandler.SetUserMetadata(key.Trim(), SanitizeValue(value));
            }
            catch
            {
                // Non-fatal on platforms/editor contexts where CrashReportHandler is stubbed
            }
        }

        private static void SafeSetCaptureEnabled(bool enabled)
        {
            try
            {
                CrashReportHandler.enableCaptureExceptions = enabled;
                CrashReportHandler.logBufferSize = 30;
            }
            catch
            {
                // Ignore if platform does not expose native CrashReportHandler
            }
        }

        private static void OnLogMessageReceived(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Exception) return;
            if (LudoVibeApp.SuppressLiveServicesForTests || LudoVibeApp.PersistenceFrozenForTests) return;

            string safeCond = SanitizeValue(condition, 240);
            string safeTrace = SanitizeValue(stackTrace, 600);
            _lastRecordedException = $"{DateTime.UtcNow:O} | {safeCond}";

            try
            {
                string path = Path.Combine(Application.persistentDataPath, "last_crash_diagnostic.txt");
                File.WriteAllText(path,
                    $"TimestampUtc: {DateTime.UtcNow:O}\n" +
                    $"Version: {Application.version}\n" +
                    $"Platform: {Application.platform}\n" +
                    $"Condition: {safeCond}\n" +
                    $"StackTrace:\n{safeTrace}\n");
            }
            catch
            {
                // Never throw inside log handler
            }
        }

        public static string SanitizeValue(string raw, int maxLen = 64)
        {
            if (string.IsNullOrEmpty(raw)) return "none";
            string cleaned = raw.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (cleaned.Length > maxLen) cleaned = cleaned.Substring(0, maxLen);
            return cleaned;
        }
    }
}
