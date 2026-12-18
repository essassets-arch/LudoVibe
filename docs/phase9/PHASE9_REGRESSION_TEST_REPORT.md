# Ludo Vibe — Phase 9 Automated Regression Test Report

**Repository:** `D:\LudoVibe`  
**Base Commit SHA:** `a3fd59d` (with Phase 9 working-tree edits)  
**Execution Date:** `2026-12-18`  
**Unity Editor Version:** `6000.6.11f1` (Pipeline CLI, `compilationFailed: false`, `consoleErrors: 0`)

---

## 1. Final Suite Summary (Observed Live Output)

| Test Mode | Command Executed | Total | Passed | Failed | Skipped | Duration |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: |
| **EditMode (Full)** | `unity command --project-path D:\LudoVibe test run --mode editor` | **227** | **227** | **0** | **0** | `~2s` |
| **PlayMode (Full)** | `unity command --project-path D:\LudoVibe test run --mode playmode --async-tests true` | **38** | **38** | **0** | **0** | `39.75s` |
| **Combined Total** | — | **265** | **265** | **0** | **0** | — |

- Baseline prior to Phase 9 (`2026-12-18` pre-edit run): `215` EditMode + `30` PlayMode = `245` tests.
- Phase 9 net additions: **`+12` EditMode** + **`+8` PlayMode** = **`+20` targeted multiplayer regression tests**.

---

## 2. Archived Fail-Before → Pass-After Proof Log

Every reproducible defect test was executed **BEFORE** applying its fix to confirm it genuinely detected the defect, then re-executed **AFTER** the fix to confirm resolution.

| Defect | Test Name | BEFORE-FIX Observed Failure (Verbatim) | AFTER-FIX Observed Result |
| :---: | :--- | :--- | :--- |
| **`MP-001`** | `MP001_InitialSnapshotSync_EntersInMatch_AndHeartbeatDoesNotFalseTimeoutOn15sTurn` | `Failed`: `Expected: InMatch, But was: Connected` | `Passed` (`0.00128s`) |
| **`MP-002`** | `MP002_SnapshotSyncAlone_ReconstructsAssignedSeatAndLocalOwnership_WithoutPriorRoster` | `Failed`: `Expected: Yellow, But was: null` | `Passed` (`0.00079s`) |
| **`MP-002` + `MP-005`** | `MP005_TwoPeerNgo_HostAndRemoteClient_ReplicatesAuthorityPrefabAndSyncsGameplay` | `Failed` (`0.246s`): `MP-002: Host seat resolved from snapshot. Expected: Red, But was: null` | `Passed` (`0.11827s`) |
| **`MP-005`** | `MP005_AuthorityPrefab_IsNotMarkedInScenePlaced` | `Failed`: `Expected: String containing "m_InScenePlaced: 0", But was: m_InScenePlaced: 1` | `Passed` (`0.00091s`) |
| **`MP-003`** | `MP003_BotTakeover_PacesTurnsInsteadOfExecutingMultipleTurnsIn160Ms` | `Failed` (`0.0156s`): `Expected: greater than 3, But was: 3` (exposed mid-`foreach` early return skipping simultaneous disconnected seat!) | `Passed` (`0.00084s`) |
| **`MP-004`** | `MP004_OnlineWinningMove_RendersFinalTokenAtFinish56And100Percent` | `Failed` (`2.382s`): `Expected: "100%", But was: "99.6%"` | `Passed` (`2.03402s`) |
| **`MP-007`** | `MP007_BackPressOnAbortModal_NeverOpensPauseSettings` | `Failed` (`1.258s`): `Expected: not equal to Settings, But was: Settings` | `Passed` (`0.64847s`) |
| **`MP-008`** | `MP008_TwoPeerNgo_RepeatedDisconnectReconnect3x_RebindsAuthorityRotatesNonceAndBlocksHijack` | `Failed` (`3.062s`): `Cycle 1: Server must rotate a fresh reconnect nonce. Expected: False, But was: True` (caught real single-frame RPC race before `LatestReconnectToken` cache!) | `Passed` (`0.31156s`) |
| **`MP-010`** | `MP010_WireProtocol_RejectsOutOfRangeEmojiIndex` | `Failed` (`0.00295s`): `MP-010: Out-of-range EmojiIndex=99 must be rejected at the wire boundary. Expected: False, But was: True` | `Passed` (`0.00019s`) |
| **`MP-011`** | `MP011_ControlPacketSequenceGap_TriggersSnapshotResync_AndInvalidMatchSettledBlocked` | `Failed` (`0.00074s`): `Expected: greater than 0, But was: 0` | `Passed` (`0.00054s`) |
| **`MP-012`** | `MP012_OnlinePickTokenPhase_RunsVisualTurnTimer` | `Failed` (`1.874s`): `Expected: True, But was: False` | `Passed` (`1.78704s`) |
| **`MP-013`** | `MP013_OnlineRapidDoubleTapDice_SendsOnlyOneCommandUntilAck` | `Failed` (`0.809s`): `Expected: 1, But was: 3` | `Passed` (`0.61033s`) |

