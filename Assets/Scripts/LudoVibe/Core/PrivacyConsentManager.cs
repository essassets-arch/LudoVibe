using System;
using System.Collections.Generic;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Explicit analytics privacy consent state.
    /// Unknown and Denied BOTH fail closed (analytics collection strictly disabled).
    /// </summary>
    public enum AnalyticsConsentState
    {
        Unknown = 0,
        Granted = 1,
        Denied = 2
    }

    /// <summary>
    /// Minimal key-value persistence seam for device-local privacy preferences.
    /// Keeps PrivacyConsentManager strictly decoupled from PlayerSaveData / UGS Cloud Save
    /// and fully testable without touching real PlayerPrefs.
    /// </summary>
    public interface IPrivacyConsentStore
    {
        bool HasKey(string key);
        string GetString(string key, string defaultValue = "");
        void SetString(string key, string value);
        void DeleteKey(string key);
        void Save();
    }

    public sealed class PlayerPrefsPrivacyConsentStore : IPrivacyConsentStore
    {
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);
        public string GetString(string key, string defaultValue = "") => PlayerPrefs.GetString(key, defaultValue);

        public void SetString(string key, string value)
        {
            if (LudoVibeApp.PersistenceFrozenForTests) return;
            PlayerPrefs.SetString(key, value ?? string.Empty);
        }

        public void DeleteKey(string key)
        {
            if (LudoVibeApp.PersistenceFrozenForTests) return;
            PlayerPrefs.DeleteKey(key);
        }

        public void Save()
        {
            if (LudoVibeApp.PersistenceFrozenForTests) return;
            PlayerPrefs.Save();
        }
    }

    public sealed class InMemoryPrivacyConsentStore : IPrivacyConsentStore
    {
        private readonly Dictionary<string, string> _data = new Dictionary<string, string>(StringComparer.Ordinal);

        public bool HasKey(string key) => _data.ContainsKey(key);

        public string GetString(string key, string defaultValue = "") =>
            _data.TryGetValue(key, out string value) ? value : defaultValue;

        public void SetString(string key, string value) => _data[key] = value ?? string.Empty;
        public void DeleteKey(string key) => _data.Remove(key);
        public void Save() { }
    }

    /// <summary>
    /// Independent, fail-closed Privacy &amp; Consent Manager for LUDORA.
    /// - Owns explicit AnalyticsConsentState (Unknown, Granted, Denied) persisted strictly on-device.
    /// - Never depends on AdMob, UMP, rewarded ads, or advertising initialization.
    /// - Reuses the existing FirebaseAnalyticsService (CloudAnalytics) rather than creating a second analytics stack.
    /// - Any missing, empty, malformed, version-mismatched, or unrecognized persisted state fails closed to Unknown.
    /// </summary>
    public sealed class PrivacyConsentManager
    {
        public const string PrefsKey = "ludora_privacy_consent_v1";
        public const int CurrentSchemaVersion = 1;

        private const string TokenGranted = "granted";
        private const string TokenDenied = "denied";

        [Serializable]
        private sealed class PersistedConsentRecord
        {
            public int SchemaVersion;
            public string AnalyticsConsent;
            public long UpdatedUtcTicks;
        }

        private readonly IPrivacyConsentStore _store;
        private readonly Func<DateTime> _utcNow;
        private FirebaseAnalyticsService _analytics;

        public AnalyticsConsentState AnalyticsState { get; private set; } = AnalyticsConsentState.Unknown;
        public bool IsAnalyticsGranted => AnalyticsState == AnalyticsConsentState.Granted;
        public bool NeedsUserDecision => AnalyticsState == AnalyticsConsentState.Unknown;
        public bool HasDecided => AnalyticsState != AnalyticsConsentState.Unknown;
        public bool WasCorruptStateDetected { get; private set; }
        public long LastUpdatedUtcTicks { get; private set; }

        public event Action<AnalyticsConsentState> OnConsentChanged;

        public PrivacyConsentManager(IPrivacyConsentStore store = null, Func<DateTime> utcNow = null)
        {
            _store = store ?? new PlayerPrefsPrivacyConsentStore();
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            ReloadFromStore();
        }

        /// <summary>
        /// Reloads persisted device consent safely. Missing or corrupt state always fails closed to Unknown.
        /// </summary>
        public void ReloadFromStore()
        {
            AnalyticsState = AnalyticsConsentState.Unknown;
            WasCorruptStateDetected = false;
            LastUpdatedUtcTicks = 0L;

            try
            {
                if (!_store.HasKey(PrefsKey))
                    return;

                string raw = _store.GetString(PrefsKey, string.Empty);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    WasCorruptStateDetected = true;
                    return;
                }

                var rec = JsonUtility.FromJson<PersistedConsentRecord>(raw);
                if (rec == null || rec.SchemaVersion != CurrentSchemaVersion || string.IsNullOrEmpty(rec.AnalyticsConsent))
                {
                    WasCorruptStateDetected = true;
                    return;
                }

                if (string.Equals(rec.AnalyticsConsent, TokenGranted, StringComparison.Ordinal))
                {
                    AnalyticsState = AnalyticsConsentState.Granted;
                    LastUpdatedUtcTicks = Math.Max(0L, rec.UpdatedUtcTicks);
                }
                else if (string.Equals(rec.AnalyticsConsent, TokenDenied, StringComparison.Ordinal))
                {
                    AnalyticsState = AnalyticsConsentState.Denied;
                    LastUpdatedUtcTicks = Math.Max(0L, rec.UpdatedUtcTicks);
                }
                else
                {
                    // Unknown or tampered token -> fail closed!
                    AnalyticsState = AnalyticsConsentState.Unknown;
                    WasCorruptStateDetected = true;
                }
            }
            catch
            {
                AnalyticsState = AnalyticsConsentState.Unknown;
                WasCorruptStateDetected = true;
            }
        }

        /// <summary>
        /// Binds the existing FirebaseAnalyticsService and immediately applies the restored consent decision.
        /// Collection stays strictly disabled whenever state is Unknown or Denied.
        /// </summary>
        public void BindAnalyticsService(FirebaseAnalyticsService analytics, bool logAppOpenIfGranted = true)
        {
            _analytics = analytics;
            ApplyCurrentStateToAnalytics(resetDataOnRevoke: false, logAppOpenIfGranted: logAppOpenIfGranted);
        }

        public void GrantAnalyticsConsent(bool logAppOpen = true) => SetAnalyticsConsent(true, logAppOpen);

        public void DenyAnalyticsConsent() => SetAnalyticsConsent(false, logAppOpen: false);

        /// <summary>
        /// Records an explicit user decision (Granted or Denied), persists it locally, and updates Firebase Analytics.
        /// Transitioning Granted -> Denied triggers native resetAnalyticsData() to purge buffered analytics state.
        /// </summary>
        public void SetAnalyticsConsent(bool granted, bool logAppOpen = true)
        {
            bool wasGranted = AnalyticsState == AnalyticsConsentState.Granted;
            AnalyticsConsentState next = granted ? AnalyticsConsentState.Granted : AnalyticsConsentState.Denied;

            AnalyticsState = next;
            WasCorruptStateDetected = false;
            LastUpdatedUtcTicks = _utcNow().Ticks;

            PersistRecord(granted, LastUpdatedUtcTicks);
            ApplyCurrentStateToAnalytics(resetDataOnRevoke: wasGranted && !granted, logAppOpenIfGranted: logAppOpen);
            OnConsentChanged?.Invoke(next);
        }

        /// <summary>
        /// Resets persisted consent back to Unknown (Not Decided) and disables analytics collection.
        /// </summary>
        public void ResetToUnknown()
        {
            bool wasGranted = AnalyticsState == AnalyticsConsentState.Granted;
            AnalyticsState = AnalyticsConsentState.Unknown;
            WasCorruptStateDetected = false;
            LastUpdatedUtcTicks = 0L;

            try
            {
                _store.DeleteKey(PrefsKey);
                _store.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Privacy] Failed clearing consent record: {e.Message}");
            }

            ApplyCurrentStateToAnalytics(resetDataOnRevoke: wasGranted, logAppOpenIfGranted: false);
            OnConsentChanged?.Invoke(AnalyticsConsentState.Unknown);
        }

        private void ApplyCurrentStateToAnalytics(bool resetDataOnRevoke, bool logAppOpenIfGranted)
        {
            if (_analytics == null) return;
            bool allowAnalytics = AnalyticsState == AnalyticsConsentState.Granted;
            _analytics.ApplyAnalyticsConsent(allowAnalytics, resetDataOnRevoke: resetDataOnRevoke);
            if (allowAnalytics && logAppOpenIfGranted)
                _analytics.LogAppOpenOnce();
        }

        private void PersistRecord(bool granted, long utcTicks)
        {
            try
            {
                var rec = new PersistedConsentRecord
                {
                    SchemaVersion = CurrentSchemaVersion,
                    AnalyticsConsent = granted ? TokenGranted : TokenDenied,
                    UpdatedUtcTicks = utcTicks
                };
                _store.SetString(PrefsKey, JsonUtility.ToJson(rec));
                _store.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Privacy] Failed saving consent choice: {e.Message}");
            }
        }
    }
}
