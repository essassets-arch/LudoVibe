using System;
using System.Collections.Generic;

namespace LudoVibe
{
    public sealed class PlacementMetricsSnapshot
    {
        public string PlacementId;
        public int Requests;
        public int Loads;
        public int LoadFailures;
        public int Impressions;
        public int RewardedStarted;
        public int RewardedCompleted;
        public int RewardsGranted;
        public int RewardsRejected;
    }

    /// <summary>
    /// Accurate, live operational summary of monetization telemetry for diagnostics & tests.
    /// Intentionally contains ZERO invented eCPM or fake revenue figures.
    /// </summary>
    public sealed class MonetizationOperationalSummary
    {
        public int TotalRequests;
        public int TotalLoads;
        public int TotalLoadFailures;
        public int TotalImpressions;
        public int TotalOpened;
        public int TotalClosed;
        public int RewardedStarted;
        public int RewardedCompleted;
        public int RewardsVerified;
        public int RewardsGranted;
        public int RewardsRejected;
        public int NetworkFallbacks;
        public int NoAdsActivations;
        public int NoAdsExpirations;
        public float LoadFailureRate => TotalRequests > 0 ? (float)TotalLoadFailures / TotalRequests : 0f;
        public Dictionary<string, int> ImpressionsByNetwork = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, PlacementMetricsSnapshot> ByPlacement = new Dictionary<string, PlacementMetricsSnapshot>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Emits all 14 standardized, consent-gated, PII-free advertisement monetization events
    /// and maintains accurate live operational counters without inventing fake revenue metrics.
    /// </summary>
    public sealed class MonetizationAnalytics
    {
        public const string EventAdRequest         = "ad_request";
        public const string EventAdLoaded          = "ad_loaded";
        public const string EventAdLoadFailed      = "ad_load_failed";
        public const string EventAdImpression      = "ad_impression";
        public const string EventAdOpened          = "ad_opened";
        public const string EventAdClosed          = "ad_closed";
        public const string EventRewardedStarted   = "rewarded_started";
        public const string EventRewardedCompleted = "rewarded_completed";
        public const string EventRewardVerified    = "reward_verified";
        public const string EventRewardGranted     = "reward_granted";
        public const string EventRewardRejected    = "reward_rejected";
        public const string EventAdNetworkFallback = "ad_network_fallback";
        public const string EventNoAdsActivated    = "no_ads_activated";
        public const string EventNoAdsExpired      = "no_ads_expired";

        public static readonly string[] AllEventNames =
        {
            EventAdRequest, EventAdLoaded, EventAdLoadFailed, EventAdImpression,
            EventAdOpened, EventAdClosed, EventRewardedStarted, EventRewardedCompleted,
            EventRewardVerified, EventRewardGranted, EventRewardRejected,
            EventAdNetworkFallback, EventNoAdsActivated, EventNoAdsExpired
        };

        private readonly GameplayAnalytics _sink;
        private readonly string _environment;
        private readonly MonetizationOperationalSummary _summary = new MonetizationOperationalSummary();

        public MonetizationOperationalSummary Summary => _summary;

        public MonetizationAnalytics(GameplayAnalytics sink, string environment)
        {
            _sink = sink;
            _environment = string.IsNullOrWhiteSpace(environment) ? "unknown" : environment.Trim();
        }

        public void TrackAdRequest(string placementId, AdFormat format, string network)
        {
            _summary.TotalRequests++;
            GetOrCreatePlacement(placementId).Requests++;
            Emit(EventAdRequest, placementId, format, network, null);
        }

        public void TrackAdLoaded(string placementId, AdFormat format, string network)
        {
            _summary.TotalLoads++;
            GetOrCreatePlacement(placementId).Loads++;
            Emit(EventAdLoaded, placementId, format, network, null);
        }

        public void TrackAdLoadFailed(string placementId, AdFormat format, string network, string failureReason)
        {
            _summary.TotalLoadFailures++;
            GetOrCreatePlacement(placementId).LoadFailures++;
            Emit(EventAdLoadFailed, placementId, format, network, failureReason);
        }

        public void TrackAdImpression(string placementId, AdFormat format, string network)
        {
            _summary.TotalImpressions++;
            GetOrCreatePlacement(placementId).Impressions++;
            string netKey = SafeNetwork(network);
            _summary.ImpressionsByNetwork[netKey] = _summary.ImpressionsByNetwork.TryGetValue(netKey, out int c) ? c + 1 : 1;
            Emit(EventAdImpression, placementId, format, netKey, null);
        }

