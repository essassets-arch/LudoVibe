# Ludo Vibe — Phase 9 Multiplayer Security Review

**Audited Baseline:** `a3fd59d`  
**Review Date:** `2026-12-18`  
**Previous Security Audit Cross-Reference:** [MULTIPLAYER_SECURITY_FINDINGS.md](file:///d:/LudoVibe/docs/multiplayer-audit/MULTIPLAYER_SECURITY_FINDINGS.md)

---

## 1. Security Finding Closure Summary

| Finding ID | Mapped Defect | Original Vulnerability | Phase 9 Mitigation Implemented | Verification Evidence | Residual Risk |
| :---: | :---: | :--- | :--- | :--- | :--- |
| **`SEC-001`** | `MP-010` | Unthrottled `SubmitWireServerRpc` allowed malicious guest to flood Host with commands, snapshot requests, or emoji broadcasts. | Added per-`SenderClientId` sliding-window rate limiter in `NetworkLudoAuthorityBehaviour.CheckClientRateLimit()` (`<= 8` commands / `2s`, `<= 14` total RPCs / `2s`, `1` snapshot request / `2.0s`, `1` emoji / `1.5s`). | `MP010_Security_RateLimiter_ReconnectNonceReplayProtection_AndActiveSeatHijackBlock` (**PASSED**) | Host-side defense only; transport-layer UDP flood protection relies on Unity Relay allocation limits. |
| **`SEC-002`** | `MP-010` | `EmojiIndex` unvalidated on wire (`-1`, `9999` accepted); unlimited `EmojiBubble` UI instantiation per seat; raw player display names allowed TMP tag injection (`<size=500>`). | Enforced `EmojiIndex` in `[0..4]` in `OnlineProtocolVersion.ValidateAndDeserialize()` + `SubmitWireServerRpc()` + `ProcessInboundClientWire()`; capped `LudoBoardView` to 1 active bubble per seat (`_activeSeatBubbles`); stripped `<...>` tags & control chars in `OnlineProtocolVersion.SanitizeDisplayName()`. | `MP010_WireProtocol_RejectsOutOfRangeEmojiIndex` + `MP010_SanitizeDisplayName_StripsTmpTagsControlCharsAndCapsLength` (**PASSED**) | None within wire protocol v1. |
| **`SEC-003`** | `MP-011` | Control packets (`SeatControlChanged`, `PlayerDisconnected`, `PlayerReconnected`) jumped `LastAppliedSequence` across gaps without requesting `SnapshotSync`; malformed `MatchSettled` risked UI corruption. | Added sequence-gap check (`pkt.Sequence > LastAppliedSequence + 1` → `RequestSnapshot`, no advance) and duplicate filter (`<= LastAppliedSequence`) in `NetworkMatchManager.HandlePacket()`; malformed/null snapshots strictly return early without firing `OnAuthoritativeApplied`. | `MP011_ControlPacketSequenceGap_TriggersSnapshotResync_AndInvalidMatchSettledBlocked` (**PASSED**) | None for guest client integrity against dropped/malformed packets. |
| **`SEC-004`** | `MP-010` + `MP-006` | `ConnectionData` carried plaintext `playerId` only; a joining client could hijack an actively connected player's seat or replay an observed `playerId` after disconnect. | Added `NetworkLudoAuthorityBehaviour.IsPlayerActivelyConnected()` (blocks duplicate active `playerId` connections); added server-issued 128-bit cryptographic `ReconnectNonce` (`RandomNumberGenerator.Fill`) sent via direct RPC (`OnlineWireKind.ReconnectToken`), validated via constant-time `FixedTimeEquals` in `ValidateAndConsumeReconnectNonce()` (single-use replay rejection), and rotated on every reconnect. | `MP010_Security_RateLimiter_ReconnectNonceReplayProtection_AndActiveSeatHijackBlock` + `MP008_TwoPeerNgo_RepeatedDisconnectReconnect3x_RebindsAuthorityRotatesNonceAndBlocksHijack` (**PASSED**) | First pre-match lobby join still trusts UGS Session membership + room code; active-match reconnects are protected by rotated single-use cryptographic nonces. |
| **`SEC-005`** | `MP-014` | Silent client mirror state drift at equal `StateVersion` was undetected. | Added deterministic 32-bit FNV-1a `LudoEngine.ComputeStateHash()` stamped on every authoritative packet and checked on every `RollApplied`/`MoveApplied` with immediate `SnapshotSync` resync on mismatch. | `MP014_SilentLocalMirrorCorruption_DetectedByStateHashMismatch_TriggersSnapshotResync` (**PASSED**) | None for non-adversarial state consistency. |
| **`SEC-006`** | `MP-016` | Risk of exposing developer network diagnostics or drop triggers in Release builds. | Entire [OnlineDiagnosticsOverlay.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/OnlineDiagnosticsOverlay.cs), `LudoVibeApp.EnsureDiagnosticsOverlay()`, and `SimulateTransportDropForQa()` wrapped strictly in `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD`. | `MP016_DevDiagnosticsOverlay_RendersLiveTelemetryAndCompilesInDevBuilds` (**PASSED**) | Verify final Release Android `.aab` / Windows build strips symbol. |

---

## 2. Explicit Trust Boundary: Host-Authoritative NGO vs. Dedicated Server

**Critical Architectural Rule (Non-Negotiable):**
- Ludo Vibe v1 uses **host-authoritative Netcode for GameObjects over Unity Relay**, where the Host device executes `AuthoritativeLudoSession` and `LudoEngine` RNG.
- **The Host player is NOT a trusted dedicated server.** A rooted or memory-patched Host client can still manipulate its own local dice RNG, alter local game state, or drop packets selectively.
- **Mandatory Product Safeguard:** All online rooms MUST remain strictly **zero-economy, non-ranked private friendly rooms** (`cfg.IsPractice = true`, `EntryFee = 0`, `PotPrize = 0`, zero coin mutations, zero win/streak stat mutations). Verified by `OnlineLudoMatch_BoardViewCommandGateway_AndZeroEconomyOnVictory` and `OnlineLudoMatch_HostAbort_ShowsAbortModalWithoutWalletOrStatMutation`.
- **Future Competitive / Real-Value Milestone:** Any future coin wagering, ranked leaderboards, or paid tournaments MUST migrate `AuthoritativeLudoSession` onto trusted dedicated servers (e.g., Unity Multiplay / headless authoritative container) paired with a server-authoritative double-entry wallet ledger.
