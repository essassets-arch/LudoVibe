# Ludo Vibe — Multiplayer Known Issues & Defect Register

> Strictly **READ-ONLY** defect register verified against HEAD commit `a3fd59d` (`2026-12-17`, Unity `6000.6.11f1`).
> Every issue below includes **Severity, Source File(s) & Line(s), Method(s), Verified Code Evidence, Root Cause, Impact, Exact Reproduction Steps, Recommended Fix, and Required Automated Regression Test Specification**.

---

## Summary Counts

| Severity | Count | Issue IDs | QA Matrix Impact |
| :--- | :---: | :--- | :--- |
| **P0 — Critical (Blocks Live Internet Multiplayer)** | **6** | `MP-001`, `MP-002`, `MP-003`, `MP-004`, `MP-005`, `MP-006` | Directly blocks `QA-MP-01`..`QA-MP-15` |
| **P1 — High (Blocks Physical Beta Sign-Off)** | **6** | `MP-007`, `MP-008`, `MP-009`, `MP-010`, `MP-011`, `MP-012` | Directly blocks reconnect (`QA-MP-05`, `08`, `09`, `12`–`14`) & security |
| **P2 — Medium (Hardening, Observability & Test Gaps)** | **5** | `MP-013`, `MP-014`, `MP-015`, `MP-016`, `MP-017` | Hardening & diagnostic readiness |
| **Total Audited Multiplayer Issues** | **17** | — | — |

---

## P0 — Critical Defects

### `MP-001` — Heartbeat State Machine Broken: No `Connected -> InMatch` Initially, AND 12-Second False-Positive Disconnect Kills Post-Reconnect Matches
- **Severity:** `P0 (Critical)` — **Blocks:** `QA-MP-01`, `02`, `05`, `06`, `07`, `13`, `15`
- **Source Files & Lines:**
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` (`L593`, `L609–617`, `L634–645`, `L727`)
  - `Assets/Scripts/LudoVibe/Multiplayer/OnlineProtocolVersion.cs` (`L16`: `OnlineWireKind.Ping = 6`)
  - `Assets/Scripts/LudoVibe/Multiplayer/OnlineMatchCoordinator.cs` (`L141–145`, `L228–232`)
  - `Assets/Scripts/LudoVibe/Multiplayer/NetworkLudoAuthorityBehaviour.cs` (`L57–63`)
- **Methods:** `ConnectionRecoveryManager.RecordPacketReceived()`, `ConnectionRecoveryManager.Tick()`, `NetworkMatchManager.BindTransport()`, `OnlineMatchCoordinator.Tick()`, `OnlineMatchCoordinator.HandleReconnectAttempt()`, `NetworkLudoAuthorityBehaviour.Update()`
- **Verified Code Evidence:**
  - `OnlineWireKind.Ping` exists in enum (`L16`), yet zero call sites send or handle `Ping`.
  - `BindTransport()` calls `Recovery.MarkConnected(inMatch: false)` (`L727` → `State = Connected`). `RecordPacketReceived()` (`L612`) only enters `InMatch` from `SyncingSnapshot` or `Reconnecting`, never from `Connected`.
  - Once in `InMatch` (post-reconnect), `Tick()` triggers `NotifyDisconnected()` when `SecondsSinceLastPacket >= 12f` (`L641`), while `TurnTimerManager.TurnDurationSeconds` is `15f`.
  - On the Host, `HandleReconnectAttempt()` (`L230`) skips Host (`if (_sessions.IsInSession && !_sessions.IsHost)`), so Host exhausts `MaxReconnectAttempts = 5` and aborts the match!
- **Root Cause:** Incomplete heartbeat lifecycle implementation — the `OnlineWireKind.Ping` transport keepalive was stubbed in the enum without a server sender/client handler, `BindTransport` left initial matches stuck in `Connected`, and `HeartbeatTimeoutSeconds` (`12s`) was configured shorter than `TurnDurationSeconds` (`15s`) without exempting Host loopback.
- **Impact:** Initial matches cannot detect silent Relay dead-links; post-reconnect matches falsely lock input and self-abort whenever any player takes `> 12s` to make a legal move.
- **Exact Reproduction Steps:**
  1. Start an online match; simulate a brief disconnect/reconnect so `Recovery.State == MatchConnectionState.InMatch`.
  2. Call `Online.Tick(1f)` 13 times (or wait `12.5s` on device without tapping Dice).
  3. Observe `Recovery.State` transition to `Reconnecting`, input lock, and (on Host) `HandleMatchAborted("Lost connection to room host.")` after retry exhaustion.
- **Recommended Fix:**
  1. Broadcast `OnlineWireKind.Ping` every `3–4s` from `NetworkLudoAuthorityBehaviour.Update()` and reset `SecondsSinceLastPacket` upon receipt in `NgoMatchTransport` / `NetworkMatchManager`.
  2. Transition `Recovery.MarkConnected(inMatch: true)` on initial validated `SnapshotSync`.
  3. Raise `HeartbeatTimeoutSeconds` to `18f` (`> 4×` ping interval) and bypass heartbeat-disconnect on Host's local client.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs` (and PlayMode loopback)
  - **Test Method:** `OnlineHeartbeat_StaysConnectedDuringIdle14SecondTurn_AndDetectsSilentTimeoutAfterMissedPings()`
  - **Assertions:** After initial `SnapshotSync`, `Recovery.State == InMatch`; ticking `14s` while server `Ping` runs every `3s` keeps `State == InMatch` and `IsReconnecting == false`; stopping server `Ping` for `> HeartbeatTimeoutSeconds` transitions Guest to `Reconnecting` while Host never self-aborts.

