# Ludo Vibe — Phase 9 Multiplayer Deep Audit

> **Audit Mode:** Strictly **READ-ONLY** static & behavioral code audit (zero modifications to C# scripts, scenes, prefabs, assets, packages, `ProjectSettings`, or Unity Dashboard).
> **Audit Date:** `2026-12-17` (HEAD commit `a3fd59d`, Unity `6000.6.11f1`)
> **Audited Files:** All 11 multiplayer & core gameplay C# files, `NetworkLudoAuthority.prefab`, `LudoVibeApp.cs`, and all 3 multiplayer test suites (`17` automated multiplayer tests).

---

## 1. Executive Verdict & Verification Ladder

Per strict verification discipline, each multiplayer maturity level is evaluated independently and **never awarded without direct evidence**:

| Verification Level | Status | Evidence & Rationale |
| :--- | :---: | :--- |
| **1. `ARCHITECTURE VERIFIED`** | **PARTIAL (Defects Found)** | Clean layered abstraction (`IMatchTransport`, `AuthoritativeLudoSession`, `NetworkMatchManager`, wire v1 schema, zero-economy isolation), **but** 6 P0 implementation bugs (`MP-001`–`MP-006`) break live internet play until fixed. |
| **2. `AUTOMATED TESTS VERIFIED`** | **ACHIEVED (with Blind Spots)** | `17` multiplayer tests (`8` `MultiplayerSyncTests` + `5` `Phase8OnlineSecurityAndSyncTests` + `4` `OnlineMultiplayerPlayModeTests`) passed at `01d5cd8` (`2026-12-14`, `245/245` total). Re-run needed after `fe1b708` (`2026-12-17`); tests miss all 6 P0 real-network defects (`MP-017`). |
| **3. `LOCAL NGO LOOPBACK VERIFIED`** | **ACHIEVED (Host-Only)** | `NgoLoopback_SpawnsPrefabAuthority_SyncsRpc_AndStripsForgedDice` verified single-process `StartHost()` + local ServerRpc/ClientRpc loopback only — **0 remote NGO clients** connected. |
| **4. `LIVE RELAY VERIFIED`** | **NOT ACHIEVED** | Unity Dashboard Relay/Multiplayer Services provisioning for `4514b9a4-4332-42e9-aa89-a49cca43449c` is unverified; local builds logged a `[ServicesCore]` link warning. |
| **5. `PHYSICAL CROSS-DEVICE VERIFIED`** | **NOT ACHIEVED** | `0` physical Android devices attached (`adb devices -l`); all `15` physical cross-network & stability scenarios are `BLOCKED` (`0 / 15` executed). |
| **6. `PRODUCTION READY`** | **NOT ACHIEVED** | Blocked by `MP-001`–`MP-006`, live Relay verification, physical device QA, RPC flood protection, and host-authoritative trust limits (friendly zero-coin rooms only). |

### Official Classification
> **Current Earned Level:** **`LOCAL NGO LOOPBACK VERIFIED` (Host-Only Loopback)**
> **Release Gate Verdict:** **BLOCKED FOR LIVE INTERNET MULTIPLAYER** until all **6 P0 implementation bugs** (`MP-001` through `MP-006`) + P1 reconnect fix (`MP-008`) are patched, multi-client tests are added, Unity Dashboard Relay is verified, and all **15** physical device QA scenarios in [MULTIPLAYER_QA_EXECUTION_MATRIX.md](MULTIPLAYER_QA_EXECUTION_MATRIX.md) pass.

---

## 2. Scope of Audited Codebase

| File | Lines | Role Audited |
| :--- | :---: | :--- |
| `Assets/Scripts/LudoVibe/Multiplayer/OnlineProtocolVersion.cs` | 433 | Wire v1 envelope, byte caps, JSON validation, snapshot bounds, `ForcedDiceValue` stripping |
| `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` | 884 | `AuthoritativeLudoSession`, `LocalMatchTransport`, `ConnectionRecoveryManager`, `NetworkMatchManager` |
| `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerBootstrap.cs` | 170 | Runtime `DontDestroyOnLoad` `NetworkManager`, `UnityTransport`, `ConnectionApproval`, prefab registration |
| `Assets/Scripts/LudoVibe/Multiplayer/NetworkLudoAuthorityBehaviour.cs` | 276 | Host NGO `NetworkBehaviour`, RPC routing, `clientId -> PlayerId` map, server `Update()` tick, emojis |
| `Assets/Scripts/LudoVibe/Multiplayer/NgoMatchTransport.cs` | 106 | `IMatchTransport` adapter over NGO RPCs and connection callbacks |
| `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerSessionService.cs` | 613 | UGS Multiplayer Services `2.4.1` private Relay rooms, `ConnectionApproval`, ready checks, roster, seat lock |
| `Assets/Scripts/LudoVibe/Multiplayer/OnlineMatchCoordinator.cs` | 278 | End-to-end orchestration (`Auth -> Lobby -> NGO -> NetworkMatchManager -> LudoBoardView`), reconnect & abort |
| `Assets/Scripts/LudoVibe/Multiplayer/UgsAuthenticationService.cs` | 151 | Single-flight anonymous UGS sign-in coordinator with test suppression & offline retry |
| `Assets/Scripts/LudoVibe/UI/OnlineRoomOverlay.cs` | 460 | Runtime overlay for Create/Join Home, Private Room Lobby, Reconnect Banner, Safe Abort Modal |
| `Assets/Scripts/LudoVibe/Gameplay/LudoBoardView.cs` | 1689 | Online input gates, command submission, FIFO `OnlinePlaybackQueueRoutine`, `ForceReconstructVisuals`, timers |
| `Assets/Scripts/LudoVibe/Gameplay/LudoEngine.cs` | 852 | Pure C# atomic roll/move engine, `ExportSnapshot`, `ApplySnapshot`, `BuildFinalRankings` |
| `Assets/Resources/LudoVibe/NetworkLudoAuthority.prefab` | 75 | Networked authority prefab serialization (`NetworkObject` properties inspected) |
| `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs` | 1049 | `Online.Tick(dt)`, `EnterOnlineLudoMatch`, `OnOnlineMatchFinished`, `OnOnlineMatchAborted`, `HandleBackPress` |
| `Assets/Tests/EditMode/MultiplayerSyncTests.cs` | 245 | 8 EditMode tests (sync, forged dice, auth rejects, disconnect resync, timeout, settlement, recovery backoff) |
| `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs` | 226 | 5 EditMode tests (2–4 human seats, protocol/snapshot checks, ownership/MatchId gate, 30s takeover/reclaim/abort) |
| `Assets/Tests/PlayMode/OnlineMultiplayerPlayModeTests.cs` | 322 | 4 PlayMode tests (Lobby overlay, BoardView gateway + zero-economy win, Host abort, Host-only NGO loopback) |

---

## 3. Multiplayer Correctness Audit Matrix

| # | Correctness Dimension | Audit Result | Verified Code Behavior & Identified Defects |
| :-: | :--- | :---: | :--- |
| 1 | **Host & Guest Command Processing** | **PASS (with P2 UX issue)** | Both host and guest route identically: `LudoBoardView -> NetworkMatchManager -> NgoMatchTransport -> SubmitWireServerRpc -> AuthoritativeLudoSession`. Host cannot double-execute locally because `LudoBoardView` returns immediately after `_onlineNet.SubmitCommand()`. **Defect `MP-013`:** No local pending-ACK lock prevents rapid double-taps from sending extra rejected RPCs over internet RTT. |
| 2 | **Authenticated `PlayerId` ↔ NGO `ClientId` Mapping** | **DEFECT (`MP-006`)** | Host binds `ServerClientId -> authRes.PlayerId` on room create and binds guests in `ValidateClientApproval`. **Defect `MP-006`:** `ValidateClientApproval` calls `_session.HasPlayer(playerId)` which races async UGS session roster propagation, risking false rejections of legitimate guests. |
| 3 | **Player Seat Ownership** | **DEFECT (`MP-002`)** | `AuthoritativeLudoSession` authenticates `seat.Color == cmd.ActorColor` server-side. **Defect `MP-002`:** `OnlineMatchCoordinator` calls `BindNgoTransport` *after* initial `OnRosterUpdated`, and `BindTransport` resets `AssignedSeatColor = null` (`MultiplayerArchitecture.cs:719`). Furthermore, `StartAuthoritativeMatch` broadcasts `SnapshotSync` *before* `PublishRoster`, risking null/stale `IsLocalOwner` or guests stuck in lobby. |
| 4 | **Dice Generation & Synchronization** | **PASS (Host Trust Caveat)** | Host `LudoEngine.ExecuteRoll(null)` rolls dice once; `RollApplied` carries `DiceValue` & `StateVersion`; clients execute `LocalMirror.ExecuteRoll(pkt.RollResult.DiceValue)` so dice face and `SixStreak` stay synchronized. *(Note: Host controls RNG — see [MULTIPLAYER_SECURITY_FINDINGS.md](MULTIPLAYER_SECURITY_FINDINGS.md)).* |
| 5 | **Token Movement Synchronization** | **DEFECT (`MP-004`)** | Logical token coordinates stay bit-identical in `LocalMirror`, **but** `LudoBoardView.OnlinePlaybackQueueRoutine` calls `RefreshVisuals(false)` against live `LocalMirror` (which already reflects future queued packets AND sets `IsActive = false` on win, causing `RefreshVisuals` line 710 to return early and snap the winning token **backwards** to its old `BasePos`!). |
| 6 | **Turn Progression & Turn Timeout** | **DEFECT (`MP-001`, `MP-003`, `MP-012`)** | Host owns `TurnTimerManager` (`15s`). **3 critical/high defects:** (1) `MP-001`: `ConnectionRecoveryManager` triggers a `12s` heartbeat disconnect during a normal `15s` turn because no `Ping` packet is ever sent! (2) `MP-003`: Bot-replaced seats execute every frame (`60 turns/sec`) in `TickServer()` with zero pacing delay! (3) `MP-012`: Client visual timer never runs during `PickToken`. |
| 7 | **Capture & Safe-Square Consistency** | **PASS (Visual Risk `MP-004`)** | Both host and clients run identical deterministic `LudoEngine.ExecuteMove` logic for `SafeOuterIndices` and captures. Multi-packet backlog can cause captured tokens' visual start positions to jump early (`MP-004`). |
| 8 | **Duplicate Command Prevention** | **PASS** | `GameCommandValidator` deduplicates the last `256` `CommandId`s and checks `ExpectedStateVersion` (`checkStateVersion: true`). Duplicate replays return `CommandRejected`. |
| 9 | **Sequence Number Validation** | **DEFECT (`MP-011`)** | `RollApplied`/`MoveApplied` check `pkt.Sequence > LastAppliedSequence + 1` (triggering `RequestSnapshot`) and drop `pkt.Sequence <= LastAppliedSequence`. **Defect `MP-011`:** `SeatControlChanged`, `PlayerDisconnected`, and `PlayerReconnected` advance `LastAppliedSequence` *before* the gap check (`L800–815`), masking missed deltas; failed snapshot validation still invokes `OnAuthoritativeApplied` (`L834`). |
| 10 | **Snapshot Serialization & Validation** | **PASS (Needs State Hash `MP-014`)** | `OnlineProtocolVersion.ValidateSnapshotObject` checks `MatchId`, `IsActive`, `2..4` unique seats, `TurnIndex`, `DiceValue (1..6)`, `StateVersion >= 1`, and token bounds `(-1..56)` within `24,576` B cap. **Enhancement `MP-014`:** Add deterministic state hash check. |
| 11 | **Snapshot Resynchronization** | **DEFECT (`MP-005`, `MP-008`)** | On `LocalMatchTransport`, `SnapshotSync` cleanly calls `ForceReconstructVisuals()`. Over real NGO (`MP-008`), `NgoMatchTransport` never re-binds a respawned `NetworkLudoAuthorityBehaviour`, preventing post-drop `RequestSnapshot` from ever transmitting. |
| 12 | **FIFO Animation Playback** | **DEFECT (`MP-004`)** | `_onlineQueue` processes `RollApplied`, `MoveApplied`, `MatchSettled` in FIFO order, **but** reads visual targets from live mutated `LocalMirror` instead of snapshotted per-packet visual targets, causing future-turn token slides and winning-token backward snap (`L710` early exit). |
| 13 | **Host & Guest Match Completion** | **PASS (Visual Defect `MP-004`)** | `SettleAuthoritativeWinner` fires once (`_settled` guard) and broadcasts `MatchSettled` with canonical snapshot; `BuildFinalRankings` is deterministic across all clients. Winning token animation suffers `MP-004`. |
| 14 | **Zero-Economy Isolation** | **PASS** | Verified end-to-end: `CreateSession` forces `IsPractice = true`, `PotPrize = 0`; `LudoVibeApp.OnOnlineMatchFinished` skips `MatchTransactionManager`, leaves `Coins`, `Wins`, `Matches` untouched, and passes `isOnlineFriendly: true` (`"FRIENDLY"` label). |

---

## 4. Disconnect & Reconnection Audit

| # | Scenario | Code Path Audited | Verdict & Defects Found |
| :-: | :--- | :--- | :--- |
| 1 | **Guest Disconnect (Server-Side)** | `OnServerNgoClientDisconnected -> NotifyClientDisconnectedOnServer -> HandlePlayerDisconnect` | **PASS** — Broadcasts `PlayerDisconnected`, updates roster `IsConnected = false`, starts `30s` grace timer. |
| 2 | **30-Second Bot Takeover** | `AuthoritativeLudoSession.TickServer (L361–400)` | **DEFECT (`MP-003`)** — Grace timer triggers `SeatControlChanged(ReplacedByBot=true)` at `30s`, **but** subsequent bot turns execute every single frame (`60/sec`) with zero delay, flooding clients and starving human turn timers. |
| 3 | **Guest Reconnect & Seat Reclaim** | `OnlineMatchCoordinator.AttemptGuestReconnectAsync -> TryReconnectSessionAsync -> ValidateClientApproval` | **CRITICAL DEFECTS (`MP-006`, `MP-008`)** — (a) `NgoMatchTransport` keeps stale despawned `_authority` reference so `IsConnected` stays `false` permanently (`MP-008`); (b) Host's `ValidateClientApproval` invokes `NotifyClientReconnectedOnServer` *before* NGO finishes connecting, firing direct RPCs prematurely (`MP-006`). |
| 4 | **Host Disconnect / Leave** | `MultiplayerSessionService.LeaveRoomInternalAsync -> AbortMatchFromServer` | **PASS (Graceful Leave)** — Broadcasts `MatchAborted`, deletes UGS session, shuts down NGO. |
| 5 | **Host App Termination / Crash** | `ISession.Deleted` / `SessionHostChanged` / `NgoMatchTransport` disconnect → `ConnectionRecoveryManager` | **PARTIAL (`MP-001`, `MP-015`)** — Guests detect `SessionDeleted` or `SessionHostChanged` (or hit `MaxReconnectAttempts = 5` → `Abandoned`) and show `OnlineRoomOverlay.ShowAbortModal`. Host mobile OS background suspend has no explicit grace warning (`MP-015`). |
| 6 | **Relay Disconnection** | `NgoMatchTransport.HandleNgoClientDisconnected` + `ISession` events | **DEFECT (`MP-001`, `MP-008`)** — Healthy connections falsely disconnect at `12s` idle (`MP-001`); real Relay drops fail to re-bind authority prefab (`MP-008`). |
| 7 | **Reconnection During Dice Animation** | `LudoBoardView.HandleOnlinePacket (SnapshotSync -> ForceReconstructVisuals)` | **PASS (Logic)** — `ForceReconstructVisuals` clears `_onlineQueue`, calls `StopAllCoroutines()`, resets `_diceTumbling`, `_diceFaceImg` transforms, and `_isAnimating = false`. Blocked over real NGO by `MP-008`. |
| 8 | **Reconnection During Token Movement** | `LudoBoardView.ForceReconstructVisuals (L518–552)` | **PASS (Logic)** — Resets every `tw.IsAnimating = false`, resets rotation, rebuilds seats/widgets, snaps positions via `RefreshVisuals(instant: true)`. Blocked over real NGO by `MP-008`. |
| 9 | **Snapshot Recovery After Missed Updates** | `NetworkMatchManager.HandlePacket (L846–851)` | **PARTIAL (`MP-011`)** — Sequence gap triggers `RequestSnapshot` cleanly on `RollApplied`/`MoveApplied`, but `PlayerDisconnected`/`SeatControlChanged` advance `LastAppliedSequence` before gap checking (`MP-011`). |
| 10 | **Failed Reconnection & Safe Abort** | `ConnectionRecoveryManager.Tick -> MatchConnectionState.Abandoned -> HandleMatchAborted` | **PASS (with Back-Key Bug `MP-007`)** — Transitions cleanly to `OnlineMatchState.Aborted`, opens `AbortView` modal, never opens fake Victory modal. Pressing Android Back on Abort Modal erroneously opens Pause Settings (`MP-007`). |

---

## 5. Room Lifecycle Audit

| # | Lifecycle Action | Audited Behavior | Verdict & Issues |
| :-: | :--- | :--- | :--- |
| 1 | **Create Room (2P/3P/4P)** | `OnlineRoomOverlay.OnCreateClicked -> CreatePrivateRoomAsync` (`IsPrivate = true`, `.WithRelayNetwork()`) | **DEFECTS (`MP-002`, `MP-005`, `MP-007`, `MP-015`)** — No double-tap button lock (`MP-007`), `BindNgoTransport` wipes initial `AssignedSeatColor` (`MP-002`), `NetworkLudoAuthority.prefab` has `m_InScenePlaced: 1` (`MP-005`), no create timeout (`MP-015`). |
| 2 | **Join with Room Code** | `JoinPrivateRoomAsync` trims/uppercases code (`4..12` chars), waits up to `6s` for `NetworkLudoAuthorityBehaviour.ActiveInstance` | **DEFECTS (`MP-005`, `MP-006`, `MP-007`)** — `ValidateClientApproval` `HasPlayer` sync race (`MP-006`), `m_InScenePlaced: 1` risk (`MP-005`), no double-tap lock (`MP-007`). |
| 3 | **Invalid Room Code** | Rejects `< 4` or `> 12` chars locally; maps `SessionError.SessionNotFound` / `InvalidSessionIdentifier` → `RoomJoinErrorKind.InvalidCode` | **PASS** — Displays clear inline error (`"Room code not found or expired."`). |
| 4 | **Expired Room** | Mapped to `InvalidCode` or `RoomClosed` via `ClassifySessionException` | **PASS (Pending Live Relay Test)** — Relies on UGS session TTL; needs physical verification (`MP-QA-07`). |
| 5 | **Full Room** | `MaxPlayers = cap (2..4)`; string match `"full"` / `"max player"` maps to `RoomJoinErrorKind.RoomFull` | **PASS (Fragile String Match)** — Consider checking explicit `SessionError` enum values in addition to message substrings. |
| 6 | **Locked Room (Mid-Match)** | Host sets `host.IsLocked = true` before start; `ValidateClientApproval` checks `_roster.MatchStarted` and rejects non-seated players | **PASS** — Unseated joiners cannot enter an active match. |
| 7 | **Duplicate Player Join** | `AuthoritativeLudoSession.CreateSession` enforces `seenIds.Add(pid)` throwing `InvalidOperationException` on duplicate `PlayerId`; UGS MPS prevents duplicate player IDs per session | **PASS** — Same `PlayerId` cannot occupy two seats. |
| 8 | **Ready / Unready** | Updates UGS `PlayerProperty("ready")` (`"1"`/`"0"`) via `SaveCurrentPlayerDataAsync`; optimistically toggles UI and rolls back on failure | **MINOR (`MP-007`)** — Rapid toggling without in-flight lock can overlap async saves and desync button state. |
| 9 | **Host Start Conditions** | `CanHostStartMatch` enforces `IsHost`, `Seats.Count >= 2`, all seats `IsConnected && IsReady`, re-refreshes UGS session before and after locking room (`L258–274`) | **PASS (Start Race `MP-002`)** — Pre-start checks are thorough, unlocking room cleanly if someone drops during transition; however `BroadcastSnapshot` fires before `PublishRoster` (`MP-002`). |
| 10 | **Player Leaves Before Start** | `OnServerNgoClientDisconnected` / `PlayerHasLeft` triggers `RebuildHostRoster` | **DEFECT (`MP-009`)** — In a 4P room with 2 players, seat colors shift (`Red, Yellow`) while empty seat 2 also renders `Yellow`. |
| 11 | **Host Leaves Before Start** | `LeaveRoomInternalAsync` calls `host.DeleteAsync()`, shutting down NGO; guests receive `SessionDeleted` → `HandleSessionClosed` returning to `Idle` | **PASS (UI Sync Gap)** — Guests on `RoomLobby` receive `OnOnlineError` toast, **but** `OnlineRoomOverlay.HandleOnlineStateChanged` does NOT close or return `RoomLobby` back to `Home` when `OnlineMatchState` transitions `InRoomLobby -> Idle`! |
| 12 | **Room Deletion & Cleanup** | `LeaveRoomInternalAsync` unsubscribes events, deletes/leaves session, nulls `_authority`, calls `MultiplayerBootstrap.ShutdownNetwork()` | **PASS** — Cleanly prevents leaked NGO listeners; `OnApplicationQuit` also calls `ShutdownNetwork()`. |

---

## 6. Summary of All Audit Findings (17 Total)

Full line-by-line evidence, reproduction steps, and recommended fixes for every issue are cataloged in [MULTIPLAYER_KNOWN_ISSUES.md](MULTIPLAYER_KNOWN_ISSUES.md).

- **P0 — Critical / Must Fix Before Live Relay Testing (6):**
  - `MP-001`: Heartbeat state machine broken — initial matches stay in `Connected` with zero silent-disconnect detection, and post-reconnect `InMatch` connections falsely abort after `12s` silence (shorter than the 15s turn timer) because no `Ping` packet is ever sent.
  - `MP-002`: `BindTransport` wipes `AssignedSeatColor` and `StartAuthoritativeMatch` sends `SnapshotSync` before `PublishRoster`, risking wrong seat ownership or guests stuck in lobby.
  - `MP-003`: `TickServer` executes bot-replaced turns at 60 turns/sec with zero pacing delay, flooding RPCs and timing out connected human players.
  - `MP-004`: `LudoBoardView` FIFO playback reads live future `LocalMirror` state and exits early when `Engine.IsActive == false` on match win, snapping the winning token backward!
  - `MP-005`: `NetworkLudoAuthority.prefab` is serialized with `m_InScenePlaced: 1`, risking failed remote client spawn (untested by host-only loopback).
  - `MP-006`: `ValidateClientApproval` races async UGS `_session.HasPlayer` sync on join and fires direct RPCs during approval callback before NGO connection completes.
- **P1 — High / Must Fix Before Physical Beta Sign-Off (6):**
  - `MP-007`: Missing async double-tap locks in `OnlineRoomOverlay`, unhandled Back button on overlay/abort modal, and lobby staying open when host leaves pre-start (`InRoomLobby -> Idle`).
  - `MP-008`: Guest reconnect (`AttemptGuestReconnectAsync`) never re-binds `NgoMatchTransport` to respawned `NetworkLudoAuthorityBehaviour`, permanently breaking post-drop recovery.
  - `MP-009`: `RebuildHostRoster` vs `OnlineRoomOverlay` seat color mismatch (duplicate Yellow in 4P room with 2 players) and unnormalized `_session.Players` ordering.
  - `MP-010`: Zero RPC flood / rate limiting on `SubmitWireServerRpc` and unbounded `EmojiIndex` / unbounded emoji bubble instantiation DoS.
  - `MP-011`: `SeatControlChanged` / `PlayerDisconnected` / `PlayerReconnected` advance `LastAppliedSequence` before gap check; invalid snapshots still fire `OnAuthoritativeApplied`.
  - `MP-012`: Online client visual turn timer never runs during `LudoPhase.PickToken`.
- **P2 — Medium / Hardening, Observability & Test Depth (5):**
  - `MP-013`: No local pending-ACK input lock on online Dice/Token click (rapid taps spam rejected RPCs over real RTT).
  - `MP-014`: No deterministic `StateHash` verification alongside `StateVersion`.
  - `MP-015`: Missing explicit timeouts on Create/Join session calls, unhandled mobile host backgrounding, and remote players' `TokenSkinId` not rendered.
  - `MP-016`: No developer-only Multiplayer Diagnostics HUD (RTT, sequence, state version, reconnects, seat, Relay state).
  - `MP-017`: Test blind spots (0 multi-client NGO tests, 0 idle heartbeat tests, 0 multi-packet/win animation tests).

---

## 7. Prioritized Action Plan (No Code Modified in Phase 9 Audit)

### Phase 9A — P0 Blockers (Fix BEFORE Live Relay / Device Testing)
1. **Fix `MP-001` (Heartbeat / Ping):** Implement a `3s` server-to-client `OnlineWireKind.Ping` heartbeat in `NetworkLudoAuthorityBehaviour.Update()`, handle `Ping` in `NgoMatchTransport` / `ConnectionRecoveryManager.RecordPacketReceived()`, set `HeartbeatTimeoutSeconds = 18f`, and bypass heartbeat-disconnect on Host's own local client.
2. **Fix `MP-002` (Seat Binding & Start Order):** Include seat `PlayerId -> PlayerColor` map inside `LudoMatchSnapshot`, call `PublishRoster(roster)` *before* `CreateSession` / `BroadcastSnapshot`, stop wiping `AssignedSeatColor` in `BindTransport`, and stop issuing pre-match `RequestSnapshot` inside lobby `BindTransport`.
3. **Fix `MP-003` (Bot Turn Pacing):** Add server-side bot action timer (`1.0s` before roll, `0.85s` before pick, `0.9s` turn transition cushion) in `AuthoritativeLudoSession.TickServer()`.
4. **Fix `MP-004` (FIFO Visual State Isolation & Win Animation):** Snapshot per-packet target positions (using `res.StepGridCoords[last]`) and allow `RefreshVisuals` to lay out tokens/100% seat progress when `Engine.Phase == LudoPhase.Over`.
5. **Fix `MP-005` (`NetworkLudoAuthority.prefab`):** Resave prefab cleanly with `m_InScenePlaced: 0` and verify with a **2-peer Host + Client** NGO test.
6. **Fix `MP-006` (`ConnectionApproval` Race & Pre-Connect RPCs):** Defer `NotifyClientReconnectedOnServer` strictly to `OnServerNgoClientConnected` (never inside `ConnectionApprovalCallback`) and guard pre-match join approval against stale `_session.Players` cache.

### Phase 9B — P1 Stabilization & Security Hardening (Fix Before Beta QA Sign-Off)
7. **Fix `MP-008` (Guest Reconnect Re-Bind):** Re-acquire `NetworkLudoAuthorityBehaviour.ActiveInstance`, re-bind `NgoMatchTransport.BindAuthority`, re-subscribe coordinator events, and request snapshot after `TryReconnectSessionAsync()`.
8. **Fix `MP-010` (RPC Flood & Emoji Bounds):** Bound `EmojiIndex` (`0..4`) in `OnlineProtocolVersion`, add per-`SenderClientId` sliding-window rate limits in `NetworkLudoAuthorityBehaviour`, and cap active emoji bubbles per seat.
9. **Fix `MP-007`, `MP-009`, `MP-011`, `MP-012`:** Add async button locks + Back-key overlay handling + `Idle` lobby dismissal; unify seat color preview & Host-first roster sorting; fix `LastAppliedSequence` gap guard & failed-snapshot early return; run client warning timer during `PickToken`.
10. **Verify Unity Dashboard Relay Provisioning (`KI-001`):** Confirm Multiplayer Services & Relay are active on project `4514b9a4-4332-42e9-aa89-a49cca43449c` and resolve the `[ServicesCore]` link warning.

### Phase 9C — P2 Observability, Regression Tests & Physical Cross-Device QA
11. **Fix `MP-013`, `MP-014`, `MP-015`, `MP-016`:** Add pending-ACK input lock, deterministic FNV-1a `StateHash` in `OnlineWireMessage`, session create/join timeout tokens, per-seat remote token skin rendering, and `#if UNITY_EDITOR || DEVELOPMENT_BUILD` **Multiplayer Diagnostics HUD** (Connection State, PlayerId, Seat, Role, Relay status, RTT/Ping, LastSequence, StateVersion, ReconnectAttempts, HasSyncedSnapshot, LastError).
12. **Close Test Blind Spots (`MP-017`):** Add automated tests for 20s idle heartbeat survival, 2-peer NGO Host+Client spawn/sync, queued `MoveApplied+MatchSettled` winning token coordinate verification, RPC flood rejection, and guest reconnect re-binding; re-run full 245+ test suite.
13. **Execute Physical Cross-Device QA Matrix (Phased Order):** Follow the 8-step execution sequence and run all **15** executable procedures (`QA-MP-01` through `QA-MP-15`, including 3× repeated reconnect, simultaneous dual-guest disconnect, and 30-minute 4P soak) in [MULTIPLAYER_QA_EXECUTION_MATRIX.md](MULTIPLAYER_QA_EXECUTION_MATRIX.md) across physical Android & Windows devices on separate networks before upgrading verdict to `PHYSICAL CROSS-DEVICE VERIFIED`.
