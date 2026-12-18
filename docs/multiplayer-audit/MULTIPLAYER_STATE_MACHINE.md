# Ludo Vibe — Multiplayer State Machines

> Formal state machine audit covering all 5 interacting state machines in the Phase 8 online multiplayer subsystem, including exact transition triggers, invariants, and illegal/stuck states identified in the read-only audit.

---

## 1. `OnlineMatchState` (`OnlineMatchCoordinator.cs`)

Owns the top-level online user flow from Lobby button tap through match completion or abort.

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Authenticating : CreatePrivateRoomAsync() / JoinPrivateRoomAsync()
    Authenticating --> Idle : Auth / Session Failure
    Authenticating --> InRoomLobby : Session Created / Joined + BindNgoTransport
    InRoomLobby --> Starting : Host StartOnlineMatchAsync()
    InRoomLobby --> Idle : LeaveOnlineAsync() / SessionClosed
    Starting --> InRoomLobby : StartOnlineMatchAsync Failed
    Starting --> Playing : First Valid SnapshotSync (if LocalSeatColor.HasValue)
    InRoomLobby --> Playing : Guest Receives First SnapshotSync (if LocalSeatColor.HasValue)
    Playing --> Reconnecting : ConnectionRecovery -> Reconnecting / SyncingSnapshot
    Reconnecting --> Playing : ConnectionRecovery -> InMatch (Packet Received)
    Reconnecting --> Aborted : ConnectionRecovery -> Abandoned / SessionClosed
    Playing --> Aborted : MatchAborted / SessionClosed / SessionHostChanged
    Starting --> Aborted : SessionClosed / MatchAborted
    Playing --> Completed : MatchSettled Packet Applied
    Completed --> Idle : LeaveOnlineAsync()
    Aborted --> Idle : LeaveOnlineAsync() (Abort Modal Return to Lobby)
```

### Audited State Machine Defects on `OnlineMatchState`
- **Stuck in `InRoomLobby` (`MP-002`):** Transition `InRoomLobby / Starting -> Playing` requires `LocalSeatColor.HasValue` at the moment `SnapshotSync` arrives (`OnlineMatchCoordinator.cs:198`). Because `SnapshotSync` is broadcast *before* `PublishRoster`, a guest whose `LocalSeatColor` wasn't initialized yet stays permanently trapped in `InRoomLobby`.
- **Orphaned Lobby UI (`MP-007`):** When Host leaves before match start, Guest transitions `InRoomLobby -> Idle` (`OnlineMatchCoordinator.cs:249`), but `OnlineRoomOverlay.HandleOnlineStateChanged` (`L438–452`) only handles `Reconnecting`, `Playing`, and `Aborted` — leaving the dead Room Lobby overlay open on Guest's screen!
- **False `Playing -> Reconnecting -> Aborted` (`MP-001`):** Triggered after `12s` of normal gameplay inactivity due to missing `Ping` heartbeats.

---

## 2. `MatchConnectionState` (`ConnectionRecoveryManager` in `MultiplayerArchitecture.cs`)

Owns transport health tracking, heartbeat timeouts, and exponential reconnect backoff (`1.5s * 1.75^(attempt - 1)`, max `5` attempts).

```mermaid
stateDiagram-v2
    [*] --> Disconnected
    Disconnected --> Connected : MarkConnected(inMatch=false) [BindTransport]
    Disconnected --> InMatch : MarkConnected(inMatch=true)
    Connected --> InMatch : SnapshotSync / Packet Received? (Note: stays Connected until Reconnecting!)
    InMatch --> Reconnecting : SecondsSinceLastPacket >= 12s [MP-001] OR NotifyDisconnected()
    Connected --> Reconnecting : NotifyDisconnected()
    Reconnecting --> SyncingSnapshot : NotifyReconnected() [Requests SnapshotSync]
    Reconnecting --> Abandoned : ReconnectAttempts > MaxReconnectAttempts (5)
    SyncingSnapshot --> InMatch : RecordPacketReceived()
    Reconnecting --> InMatch : RecordPacketReceived()
