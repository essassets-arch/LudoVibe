using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Subscribes to LudoVibeApp.Analytics.OnTracked and forwards sanitized, consent-gated events
    /// to Google Analytics (Firebase Analytics / GA4) via the lightweight Android bridge.
    /// Zero PII is ever transmitted (emails, tokens, passwords, raw IDs are stripped).
    /// </summary>
    public sealed class FirebaseAnalyticsService : IDisposable
    {
        private const string BridgeClass = "com.ludovibe.analytics.LudoraAnalyticsBridge";
        private const int MaxEventNameLen = 40;
        private const int MaxParamCount = 25;
        private const int MaxParamValueLen = 100;

        private static readonly HashSet<string> BlockedParamKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "email", "e_mail", "token", "id_token", "access_token", "password",
            "phone", "mobile", "name", "display_name", "player_name", "fcm_token", "fid"
        };

        private static readonly Regex InvalidNameChars =
            new Regex(@"[^a-zA-Z0-9_]", RegexOptions.Compiled);

        private readonly bool _enabled;
        private GameplayAnalytics _source;
        private bool _analyticsConsentGranted;
        private bool _adsConsentGranted;
        private bool _disposed;

        public bool IsEnabled => _enabled;
        public bool AnalyticsConsentGranted => _analyticsConsentGranted;
        public bool AdsConsentGranted => _adsConsentGranted;

        public FirebaseAnalyticsService(bool enabled)
        {
            _enabled = enabled;
        }

        public void Attach(GameplayAnalytics analytics)
        {
            if (_source != null)
                _source.OnTracked -= HandleTracked;
            _source = analytics;
            if (_source != null && _enabled)
                _source.OnTracked += HandleTracked;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_source != null)
            {
                _source.OnTracked -= HandleTracked;
                _source = null;
            }
        }

        /// <summary>
        /// Updates Firebase Consent Mode v2 flags once Google UMP consent resolves.
        /// Collection stays disabled until explicitly allowed here.
        /// </summary>
        public void ApplyConsent(bool analyticsGranted, bool adsGranted, bool adPersonalizationGranted)
        {
            _analyticsConsentGranted = analyticsGranted;
            _adsConsentGranted = adsGranted;
            if (!_enabled) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("setConsent", activity, analyticsGranted, adsGranted, adPersonalizationGranted);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Analytics] setConsent skipped: {e.Message}");
            }
#endif
        }

        public void LogEvent(string eventName, Dictionary<string, object> props = null)
        {
            if (!_enabled || !_analyticsConsentGranted) return;
            string safeName = SanitizeIdentifier(eventName, MaxEventNameLen);
            if (string.IsNullOrEmpty(safeName)) return;
            string json = BuildSanitizedParamsJson(props);

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("logEvent", activity, safeName, json);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Analytics] logEvent failed ({safeName}): {e.Message}");
            }
#endif
        }

        public void SetUserProperty(string propertyName, string value)
        {
            if (!_enabled || !_analyticsConsentGranted) return;
            string safeKey = SanitizeIdentifier(propertyName, 24);
            if (string.IsNullOrEmpty(safeKey) || BlockedParamKeys.Contains(safeKey)) return;
            string safeVal = (value ?? string.Empty).Trim();
            if (safeVal.Length > 36) safeVal = safeVal.Substring(0, 36);

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("setUserProperty", activity, safeKey, safeVal);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Analytics] setUserProperty skipped: {e.Message}");
            }
#endif
        }

        private void HandleTracked(GameplayAnalytics.AnalyticsRecord record)
        {
            if (record == null) return;
            var merged = new Dictionary<string, object>();
            if (record.Props != null)
            {
                foreach (var kv in record.Props)
                    merged[kv.Key] = kv.Value;
            }
            if (!string.IsNullOrEmpty(record.MatchId) && !merged.ContainsKey("has_match_id"))
                merged["has_match_id"] = true;
            LogEvent(record.EventName, merged);
        }

        public static string SanitizeIdentifier(string raw, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string cleaned = InvalidNameChars.Replace(raw.Trim().ToLowerInvariant(), "_");
            while (cleaned.Contains("__"))
                cleaned = cleaned.Replace("__", "_");
            cleaned = cleaned.Trim('_');
            if (string.IsNullOrEmpty(cleaned)) return string.Empty;
            if (!char.IsLetter(cleaned[0]))
                cleaned = "ev_" + cleaned;
            return cleaned.Length > maxLen ? cleaned.Substring(0, maxLen) : cleaned;
        }

        public static string BuildSanitizedParamsJson(Dictionary<string, object> props)
        {
            if (props == null || props.Count == 0) return "{}";
            var sb = new StringBuilder(128);
            sb.Append('{');
            int emitted = 0;

            foreach (var kv in props)
            {
                if (emitted >= MaxParamCount) break;
                string key = SanitizeIdentifier(kv.Key, MaxEventNameLen);
                if (string.IsNullOrEmpty(key) || BlockedParamKeys.Contains(key) || kv.Value == null)
                    continue;

                if (emitted > 0) sb.Append(',');
                sb.Append('"').Append(EscapeJson(key)).Append("\":");

                if (kv.Value is bool b)
                    sb.Append(b ? "true" : "false");
                else if (kv.Value is int i)
                    sb.Append(i.ToString(CultureInfo.InvariantCulture));
                else if (kv.Value is long l)
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                else if (kv.Value is float f && !float.IsNaN(f) && !float.IsInfinity(f))
                    sb.Append(f.ToString("G", CultureInfo.InvariantCulture));
                else if (kv.Value is double d && !double.IsNaN(d) && !double.IsInfinity(d))
                    sb.Append(d.ToString("G", CultureInfo.InvariantCulture));
                else
                {
                    string str = Convert.ToString(kv.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                    if (str.Length > MaxParamValueLen) str = str.Substring(0, MaxParamValueLen);
                    sb.Append('"').Append(EscapeJson(str)).Append('"');
                }
                emitted++;
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 4);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append(' ');
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