---

### `MP-002` — `BindTransport` Wipes `AssignedSeatColor` & `StartAuthoritativeMatch` Broadcasts `SnapshotSync` Before `PublishRoster`
- **Severity:** `P0 (Critical)` — **Blocks:** `QA-MP-01`..`QA-MP-04`
- **Source Files & Lines:**
  - `Assets/Scripts/LudoVibe/Multiplayer/OnlineMatchCoordinator.cs` (`L61–81`, `L83–103`, `L153–166`, `L178–208`)
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` (`L710–730`, `L817–836`)
  - `Assets/Scripts/LudoVibe/Multiplayer/NetworkLudoAuthorityBehaviour.cs` (`L94–123`)
- **Methods:** `OnlineMatchCoordinator.CreatePrivateRoomAsync()`, `JoinPrivateRoomAsync()`, `BindNgoTransport()`, `HandleAuthoritativeApplied()`, `NetworkMatchManager.BindTransport()`, `NetworkLudoAuthorityBehaviour.StartAuthoritativeMatch()`
- **Verified Code Evidence:**
  - `CreatePrivateRoomAsync` (`L64–78`) and `JoinPrivateRoomAsync` (`L86–100`) emit `OnRosterUpdated` (setting `AssignedSeatColor`), then immediately call `BindNgoTransport` → `_netManager.BindTransport` which sets `AssignedSeatColor = null` (`L719`) and fires a premature pre-match `RequestSnapshot` (`L728`).
  - `StartAuthoritativeMatch` (`L110–121`) invokes `_session.CreateSession(...)` (immediately broadcasting `SnapshotSync`) **before** calling `PublishRoster(roster)`.
  - `HandleAuthoritativeApplied` (`L198`) gates board navigation on `LocalSeatColor.HasValue` — if unset when `SnapshotSync` arrives, navigation is skipped forever.
- **Root Cause:** Split ownership authority across two unsynchronized RPC streams (`LobbyRoster` vs. `SnapshotSync`) combined with `BindTransport` destructively clearing seat metadata after session join.
- **Impact:** Guests can get stuck permanently on the room lobby after Host starts, or enter `Screen_Ludo` with null/wrong `IsLocalOwner` / `_onlineLocalColor` (unable to tap Dice or tokens).
- **Exact Reproduction Steps:**
  1. Create a 4P room; join with Guest A (`Yellow`), then join with Guest B (shifts Guest A to `Green`).
  2. Host starts match before Guest A receives the updated `LobbyRoster`, or simulate `BindNgoTransport` running after the last `OnRosterUpdated`.
  3. Observe `SnapshotSync` applying with stale/null `AssignedSeatColor` before `PublishRoster` arrives.
- **Recommended Fix:**
  1. Embed `PlayerId -> PlayerColor` seat bindings directly inside `LudoMatchSnapshot` so every `SnapshotSync` self-reconstructs `AssignedSeatColor` and `IsLocalOwner` atomically.
  2. Call `PublishRoster(roster)` **before** `CreateSession()` / `BroadcastSnapshot()`.
  3. Do not wipe `AssignedSeatColor` or issue pre-match `RequestSnapshot` inside lobby `BindTransport`.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs`
  - **Test Method:** `MatchStart_SnapshotSyncBeforeRoster_StillAssignsLocalSeatAndEntersBoard()`
  - **Assertions:** Bind transport with `AssignedSeatColor == null`, deliver `SnapshotSync` containing embedded seat bindings, assert `AssignedSeatColor` resolves from `LocalPlayerId`, `LocalMirror.FindPlayer(expectedColor).IsLocalOwner == true`, and coordinator transitions to `OnlineMatchState.Playing`.

---