```

### Audited State Machine Defects on `MatchConnectionState`
- **No `Connected -> InMatch` Transition on Normal Match Start!**
  - Look closely at `MultiplayerArchitecture.cs:727` and `609–617`:
    - `BindTransport` calls `Recovery.MarkConnected(inMatch: false)` → sets `State = Connected`!
    - `RecordPacketReceived()` (`L609–617`) ONLY transitions to `InMatch` if `State == SyncingSnapshot || State == Reconnecting`!
    - **HOLD ON — TRACE WHAT THIS MEANS:**
      - On normal initial join (without a disconnect), `Recovery.State` stays `Connected` (NOT `InMatch`), so `Tick()` line 638 (`if (State == MatchConnectionState.InMatch)`) actually does NOT tick `SecondsSinceLastPacket` **UNTIL** the player experiences their first disconnect/reconnect (after which `State` becomes `InMatch`, and THEN the `12s` heartbeat timer starts killing the match every 12 seconds of silence!!)!
      - What a subtle, razor-sharp state-machine bug! First connection has **ZERO** heartbeat monitoring (stays stuck in `Connected` forever even if Relay silently blackholes!), and post-reconnect connection has a **12-second false-positive heartbeat killer** (`MP-001`)!
- **Host Loopback Stuck in `Reconnecting -> Abandoned` (`MP-001`):** Once `InMatch` is entered, if Host ever triggers `Reconnecting`, `OnlineMatchCoordinator.HandleReconnectAttempt` skips Host (`!_sessions.IsHost`), guaranteeing `Abandoned`.

---

## 3. Room Lobby & Per-Seat Control State Machine (`MultiplayerSessionService` + `MatchSeatBinding`)

```mermaid
stateDiagram-v2
    state "Lobby Phase (IsLocked=false)" as Lobby {
        [*] --> OpenSeat
        OpenSeat --> JoinedNotReady : Player Joined (IsConnected=true, IsReady=false)
        JoinedNotReady --> JoinedReady : SetReadyAsync(true)
        JoinedReady --> JoinedNotReady : SetReadyAsync(false)
        JoinedNotReady --> OpenSeat : Player Left
        JoinedReady --> OpenSeat : Player Left
    }

    Lobby --> MatchActive : Host StartOnlineMatchAsync [>=2 Ready, IsLocked=true, IsSeatsLocked=true]

    state "Match Active (Seats Locked)" as MatchActive {
        [*] --> HumanConnected
        HumanConnected --> DisconnectedGrace : OnServerNgoClientDisconnected [30s Timer]
        DisconnectedGrace --> HumanConnected : Reconnect within 30s [SnapshotSync]
        DisconnectedGrace --> BotControlled : DisconnectedSeconds >= 30s [SeatControlChanged(true)]
        BotControlled --> HumanConnected : Reconnect Reclaim [SeatControlChanged(false) + SnapshotSync]
    }

    MatchActive --> MatchSettled : Player Finishes All 4 Tokens [MatchSettled]
    MatchActive --> MatchAborted : Host Disconnect / Leave [MatchAborted]