---

## 3. Complete Multiplayer Automated Test Inventory (`37` Multiplayer Tests)

### EditMode — `Phase9MultiplayerRegressionTests` (`12 / 12` Passed)
1. `MP001_HostLoopback_NeverSelfAborts_AndTransportHeartbeatResetsGuestTimer` (`0.00164s`)
2. `MP001_InitialSnapshotSync_EntersInMatch_AndHeartbeatDoesNotFalseTimeoutOn15sTurn` (`0.00128s`)
3. `MP002_SnapshotSyncAlone_ReconstructsAssignedSeatAndLocalOwnership_WithoutPriorRoster` (`0.00079s`)
4. `MP003_BotTakeover_PacesTurnsInsteadOfExecutingMultipleTurnsIn160Ms` (`0.00084s`)
5. `MP005_AuthorityPrefab_IsNotMarkedInScenePlaced` (`0.00091s`)
6. `MP006_HandlePlayerReconnect_IsIdempotent_AndEmitsSinglePlayerReconnected` (`0.00037s`)
7. `MP009_DeterministicRosterOrdering_PlacesHostFirst_UniqueColorsInPartial4PRoom_AndSanitizesNames` (`0.00097s`)
8. `MP010_SanitizeDisplayName_StripsTmpTagsControlCharsAndCapsLength` (`0.00015s`)
9. `MP010_WireProtocol_RejectsOutOfRangeEmojiIndex` (`0.00019s`)
10. `MP011_ControlPacketSequenceGap_TriggersSnapshotResync_AndInvalidMatchSettledBlocked` (`0.00054s`)
11. `MP014_SilentLocalMirrorCorruption_DetectedByStateHashMismatch_TriggersSnapshotResync` (`0.00115s`)
12. `MP015_AuthoritativeSession_PreservesPerSeatRemoteTokenSkinsInSnapshot` (`0.00055s`)

### EditMode — Existing Multiplayer Suites (`13 / 13` Passed)
- `MultiplayerSyncTests` (`8 / 8` Passed)
- `Phase8OnlineSecurityAndSyncTests` (`5 / 5` Passed)

### PlayMode — `Phase9TwoPeerNgoPlayModeTests` (`3 / 3` Passed — Real Two-Instance NGO UDP Loopback)
1. `MP005_TwoPeerNgo_HostAndRemoteClient_ReplicatesAuthorityPrefabAndSyncsGameplay` (`0.11827s`)
2. `MP008_TwoPeerNgo_RepeatedDisconnectReconnect3x_RebindsAuthorityRotatesNonceAndBlocksHijack` (`0.31156s`)
3. `MP010_Security_RateLimiter_ReconnectNonceReplayProtection_AndActiveSeatHijackBlock` (`0.01481s`)

### PlayMode — `OnlineMultiplayerPlayModeTests` (`9 / 9` Passed — Full `Main.unity` Scene Harness)
1. `Lobby_OpensOnlineRoomOverlay_AndHidesComingSoonPillAtRuntime` (`0.58298s`)
2. `MP004_OnlineWinningMove_RendersFinalTokenAtFinish56And100Percent` (`2.03402s`)
3. `MP007_BackPressOnAbortModal_NeverOpensPauseSettings` (`0.64847s`)
4. `MP012_OnlinePickTokenPhase_RunsVisualTurnTimer` (`1.78704s`)
5. `MP013_OnlineRapidDoubleTapDice_SendsOnlyOneCommandUntilAck` (`0.61033s`)
6. `MP016_DevDiagnosticsOverlay_RendersLiveTelemetryAndCompilesInDevBuilds` (`0.84712s`)
7. `NgoLoopback_SpawnsPrefabAuthority_SyncsRpc_AndStripsForgedDice` (`0.82684s`)
8. `OnlineLudoMatch_BoardViewCommandGateway_AndZeroEconomyOnVictory` (`3.84789s`)
9. `OnlineLudoMatch_HostAbort_ShowsAbortModalWithoutWalletOrStatMutation` (`0.61179s`)

### PlayMode — Offline Regression Suite (`26 / 26` Passed)
- `LudoVibePlayModeTests`: `26 / 26` Passed (`0` regressions across offline Ludo, Snake & Ladder, Practice Mode, Match Recovery, Audio, Pause/Resume, and LiveOps gating).

---

## 4. Explicit Scope Boundary of Automated Proof

- These tests prove **in-process deterministic correctness** and **local two-peer NGO UDP transport + prefab replication + 3× reconnect**.
- They do **NOT** prove live Unity Relay NAT traversal, Unity Dashboard service provisioning, mobile cellular handoff, or multi-device Android/Windows cross-play. Those remain `NOT EXECUTED` until the physical QA matrix (`QA-MP-01`..`QA-MP-15`) is completed on real hardware.