### `MP-003` — Bot-Replaced Disconnected Seats Execute at Uncapped Frame Rate (60 Turns/Sec) With Zero Pacing
- **Severity:** `P0 (Critical)` — **Blocks:** `QA-MP-08`, `QA-MP-14`, `QA-MP-15`
- **Source Files & Lines:**
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` (`L356–470`)
  - `Assets/Scripts/LudoVibe/Multiplayer/NetworkLudoAuthorityBehaviour.cs` (`L57–63`)
- **Methods:** `AuthoritativeLudoSession.TickServer()`, `ExecuteAuthoritativeAutoAction()`, `NetworkLudoAuthorityBehaviour.Update()`
- **Verified Code Evidence:**
  - `Update()` invokes `_session.TickServer(Time.unscaledDeltaTime)` every frame (`~60 Hz`).
  - Lines `395–400` immediately invoke `ExecuteAuthoritativeAutoAction()` (running BOTH `ExecuteRoll` and `ExecuteMove` synchronously) on every single frame where `curSeat.ReplacedByBot == true`, with **zero cooldown or animation pacing delay**.
- **Root Cause:** `TickServer` reused immediate timeout execution (`ExecuteAuthoritativeAutoAction`) for bot-owned seats without a server-side bot think/animation pacing timer.
- **Impact:** A bot rolling a `6`/capture (or 2 disconnected bots in a 3P/4P match) blasts dozens of turns per second over Relay, creating massive client animation queues and causing connected human players to time out on their 15s turn while `_onlineQueueBusy == true` still locks their UI.
- **Exact Reproduction Steps:**
  1. Create a 2P `AuthoritativeLudoSession`, disconnect Guest (`31s` grace → `ReplacedByBot = true`), and give bot a seed that rolls `6`.
  2. Call `TickServer(0.016f)` 5 times (`80ms` total elapsed).
  3. Observe server advance multiple complete roll+move turns within `< 100ms`.
- **Recommended Fix:** Add a server-side `_botActionCooldown` in `AuthoritativeLudoSession` (e.g., `1.0s` before bot roll, `0.85s` between roll and bot pick, `1.1s` settle cushion before starting next human's 15s `TurnTimer`).
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs`
  - **Test Method:** `BotTakeover_PacesTurnsAndDoesNotExecuteMultipleTurnsWithinSingleFrameWindow()`
  - **Assertions:** After 30s grace triggers bot takeover, calling `TickServer(0.016f)` 10 times (`160ms`) executes at most 1 roll step (not multiple chained bonus turns); advancing past the configured pacing delay (`>= 2.0s`) executes the next bot step cleanly.

---

### `MP-004` — FIFO Playback Reads Mutated Future `LocalMirror` State & Skips Layout on Match Win, Snapping Winning Token Backwards
- **Severity:** `P0 (Critical)` — **Blocks:** `QA-MP-01`, `QA-MP-04`, `QA-MP-12`, `QA-MP-15`
- **Source Files & Lines:**
  - `Assets/Scripts/LudoVibe/Gameplay/LudoBoardView.cs` (`L704–711`, `L1462–1566`)
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` (`L257–260`, `L817–881`)
- **Methods:** `LudoBoardView.RefreshVisuals()`, `LudoBoardView.OnlinePlaybackQueueRoutine()`, `NetworkMatchManager.HandlePacket()`
- **Verified Code Evidence:**
  - On match win, Host broadcasts `MoveApplied` (`L257`) and `MatchSettled` (`L260`) in the same frame; `LocalMirror.ExecuteMove()` sets `LocalMirror.IsActive = false` immediately on receipt (`LudoEngine.cs:550`).
  - When `OnlinePlaybackQueueRoutine` plays `MoveApplied`, `RefreshVisuals(false)` (`L1497`) exits immediately at `L710` (`if (!Engine.IsActive) return;`), never updating `tw.BasePos` to Finish `56` or seat `PctText` to `100%`.
  - Line `1509` animates `isLastStep` to stale `tw.BasePos` (prog `55`), snapping the winning token backward right before Victory modal opens!
  - Similarly, when 2+ `MoveApplied` packets queue up, `RefreshVisuals(false)` reads future `LocalMirror` token positions and causes non-animating tokens to slide ahead prematurely in `Update()` (`L1683`).
- **Root Cause:** Tight coupling of visual layout (`RefreshVisuals`) directly to the live, eagerly mutated `LocalMirror` instead of per-packet visual snapshots, plus `if (!Engine.IsActive) return;` blocking final-frame layout when `Phase == LudoPhase.Over`.
- **Impact:** Winning move visually snaps backward in every online match and seat completion never displays `100%`; queued multi-move turns cause visible token teleportation/desync.
- **Exact Reproduction Steps:**
  1. Run a PlayMode online match where Red has tokens `[56, 56, 56, 55]`, roll `1`, pick token `3`.
  2. Sample `LudoView.GetTokenVisualPosition(PlayerColor.Red, 3)` right before Victory modal opens.
  3. Observe token position matches `prog 55` instead of `FinishPositions[Red]` (`prog 56`).
- **Recommended Fix:**
  1. Allow `RefreshVisuals` to compute token positions & percentages when `Engine.IsActive || Engine.Phase == LudoPhase.Over` (gating only interactive dice/token input on `Engine.IsActive`).
  2. Compute `MoveApplied` step destinations directly from `res.StepGridCoords` (and snapshot visual token coordinates per queued packet) rather than mutating non-animating tokens toward future queued turns.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/PlayMode/OnlineMultiplayerPlayModeTests.cs`
  - **Test Method:** `OnlineLudoMatch_WinningMove_AnimatesTokenToExactFinishTriangleAnd100Percent()`
  - **Assertions:** After winning `MoveApplied + MatchSettled` playback completes, assert `Vector2.Distance(LudoView.GetTokenVisualPosition(PlayerColor.Red, 3), expectedFinishLocalPos) < 12f` and Red's seat percentage text reads `"100%"`.

