using System;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Single authoritative No-Ads entitlement service for LUDORA.
    /// - Enforces additive UTC stacking (never overwrites existing valid expiry).
    /// - Sanitizes corrupt negative, pre-2020, or far-future expiry ticks safely without crashing or poisoning Cloud Save.
    /// - Emits OnActivated and OnExpired lifecycle events (detecting mid-session expiration cleanly).
    /// - Formats accurate human-readable remaining duration for RenewNoAds and Profile screens.
    /// </summary>
    public sealed class NoAdsEntitlementService
    {
        public const int MaxEntitlementDays = 3650; // 10-year sanity ceiling against corrupt save data
        public const double MaxSingleGrantHours = 8760.0; // 1-year ceiling per single grant
        public static readonly long MinValidUtcTicks = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;

        private readonly GameStateManager _state;
        private readonly Func<DateTime> _utcNow;
        private bool _lastObservedActive;

        public event Action<string, double, DateTime> OnActivated;
        public event Action OnExpired;

        public NoAdsEntitlementService(GameStateManager state, Func<DateTime> utcNow = null)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            SanitizeCurrentState();
            _lastObservedActive = IsActive;
        }

        public static long SanitizeExpiryTicks(long rawTicks, DateTime nowUtc)
        {
            if (rawTicks <= 0 || rawTicks < MinValidUtcTicks)
                return 0L;

            long maxAllowedTicks = nowUtc.AddDays(MaxEntitlementDays).Ticks;
            if (rawTicks > maxAllowedTicks)
                return 0L; // Corrupt / tampered far-future timestamp -> fail safely

            return rawTicks;
        }

        public void SanitizeCurrentState()
        {
            if (_state?.Data == null) return;
            DateTime now = _utcNow();
            long clean = SanitizeExpiryTicks(_state.Data.NoAdsExpiryUtcTicks, now);
            if (_state.Data.NoAdsExpiryUtcTicks != clean)
            {
                _state.Data.NoAdsExpiryUtcTicks = clean;
            }
            SyncDerivedDays(now);
        }

        public bool IsActive
        {
            get
            {
                if (_state?.Data == null) return false;
                DateTime now = _utcNow();
                long clean = SanitizeExpiryTicks(_state.Data.NoAdsExpiryUtcTicks, now);
                if (clean != _state.Data.NoAdsExpiryUtcTicks)
                    _state.Data.NoAdsExpiryUtcTicks = clean;
                SyncDerivedDays(now);
                return clean > now.Ticks;
            }
        }

        public DateTime ExpiryUtc
        {
            get
            {
                DateTime now = _utcNow();
                long clean = _state?.Data != null ? SanitizeExpiryTicks(_state.Data.NoAdsExpiryUtcTicks, now) : 0L;
                return clean > 0L ? new DateTime(clean, DateTimeKind.Utc) : DateTime.MinValue;
            }
        }

        public TimeSpan RemainingTime
        {
            get
            {
                DateTime now = _utcNow();
                long clean = _state?.Data != null ? SanitizeExpiryTicks(_state.Data.NoAdsExpiryUtcTicks, now) : 0L;
                if (clean <= now.Ticks) return TimeSpan.Zero;
                return TimeSpan.FromTicks(clean - now.Ticks);
            }
        }

        public int RemainingDays
        {
            get
            {
                TimeSpan rem = RemainingTime;
                if (rem <= TimeSpan.Zero) return 0;
                return Mathf.Clamp(Mathf.CeilToInt((float)rem.TotalDays), 1, MaxEntitlementDays);
            }
        }

        /// <summary>
        /// Stacks additional No-Ads hours additively onto any active UTC expiry (or from nowUtc if expired).
        /// Returns false if hours are invalid or idempotencyTxId was already consumed.
        /// </summary>
        public bool GrantHours(double hours, string sourcePlacementId, string idempotencyTxId = null)
        {
            if (_state?.Data == null || double.IsNaN(hours) || double.IsInfinity(hours) || hours <= 0.0 || hours > MaxSingleGrantHours)
                return false;

            if (!string.IsNullOrEmpty(idempotencyTxId) && !_state.RecordTransactionId(idempotencyTxId))
                return false;

            DateTime now = _utcNow();
            long currentClean = SanitizeExpiryTicks(_state.Data.NoAdsExpiryUtcTicks, now);
            DateTime baseUtc = currentClean > now.Ticks ? new DateTime(currentClean, DateTimeKind.Utc) : now;
            DateTime maxUtc = now.AddDays(MaxEntitlementDays);
            DateTime targetUtc = baseUtc.AddHours(hours);
            if (targetUtc > maxUtc) targetUtc = maxUtc;

            _state.Data.NoAdsExpiryUtcTicks = targetUtc.Ticks;
            SyncDerivedDays(now);
            _state.Save();

            _lastObservedActive = true;
            OnActivated?.Invoke(sourcePlacementId ?? string.Empty, hours, targetUtc);
            return true;
        }

        /// <summary>
        /// Detects mid-session expiration transitions so Banners/Interstitials reactivate cleanly and
        /// no_ads_expired analytics fire without waiting for a screen reload.
        /// </summary>
        public bool Tick()
        {
            bool nowActive = IsActive;
            if (_lastObservedActive && !nowActive)
            {
                _lastObservedActive = false;
                _state.Save();
                OnExpired?.Invoke();
                return true;
            }
            _lastObservedActive = nowActive;
            return false;
        }

        public string FormatRenewHeadline()
        {
            TimeSpan rem = RemainingTime;
            if (rem <= TimeSpan.Zero) return "GO AD-FREE TODAY!";
            if (rem.TotalHours < 24.0) return $"{Mathf.Max(1, Mathf.CeilToInt((float)rem.TotalHours))} HOURS LEFT!";
            int days = (int)rem.TotalDays;
            int hrs = rem.Hours;
            return hrs > 0 ? $"{days}D {hrs}H LEFT!" : $"{days} {(days == 1 ? "DAY" : "DAYS")} LEFT!";
        }

        public string FormatCurrentCardBody()
        {
            TimeSpan rem = RemainingTime;
            if (rem <= TimeSpan.Zero)
                return "NONE\n<size=22>STANDARD ADS ACTIVE</size>";
            if (rem.TotalHours < 24.0)
                return $"{Mathf.Max(1, Mathf.CeilToInt((float)rem.TotalHours))} HOURS\n<size=22>AD-FREE ACTIVE</size>";
            int days = RemainingDays;
            return $"{days} {(days == 1 ? "DAY" : "DAYS")}\n<size=22>AD-FREE REMAINING</size>";
        }

        private void SyncDerivedDays(DateTime nowUtc)
        {
            if (_state?.Data == null) return;
            long ticks = _state.Data.NoAdsExpiryUtcTicks;
            if (ticks > nowUtc.Ticks)
            {
                double remDays = TimeSpan.FromTicks(ticks - nowUtc.Ticks).TotalDays;
                _state.Data.NoAdsDays = Mathf.Clamp(Mathf.CeilToInt((float)remDays), 1, MaxEntitlementDays);
            }
            else
            {
                _state.Data.NoAdsDays = 0;
            }
        }
    }
}