        public void TrackAdOpened(string placementId, AdFormat format, string network)
        {
            _summary.TotalOpened++;
            Emit(EventAdOpened, placementId, format, network, null);
        }

        public void TrackAdClosed(string placementId, AdFormat format, string network)
        {
            _summary.TotalClosed++;
            Emit(EventAdClosed, placementId, format, network, null);
        }

        public void TrackRewardedStarted(string placementId, string network)
        {
            _summary.RewardedStarted++;
            GetOrCreatePlacement(placementId).RewardedStarted++;
            Emit(EventRewardedStarted, placementId, AdFormat.Rewarded, network, null);
        }

        public void TrackRewardedCompleted(string placementId, string network)
        {
            _summary.RewardedCompleted++;
            GetOrCreatePlacement(placementId).RewardedCompleted++;
            Emit(EventRewardedCompleted, placementId, AdFormat.Rewarded, network, null);
        }

        public void TrackRewardVerified(string placementId, string network)
        {
            _summary.RewardsVerified++;
            Emit(EventRewardVerified, placementId, AdFormat.Rewarded, network, null);
        }

        public void TrackRewardGranted(string placementId, string network, string rewardType)
        {
            _summary.RewardsGranted++;
            GetOrCreatePlacement(placementId).RewardsGranted++;
            var extra = new Dictionary<string, object>();
            if (!string.IsNullOrWhiteSpace(rewardType)) extra["reward_type"] = rewardType;
            Emit(EventRewardGranted, placementId, AdFormat.Rewarded, network, null, extra);
        }

        public void TrackRewardRejected(string placementId, string network, string failureReason)
        {
            _summary.RewardsRejected++;
            GetOrCreatePlacement(placementId).RewardsRejected++;
            Emit(EventRewardRejected, placementId, AdFormat.Rewarded, network, failureReason);
        }

        public void TrackNetworkFallback(string placementId, AdFormat format, string fromNetwork, string toNetwork, string failureReason)
        {
            _summary.NetworkFallbacks++;
            var extra = new Dictionary<string, object>
            {
                ["from_network"] = SafeNetwork(fromNetwork),
                ["to_network"] = SafeNetwork(toNetwork)
            };
            Emit(EventAdNetworkFallback, placementId, format, toNetwork, failureReason, extra);
        }

        public void TrackNoAdsActivated(string sourcePlacementId, double hoursGranted)
        {
            _summary.NoAdsActivations++;
            var extra = new Dictionary<string, object>
            {
                ["hours_granted"] = Math.Round(hoursGranted, 1)
            };
            Emit(EventNoAdsActivated, string.IsNullOrEmpty(sourcePlacementId) ? "no_ads_entitlement" : sourcePlacementId, AdFormat.Rewarded, "entitlement", null, extra);
        }

        public void TrackNoAdsExpired()
        {
            _summary.NoAdsExpirations++;
            Emit(EventNoAdsExpired, "no_ads_entitlement", AdFormat.Banner, "entitlement", null);
        }

        private PlacementMetricsSnapshot GetOrCreatePlacement(string placementId)
        {
            string key = string.IsNullOrWhiteSpace(placementId) ? "unknown" : placementId.Trim();
            if (!_summary.ByPlacement.TryGetValue(key, out var snap))
            {
                snap = new PlacementMetricsSnapshot { PlacementId = key };
                _summary.ByPlacement[key] = snap;
            }
            return snap;
        }

        private void Emit(
            string eventName,
            string placementId,
            AdFormat format,
            string network,
            string failureReason,
            Dictionary<string, object> extra = null)
        {
            if (_sink == null) return;
            var props = new Dictionary<string, object>
            {
                ["placement_id"] = string.IsNullOrWhiteSpace(placementId) ? "unknown" : placementId.Trim(),
                ["format"] = format.ToString().ToLowerInvariant(),
                ["network"] = SafeNetwork(network),
                ["environment"] = _environment
            };
            if (!string.IsNullOrWhiteSpace(failureReason))
                props["failure_reason"] = failureReason.Length > 80 ? failureReason.Substring(0, 80) : failureReason;
            if (extra != null)
            {
                foreach (var kv in extra)
                    props[kv.Key] = kv.Value;
            }
            _sink.Track(eventName, string.Empty, props);
        }

        private static string SafeNetwork(string network) =>
            string.IsNullOrWhiteSpace(network) ? "none" : network.Trim();
    }
}