---

### `MP-005` — `NetworkLudoAuthority.prefab` Serialized With `m_InScenePlaced: 1` (Untested for Remote Client Replication)
- **Severity:** `P0 (Critical)` — **Blocks:** `QA-MP-01`..`QA-MP-15`
- **Source Files & Lines:**
  - `Assets/Resources/LudoVibe/NetworkLudoAuthority.prefab` (`L55`: `m_InScenePlaced: 1`)
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerBootstrap.cs` (`L97–146`)
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerSessionService.cs` (`L190–202`)
- **Methods:** `MultiplayerBootstrap.SpawnAuthorityOnServer()`, `RegisterAuthorityPrefabIfNeeded()`, `MultiplayerSessionService.JoinPrivateRoomAsync()`
- **Verified Code Evidence:** `NetworkLudoAuthority.prefab` is never placed in `Main.unity` and is instantiated dynamically via `Resources.Load` + `netObj.Spawn(destroyWithScene: false)`, yet line `55` serializes `m_InScenePlaced: 1`.
- **Root Cause:** Prefab was originally created from a scene GameObject whose `NetworkObject` had `m_InScenePlaced: 1` stamped, and the sole NGO PlayMode test (`OnlineMultiplayerPlayModeTests.cs:236`) only runs `StartHost()` with zero remote clients.
- **Impact:** Remote guests connecting over Relay may fail to replicate `NetworkLudoAuthorityBehaviour`, timing out after `6000ms` with `"Connected to room, but host authority timed out."`
- **Exact Reproduction Steps:**
  1. Inspect `Assets/Resources/LudoVibe/NetworkLudoAuthority.prefab` line 55 (`m_InScenePlaced: 1`).
  2. Connect a real remote NGO `StartClient()` to a `StartHost()` spawning this prefab and verify whether `NetworkLudoAuthorityBehaviour.ActiveInstance` spawns on the client.
- **Recommended Fix:** Re-save `NetworkLudoAuthority.prefab` cleanly in Prefab Mode so `m_InScenePlaced: 0` with a valid `GlobalObjectIdHash`, and verify dynamic replication with a 2-peer Host + Client test.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs` (prefab asset validation) + `OnlineMultiplayerPlayModeTests.cs` (2-peer verification)
  - **Test Method:** `AuthorityPrefab_IsNotScenePlaced_AndHasValidNetworkObject()` + 2-instance Host/Client spawn test
  - **Assertions:** Verify serialized `m_InScenePlaced == 0` on `NetworkLudoAuthority.prefab` and verify remote client receives non-null `NetworkLudoAuthorityBehaviour.ActiveInstance` with `IsSpawned == true` within `2s`.

---

### `MP-006` — `ValidateClientApproval` Races Async UGS `_session.HasPlayer` Sync & Sends Direct RPCs Before NGO Connection Completes
- **Severity:** `P0 (Critical)` — **Blocks:** `QA-MP-01`, `02`, `05`, `08`, `10`, `13`, `14`
- **Source Files & Lines:**
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerSessionService.cs` (`L359–389`, `L407–420`)
  - `Assets/Scripts/LudoVibe/Multiplayer/NetworkLudoAuthorityBehaviour.cs` (`L85–92`)
- **Methods:** `MultiplayerSessionService.ValidateClientApproval()`, `OnServerNgoClientConnected()`, `NetworkLudoAuthorityBehaviour.NotifyClientReconnectedOnServer()`
- **Verified Code Evidence:**
  1. `L376`: `else if (!_session.HasPlayer(playerId)) return false;` runs synchronously during NGO's UDP/DTLS handshake while `_session.Players` updates asynchronously over UGS MPS polling/events.
  2. `L384`: Mid-match reconnect invokes `_authority.NotifyClientReconnectedOnServer(clientNetworkId, playerId)` inside `ConnectionApprovalCallback`, firing `SendDirectWireClientRpc` (`SnapshotSync` + `SendDirectRoster`) before NGO has finished connecting or replicating the prefab to that client; `L413` then invokes it a **second time** in `OnServerNgoClientConnected`, emitting duplicate `PlayerReconnected` packets!
- **Root Cause:** Performing UGS cache membership gating and post-connection RPC sends inside NGO's synchronous pre-connect `ConnectionApprovalCallback`.
- **Impact:** Legitimate joining guests can be randomly rejected over real Relay when NGO beats MPS roster sync; reconnecting guests drop their first direct snapshot and trigger duplicate `PlayerReconnected` broadcasts.
- **Exact Reproduction Steps:**
  1. Join a private room over live Relay where NGO connect reaches Host before `ISession.PlayerJoined` fires → rejected with `"Invalid protocol version or unauthorized room member."`
  2. Reconnect a seated guest mid-match → observe `NotifyClientReconnectedOnServer` called twice (at `L384` and `L413`).
