using System;

namespace LudoVibe
{
    public sealed class PendingRewardTicket
    {
        public string RequestNonce { get; }
        public string PlacementId { get; }
        public DateTime IssuedUtc { get; }
        public bool Consumed { get; internal set; }

        public PendingRewardTicket(string requestNonce, string placementId, DateTime issuedUtc)
        {
            RequestNonce = requestNonce;
            PlacementId = placementId;
            IssuedUtc = issuedUtc;
        }
    }

    public readonly struct VerifiedRewardOutcome
    {
        public readonly bool Verified;
        public readonly string PlacementId;
        public readonly string Network;
        public readonly string TransactionId;
        public readonly string VerificationToken;
        public readonly string FailureReason;

        public VerifiedRewardOutcome(
            bool verified,
            string placementId,
            string network,
            string transactionId,
            string verificationToken,
            string failureReason)
        {
            Verified = verified;
            PlacementId = placementId ?? string.Empty;
            Network = network ?? string.Empty;
            TransactionId = transactionId ?? string.Empty;
            VerificationToken = verificationToken ?? string.Empty;
            FailureReason = failureReason ?? string.Empty;
        }

        public static VerifiedRewardOutcome Success(string placementId, string network, string txId, string token) =>
            new VerifiedRewardOutcome(true, placementId, network, txId, token, string.Empty);

        public static VerifiedRewardOutcome Reject(string placementId, string network, string reason) =>
            new VerifiedRewardOutcome(false, placementId, network, string.Empty, string.Empty, reason);
    }

    /// <summary>
    /// Single verified reward transaction gateway for all Rewarded placements.
    /// - Issues a single-use cryptographic-format nonce per ad request.
    /// - Enforces strict placement binding, nonce matching, non-empty provider token, and one-time
    ///   consumption inside GameStateManager.CompletedTransactionIds (blocking duplicate callbacks &amp; replays).
    /// - HONEST SECURITY BOUNDARY: LUDORA v1 runs an offline/client-authoritative virtual coin economy
    ///   (zero real-money cashout, zero online wagering). Client SDK completion + nonce + idempotency ledger
    ///   prevents skip/cancel/duplicate/replay bugs, NOT rooted-device memory tampering. RequestNonce and
    ///   placementId are forwarded to AdMob ServerSideVerificationOptions / Unity gamerSid so a future v2
    ///   server-authoritative wallet can verify SSV/S2S callbacks with zero client protocol redesign.
    /// </summary>
    public sealed class RewardVerificationService
    {
        private readonly GameStateManager _state;
        private readonly Func<DateTime> _utcNow;

        public RewardVerificationService(GameStateManager state, Func<DateTime> utcNow = null)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public PendingRewardTicket IssueTicket(string placementId)
        {
            string nonce = Guid.NewGuid().ToString("N");
            return new PendingRewardTicket(nonce, placementId ?? string.Empty, _utcNow());
        }

        public VerifiedRewardOutcome VerifyAndConsume(
            PendingRewardTicket ticket,
            AdRewardResult result,
            string returnedPlacement,
            string returnedNonce,
            string network)
        {
            string placementId = ticket != null ? ticket.PlacementId : (returnedPlacement ?? string.Empty);
            string safeNet = string.IsNullOrWhiteSpace(network) ? "unknown" : network;

            if (ticket == null)
                return VerifiedRewardOutcome.Reject(placementId, safeNet, "Missing reward request ticket.");

            if (ticket.Consumed)
                return VerifiedRewardOutcome.Reject(placementId, safeNet, "Duplicate reward callback rejected.");

            ticket.Consumed = true;

            if (!result.Completed)
            {
                string reason = string.IsNullOrWhiteSpace(result.FailureReason)
                    ? "Watch the full ad to claim your reward."
                    : result.FailureReason;
                return VerifiedRewardOutcome.Reject(placementId, safeNet, reason);
            }

            if (result.Status == ProviderAvailabilityStatus.Unavailable)
                return VerifiedRewardOutcome.Reject(placementId, safeNet, "Ad provider unavailable.");

            string token = (result.VerificationToken ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(token))
                return VerifiedRewardOutcome.Reject(placementId, safeNet, "Missing reward verification token.");

            if (!string.IsNullOrWhiteSpace(returnedPlacement) &&
                !string.Equals(returnedPlacement.Trim(), ticket.PlacementId, StringComparison.Ordinal))
            {
                return VerifiedRewardOutcome.Reject(placementId, safeNet, "Placement mismatch on reward callback.");
            }

            if (!string.IsNullOrWhiteSpace(returnedNonce) &&
                !string.Equals(returnedNonce.Trim(), ticket.RequestNonce, StringComparison.Ordinal))
            {
                return VerifiedRewardOutcome.Reject(placementId, safeNet, "Nonce mismatch on reward callback.");
            }

            // Record both exact provider token AND request-scoped transaction ID so replaying an old
            // provider token across a fresh ticket is ALSO strictly rejected!
            string tokenKey = $"rew_tok_{ticket.PlacementId}_{token}";
            if (!_state.RecordTransactionId(tokenKey))
                return VerifiedRewardOutcome.Reject(placementId, safeNet, "Replayed reward token rejected.");

            string txId = $"rew_{ticket.PlacementId}_{ticket.RequestNonce}";
            _state.RecordTransactionId(txId);
            return VerifiedRewardOutcome.Success(ticket.PlacementId, safeNet, txId, token);
        }
    }
}