```

### Seat Control Invariants Verified
- **Seat Lock:** Once `IsSeatsLocked == true`, unseated `PlayerId`s are rejected by `ValidateClientApproval` (`MultiplayerSessionService.cs:370–375`).
- **Bot Isolation:** While `seat.ReplacedByBot == true`, human commands for that seat are rejected (`MultiplayerArchitecture.cs:192–193`) until reconnect reclaim completes.
- **Defect (`MP-003`):** Inside `BotControlled`, `TickServer()` lacks any turn delay timer, causing immediate frame-rate bot execution.

---

## 4. `LudoPhase` Engine State Machine (Host Authoritative vs Client `LocalMirror`)

```mermaid
stateDiagram-v2
    [*] --> Roll : StartMatch / CreateSession (TurnNumber=1, StateVersion=1)
    Roll --> Roll : 3rd Consecutive 6 (Turn Advances, SixStreak=0)
    Roll --> Roll : 0 Eligible Tokens (Turn Advances or Unplayable-6 Bonus)
    Roll --> PickToken : >=1 Eligible Tokens (StateVersion += 2)
    PickToken --> Roll : ExecuteMove (BonusTurn -> Same Turn; Normal -> Next Turn)
    PickToken --> Over : ExecuteMove (All 4 Tokens == 56, IsActive=false)
    Roll --> Over : AbortMatch / Stop (IsActive=false)
    PickToken --> Over : AbortMatch / Stop (IsActive=false)
```

- **StateVersion Increment Rule:** `ExecuteRoll` increments `StateVersion` by `+2` (once after roll at `L413`, once after phase resolution at `L422/444/463/479`); `ExecuteMove` increments `StateVersion` by `+1` (`L613`).
- **Invariant:** `LudoPhase.Animating` is never entered inside pure C# `LudoEngine` during online play (animations live strictly in `LudoBoardView`'s FIFO coroutine).

---

## 5. `LudoBoardView` Online Playback & Input-Gate State Machine

```mermaid
stateDiagram-v2
    [*] --> AwaitingSnapshot : StartOnlineMatch()
    AwaitingSnapshot --> IdleReady : SnapshotSync (HasSyncedSnapshot=true, Queue Empty)
    IdleReady --> AwaitingServerRpc : Local OnDiceClicked / OnTokenClicked [No Lock - MP-013]
    AwaitingServerRpc --> AnimatingQueue : RollApplied / MoveApplied Enqueued
    IdleReady --> AnimatingQueue : Remote Packet Enqueued
    AnimatingQueue --> AnimatingQueue : Next Packet in _onlineQueue (FIFO)
    AnimatingQueue --> IdleReady : Queue Drained -> BeginTurnControl()
    AnimatingQueue --> MatchEnded : MatchSettled Dequeued -> OnOnlineMatchFinished()
    AnimatingQueue --> IdleReady : SnapshotSync -> ForceReconstructVisuals() (Clears Queue)
    IdleReady --> InputLockedReconnect : NetworkMatchManager.IsReconnecting == true
    InputLockedReconnect --> IdleReady : Reconnected + SnapshotSync -> ForceReconstructVisuals()
    IdleReady --> Stopped : MatchAborted / StopMatch()
    AnimatingQueue --> Stopped : MatchAborted / StopMatch()
```

### Input-Gate Guard Formula (`LudoBoardView.cs:88–98`)
```csharp
CanAcceptRollInput / CanAcceptTokenInput:
  _app.RunState == Playing
  && _app.Modals.ActiveModal == ModalId.None
  && !_isAnimating && !_diceTumbling && !_onlineQueueBusy
  && Engine.IsActive && Engine.Phase == (Roll | PickToken)
  && Engine.CurrentPlayer != null && !Engine.CurrentPlayer.IsBot
  && _onlineNet.HasSyncedSnapshot && !_onlineNet.IsReconnecting && !_onlineNet.IsAborted
  && Engine.CurrentPlayer.Color == _onlineLocalColor
```
- **Gaps Identified:**
  1. Missing `!_awaitingCommandAck` allows rapid multi-taps to send duplicate RPCs before host response arrives (`MP-013`).
  2. `MatchSettled` mutates `LocalMirror.IsActive = false` before `MoveApplied` finishes animating, breaking `RefreshVisuals(false)` at `L710` (`MP-004`).
  3. `BeginTurnControl()` only starts local visual `_turnTimer` when `Engine.Phase == LudoPhase.Roll`, omitting `LudoPhase.PickToken` (`MP-012`).