- **Recommended Fix:**
  1. In `ValidateClientApproval`, validate protocol version, non-empty `playerId`, matching `roomCode`, room capacity (`< MaxPlayers`), active-hijack check (`SEC-002`), and seated status if `MatchStarted == true`; call ONLY `BindClientIdentity(clientNetworkId, playerId)`.
  2. Remove `NotifyClientReconnectedOnServer` from `ValidateClientApproval`; invoke reconnect handling strictly once when the client is connected and requests/syncs its snapshot.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs`
  - **Test Method:** `ValidateClientApproval_DoesNotSendRpcsDuringApproval_AndReconnectEmitsSinglePlayerReconnected()`
  - **Assertions:** Simulate approval followed by `OnClientConnected`; assert zero RPCs sent during approval, exactly `1` `PlayerReconnected` broadcast emitted, and exactly `1` direct `SnapshotSync` sent post-connect.

---

## P1 — High Severity Defects

### `MP-007` — Missing Async Double-Tap Locks, Broken Android Back Key Routing & Orphaned Guest Lobby on Host Leave
- **Severity:** `P1 (High)` — **Blocks:** `QA-MP-09`, `QA-MP-10`, `QA-MP-11`
- **Source Files & Lines:** `OnlineRoomOverlay.cs` (`L357–419`, `L438–452`), `LudoVibeApp.cs` (`L1030–1047`)
- **Methods:** `OnCreateClicked()`, `OnJoinClicked()`, `OnToggleReadyClicked()`, `OnStartMatchClicked()`, `HandleOnlineStateChanged()`, `LudoVibeApp.HandleBackPress()`
- **Verified Code Evidence:** Zero `_isBusy` guard on `async void` buttons; `HandleBackPress()` never checks `_onlineOverlay.IsOpen`; `HandleOnlineStateChanged()` ignores `OnlineMatchState.Idle`.
- **Root Cause:** UI overlay lifecycle was decoupled from `LudoVibeApp`'s Back-button stack and lacked in-flight async UI gating.
- **Impact:** Rapid double-taps launch overlapping UGS/NGO sessions; pressing Android Back on the Host-Abort Modal opens Pause Settings behind/over it; Guests remain on a dead room lobby when Host leaves pre-start.
- **Exact Reproduction Steps:** Double-tap `CREATE ROOM`; press `Escape` while Abort Modal is visible; leave room as Host before start while Guest is in lobby.
- **Recommended Fix:** Add `_isBusy` button disable lock during async calls, handle `_onlineOverlay.IsOpen` first in `LudoVibeApp.HandleBackPress()`, and transition `OnlineRoomOverlay` back to Home/Closed when `next == OnlineMatchState.Idle`.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/PlayMode/OnlineMultiplayerPlayModeTests.cs`
  - **Test Method:** `OnlineRoomOverlay_BackPressDoesNotOpenPauseOverAbort_AndClosesLobbyOnIdle()`
  - **Assertions:** Trigger Abort Modal → call `_app.HandleBackPress()` → assert `Modals.ActiveModal == ModalId.None`; transition `InRoomLobby -> Idle` → assert lobby panel is no longer showing active room seats.

---

### `MP-008` — Guest Reconnection Never Re-Binds `NgoMatchTransport` to Respawned `NetworkLudoAuthorityBehaviour`
- **Severity:** `P1 (High)` — **Blocks:** `QA-MP-05`, `QA-MP-07`, `QA-MP-08`, `QA-MP-12`, `QA-MP-13`, `QA-MP-14`
- **Source Files & Lines:** `OnlineMatchCoordinator.cs` (`L153–166`, `L234–239`), `NgoMatchTransport.cs` (`L18`, `L34–41`), `MultiplayerSessionService.cs` (`L305–318`)
- **Methods:** `OnlineMatchCoordinator.AttemptGuestReconnectAsync()`, `NgoMatchTransport.IsConnected`, `NgoMatchTransport.BindAuthority()`, `MultiplayerSessionService.TryReconnectSessionAsync()`
- **Verified Code Evidence:** After NGO disconnects/reconnects a guest, the prior `NetworkLudoAuthorityBehaviour` despawns (`IsSpawned == false`). `AttemptGuestReconnectAsync()` (`L236–238`) never re-acquires `NetworkLudoAuthorityBehaviour.ActiveInstance` or calls `ngoTransport.BindAuthority(...)`, so `_activeTransport.IsConnected` stays `false` permanently and `RequestSnapshot` never executes.
- **Root Cause:** Reconnect flow assumed `NetworkLudoAuthorityBehaviour` survives an NGO client transport teardown intact (which held only in `LocalMatchTransport` unit tests).
- **Impact:** **100% failure rate** for real mid-match guest reconnection after any NGO Relay transport drop (Wi-Fi ↔ 4G, Airplane Mode recovery).
- **Exact Reproduction Steps:** Drop Guest NGO transport during an active Relay match, restore network, await `TryReconnectSessionAsync()` → observe `NgoMatchTransport.IsConnected == false` until `MaxReconnectAttempts (5)` aborts the match.
- **Recommended Fix:** Wait for `NetworkLudoAuthorityBehaviour.ActiveInstance != null && ActiveInstance.IsSpawned` after `TryReconnectSessionAsync()`, call `ngoTransport.BindAuthority(ActiveInstance)`, re-subscribe emoji/roster events (unsubscribing old first to prevent leaks across 3× reconnects), and send `RequestSnapshot`.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/PlayMode/OnlineMultiplayerPlayModeTests.cs`
  - **Test Method:** `NgoMatchTransport_RebindsRespawnedAuthority_AndRequestsSnapshotAfterReconnect()`
  - **Assertions:** Despawn and respawn `NetworkLudoAuthorityBehaviour`, invoke re-bind path 3 times consecutively, assert `IsConnected == true`, exact single event subscription (no duplicate packet delivery), and `HasSyncedSnapshot == true`.

---

### `MP-009` — Lobby Seat Color Mismatch (Duplicate Yellow) & Unsorted `_session.Players` Seat Order
- **Severity:** `P1 (High)` — **Blocks:** `QA-MP-04`
- **Source Files & Lines:** `MultiplayerSessionService.cs` (`L457–506`), `OnlineRoomOverlay.cs` (`L300–319`)
- **Methods:** `MultiplayerSessionService.RebuildHostRoster()`, `OnlineRoomOverlay.RefreshRoomLobbySeats()`
- **Verified Code Evidence:** `OnlineRoomOverlay` computes empty slot colors using `roster.Capacity` (`4`: `Red, Green, Yellow, Blue`), whereas `RebuildHostRoster` computes occupied seat colors using `players.Count` (`2`: `Red, Yellow`) and does not sort Host to index `0`.
- **Root Cause:** Two different inputs (`Capacity` vs `players.Count`) passed to `GetSeatColors()`, and implicit reliance on UGS `_session.Players` ordering.
- **Impact:** In a 4P room with 2 humans, Seat 1 (Guest) and Empty Seat 2 both display Yellow; Host/Guest colors could flip if UGS returns players out of join order.
- **Exact Reproduction Steps:** Create a 4P room, join with 1 guest → inspect SeatRow 1 and SeatRow 2 tokens in `OnlineRoomOverlay`.
- **Recommended Fix:** Sort Host deterministically to seat `0` (followed by stable join/PlayerId order) and use consistent color preview logic across occupied and empty lobby rows.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs`
  - **Test Method:** `LobbyRoster_HostAlwaysSeatZero_AndNoDuplicateColorsInPartial4PRoom()`
  - **Assertions:** Pass reversed `[Guest, Host]` player list into roster builder for `Capacity = 4`; assert Host is index `0` (`Red`) and all displayed colors (occupied + empty) are unique.

---

### `MP-010` — No RPC Flood / Rate Limiting, Unbounded `EmojiIndex` & `ConnectionData` `playerId` Hijacking (`SEC-001`, `SEC-002`)
- **Severity:** `P1 (High)` — **Security Release Gate**
- **Source Files & Lines:** `NetworkLudoAuthorityBehaviour.cs` (`L65–70`, `L166–207`), `OnlineProtocolVersion.cs` (`L180–278`), `MultiplayerSessionService.cs` (`L359–389`), `LudoBoardView.cs` (`L1354`, `L1577`)
- **Methods:** `SubmitWireServerRpc()`, `ValidateAndDeserialize()`, `ValidateClientApproval()`, `BindClientIdentity()`, `ShowEmojiBubble()`
- **Verified Code Evidence:** Zero per-client rate limits on `SubmitWireServerRpc`; `EmojiIndex` never validated in `0..4`; unlimited UI `EmojiBubble` spawning; `ValidateClientApproval` accepts any client presenting another room member's `PlayerId` (visible in public roster!) and overwrites `_playerToClient[playerId]`.
- **Root Cause:** Wire validation covered packet sizes and game fields, omitting RPC velocity limits, emoji bounds, and per-seat session hijack checks.
- **Impact:** Single malicious guest can DoS host/all clients via `RequestSnapshot`/`EmojiReaction` floods or hijack another seated player's identity in a 3–4P room.
- **Exact Reproduction Steps:** See `SEC-001` & `SEC-002` in [MULTIPLAYER_SECURITY_FINDINGS.md](MULTIPLAYER_SECURITY_FINDINGS.md).
- **Recommended Fix:** Validate `EmojiIndex` (`0..4`), enforce per-`SenderClientId` sliding-window rate limits (disconnecting repeat flooders), cap 1 active bubble per seat, reject `ValidateClientApproval` if `playerId` is already connected on another `clientId`, and bind reconnects to a direct-RPC seat nonce.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs`
  - **Test Method:** `OnlineSecurity_RejectsInvalidEmojiIndex_RateLimitsRpcFlood_AndBlocksActiveSeatHijack()`
  - **Assertions:** `EmojiIndex = -1` and `99` fail `ValidateAndDeserialize`; >10 commands/sec or >1 snapshot request/2s rejected; approval with an already-connected `playerId` from a new `clientNetworkId` returns `false`.

---

### `MP-011` — Sequence Gap Bypass on Non-Delta Packets & Unvalidated Snapshot Callback Leak (`SEC-003`)
- **Severity:** `P1 (High)` — **Blocks:** `QA-MP-07`
- **Source Files & Lines:** `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` (`L800–836`)
- **Methods:** `NetworkMatchManager.HandlePacket()`
- **Verified Code Evidence:** `SeatControlChanged` (`L802`) and `PlayerDisconnected`/`PlayerReconnected` (`L812`) advance `LastAppliedSequence` before `HasSyncedSnapshot` (`L839`) and sequence-gap (`L846`) checks; invalid `SnapshotSync`/`MatchSettled` (`L819` false) still invoke `OnAuthoritativeApplied` (`L834`).
- **Root Cause:** Early-return branches for status/snapshot packets bypassed the shared sequence guard and placed `OnAuthoritativeApplied?.Invoke(pkt)` outside the `if (valid)` block.
- **Impact:** Missed delta packets can be masked by subsequent status packets; malformed `MatchSettled` packets can erroneously trigger Victory UI.
- **Exact Reproduction Steps:** Deliver `PlayerDisconnected(Seq=7)` when `LastAppliedSequence=5`, or deliver `MatchSettled(Snapshot=null)` to `NetworkMatchManager`.
- **Recommended Fix:** Move `OnAuthoritativeApplied?.Invoke(pkt)` strictly inside the validated snapshot branch (requesting fresh snapshot on invalid payload), and check `pkt.Sequence > LastAppliedSequence + 1` before advancing `LastAppliedSequence` on all sequenced broadcast types.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs`
  - **Test Method:** `NetworkMatchManager_DetectsSequenceGapOnStatusPackets_AndDropsInvalidMatchSettled()`
  - **Assertions:** Delivering `PlayerDisconnected(Seq=7)` at `LastAppliedSequence=5` sets `HasSyncedSnapshot = false` and invokes `RequestSnapshot`; delivering `MatchSettled(Snapshot=null)` does **not** fire `OnAuthoritativeApplied`.

---

### `MP-012` — Client Visual Turn Timer Does Not Run During Online `LudoPhase.PickToken`
- **Severity:** `P1 (High)` — **Blocks:** `QA-MP-06`
- **Source Files & Lines:** `Assets/Scripts/LudoVibe/Gameplay/LudoBoardView.cs` (`L1252–1261`, `L1568–1570`)
- **Methods:** `LudoBoardView.BeginTurnControl()`, `OnlinePlaybackQueueRoutine()`
- **Verified Code Evidence:** Line `1255` only starts `_turnTimer` when `Engine.Phase == LudoPhase.Roll`. When `RollApplied` transitions to `LudoPhase.PickToken`, `BeginTurnControl()` stops `_turnTimer` and leaves it off.
- **Root Cause:** Condition narrowed to `LudoPhase.Roll` when wiring online visual timer display.
- **Impact:** Online players picking a token receive zero countdown warning ring acceleration or 3-second tick SFX before Host auto-moves at 15s.
- **Exact Reproduction Steps:** Roll a 6 online with >=2 legal tokens and wait 14s → zero timer warning ticks play before auto-move.
- **Recommended Fix:** Start local visual `_turnTimer` in `BeginTurnControl()` for both `LudoPhase.Roll` and `LudoPhase.PickToken`, and sync remaining turn seconds in `SnapshotSync`.
- **Required Automated Regression Test:**
  - **File:** `Assets/Tests/PlayMode/OnlineMultiplayerPlayModeTests.cs`
  - **Test Method:** `OnlineLudoMatch_VisualTurnTimerRunsInBothRollAndPickTokenPhases()`
  - **Assertions:** Verify `LudoView.TurnTimer.IsRunning == true` during local player's `LudoPhase.Roll` AND after `RollApplied` enters `LudoPhase.PickToken`.

---

## P2 — Medium Hardening, Observability & Test Blind Spots

### `MP-013` — Missing Local Pending-ACK Lock Causes Rapid-Tap Rejected RPC Spam Over Internet RTT
- **Severity:** `P2 (Medium)` — **Related QA:** `QA-MP-11`
- **Source Files & Methods:** `LudoBoardView.cs` — `OnDiceClicked()` (`L860–873`), `OnTokenClicked()` (`L1011–1029`)
- **Root Cause:** Online click handlers return immediately after `SubmitCommand` without setting a local in-flight acknowledgment guard.
- **Impact:** Double-tapping Dice/Token under `200–400ms` RTT sends extra commands rejected by Host, playing error SFX and showing error toasts during the player's own valid turn.
- **Exact Reproduction Steps:** Under `300ms` RTT, tap Dice twice within `100ms` → second command returns `CommandRejected` and triggers `SfxId.Invalid`.
- **Recommended Fix:** Add `_awaitingOnlineAck` flag (with `3s` safety reset) cleared on `RollApplied` / `MoveApplied` / `CommandRejected` / `SnapshotSync`.
- **Required Automated Regression Test:** PlayMode test verifying 2 rapid `OnDiceClicked()` invocations before server response transmit exactly `1` command through `IMatchTransport.SendCommand`.

---

### `MP-014` — No Deterministic `StateHash` Verification Alongside `StateVersion`
- **Severity:** `P2 (Medium)`
- **Source Files & Methods:** `OnlineProtocolVersion.cs` (`L46–73`), `MultiplayerArchitecture.cs` (`L856–881`), `LudoEngine.cs`
- **Root Cause:** Delta sync verifies only monotonic `StateVersion` counter, not a hash of board positions.
- **Impact:** Silent state divergence producing identical `StateVersion` (e.g., rule mismatch) would go undetected until snapshot sync.
- **Exact Reproduction Steps:** Mutate 1 token index on `LocalMirror` without changing `StateVersion`, then apply a valid remote roll → `StateVersion` check passes despite diverged board.
- **Recommended Fix:** Add `LudoEngine.ComputeStateHash()` (FNV-1a over `TurnIndex`, `Phase`, `SixStreak`, and all `Tokens[0..3]`), include `StateHash` in `OnlineWireMessage`, and call `RequestSnapshot` on mismatch.
- **Required Automated Regression Test:** EditMode test mutating 1 `LocalMirror` token silently and asserting next `RollApplied` triggers `RequestSnapshot` via hash mismatch.

---

### `MP-015` — Missing Session Create/Join Timeouts, Host Backgrounding Gap & Remote `TokenSkinId` Ignored
- **Severity:** `P2 (Medium)`
- **Source Files & Methods:** `MultiplayerSessionService.cs` (`L108, L161, L484`), `OnlineMatchCoordinator.cs` (`L147–151`), `LudoBoardView.cs` (`L661, L712`)
- **Root Cause:** Async UGS calls lack explicit `CancellationToken` timeout wrappers; mobile host suspend has no proactive handling; `LudoBoardView` looks up only `_app.State.Data.EquippedToken`.
- **Impact:** Hung Relay calls wait indefinitely on SDK defaults; mobile Host backgrounding stalls guests silently until transport times out; remote players' cosmetics don't display on board.
- **Exact Reproduction Steps:** Join room with player B equipping `"crown"` while player A equips `"pin"` → player A sees `"pin"` for both players.
- **Recommended Fix:** Wrap `CreateSessionAsync` / `JoinSessionByCodeAsync` with `15s` timeout cancellation; warn/handle Host `OnApplicationPause(true)`; apply per-seat `TokenSkinId` from roster.
- **Required Automated Regression Test:** EditMode/PlayMode test verifying per-seat token sprite lookup uses roster `TokenSkinId` with safe fallback to `"pin"` if invalid.

---

### `MP-016` — No Developer-Only Multiplayer Diagnostics HUD (and Animation-Drop QA Trigger)
- **Severity:** `P2 (Medium)` — **Accelerates:** `QA-MP-01`..`QA-MP-15` (especially `QA-MP-12`)
- **Source Files:** `OnlineMatchCoordinator.cs`, `NetworkMatchManager`, `OnlineRoomOverlay.cs`
- **Root Cause:** No `#if UNITY_EDITOR || DEVELOPMENT_BUILD` telemetry overlay was added in Phase 8.
- **Impact:** Slows live Relay debugging and makes mid-animation disconnect timing (`QA-MP-12`) harder to repeat reliably.
- **Exact Reproduction Steps:** Launch Development APK in online match → no UI exposes RTT, `LastAppliedSequence`, `StateVersion`, `ReconnectAttempts`, or `HasSyncedSnapshot`.
- **Recommended Fix:** Add toggleable dev-only diagnostics overlay displaying Connection State, `PlayerId`, Seat, Role, Relay status, RTT (`UnityTransport.GetCurrentRtt`), `LastAppliedSequence`, `StateVersion`, `ReconnectAttempts`, `HasSyncedSnapshot`, `LastError`, plus a dev-only `"Simulate Drop"` button for repeatable `QA-MP-12` testing.
- **Required Automated Regression Test:** PlayMode test confirming diagnostics overlay is compiled out (`#if UNITY_EDITOR || DEVELOPMENT_BUILD`) in Release builds and renders accurate state fields in Editor.

---

### `MP-017` — Automated Multiplayer Test Suite Blind Spots
- **Severity:** `P2 (Medium)`
- **Source Files:** `MultiplayerSyncTests.cs`, `Phase8OnlineSecurityAndSyncTests.cs`, `OnlineMultiplayerPlayModeTests.cs`
- **Root Cause:** Loopback test only ran single-process `StartHost()` (`0` remote clients), and suites did not exercise idle heartbeat ticking, post-win visual token position, multi-guest disconnect, or RPC flooding.
- **Impact:** Allowed all 6 P0 defects (`MP-001`–`MP-006`) and `MP-008` to pass `245/245` green while broken for real internet play.
- **Exact Reproduction Steps:** Inspect `OnlineMultiplayerPlayModeTests.cs:236–308` (`StartHost()` only, zero `StartClient()`).
- **Recommended Fix:** Implement every automated regression test specified under `MP-001` through `MP-016` above as part of Phase 9A/9B before executing the physical QA matrix.
- **Required Automated Regression Test:** Full passing EditMode + PlayMode run containing all new regression tests above (`>= 257` total tests) archived with commit SHA and execution date.
