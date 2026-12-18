# Ludo Vibe — Multiplayer Sequence Diagrams

> Exact call-level execution traces derived strictly from the audited source files (HEAD `a3fd59d`). Known P0/P1 audit findings (`MP-001`–`MP-013`) are annotated inline where race conditions or failures occur.

---

## 1. Room Creation & Guest Join Flow (UGS MPS + Relay + NGO)

```mermaid
sequenceDiagram
    actor HostUI as Host (OnlineRoomOverlay)
    participant HCoord as Host OnlineMatchCoordinator
    participant HSess as Host MultiplayerSessionService
    participant UGS as Unity Gaming Services (Auth + MPS + Relay)
    participant HBoot as Host MultiplayerBootstrap / NGO
    participant HAuth as Host NetworkLudoAuthorityBehaviour
    actor GuestUI as Guest (OnlineRoomOverlay)
    participant GCoord as Guest OnlineMatchCoordinator
    participant GSess as Guest MultiplayerSessionService

    HostUI->>HCoord: CreatePrivateRoomAsync(capacity: 2..4)
    HCoord->>HSess: CreatePrivateRoomAsync(cap, name, avatar, skin)
    HSess->>UGS: UgsAuthenticationService.EnsureSignedInAsync()
    UGS-->>HSess: AuthEnsureResult(PlayerId)
    HSess->>HBoot: EnsureNetworkManager(ValidateClientApproval)
    HSess->>HBoot: SetConnectionPayload(nm, hostPid, "CREATE")
    HSess->>UGS: CreateSessionAsync(IsPrivate=true, WithRelayNetwork)
    UGS-->>HSess: IHostSession (RoomCode, NGO Host started)
    HSess->>HBoot: SpawnAuthorityOnServer(nm)
    Note right of HBoot: [MP-005] Prefab has m_InScenePlaced=1
    HBoot-->>HSess: NetworkLudoAuthorityBehaviour (Spawned)
    HSess->>HAuth: BindClientIdentity(ServerClientId, hostPid)
    HSess->>HSess: RebuildHostRoster() -> OnRosterUpdated
    HSess-->>HCoord: RoomOperationResult(Succeeded, RoomCode)
    HCoord->>HCoord: BindNgoTransport(Authority, hostPid)
    Note over HCoord: [MP-002] BindTransport resets AssignedSeatColor=null and sends pre-match RequestSnapshot!

    GuestUI->>GCoord: JoinPrivateRoomAsync(roomCode)
    GCoord->>GSess: JoinPrivateRoomAsync(cleanCode, name, avatar, skin)
    GSess->>UGS: EnsureSignedInAsync() -> guestPid
    GSess->>HBoot: EnsureNetworkManager(null) + SetConnectionPayload("1|guestPid|code")
    GSess->>UGS: JoinSessionByCodeAsync(cleanCode)
    UGS->>HBoot: NGO Connection Request (Payload)
    HBoot->>HSess: ValidateClientApproval(payload, guestClientId)
    Note over HSess: [MP-006] Calls _session.HasPlayer(guestPid) - races async UGS session sync!
    HSess->>HAuth: BindClientIdentity(guestClientId, guestPid)
    HBoot-->>GSess: Approved -> NGO Client Connected
    HBoot->>HSess: OnServerNgoClientConnected(guestClientId)
    HSess->>HAuth: SendDirectRoster(guestClientId, roster)
    GSess->>GSess: Poll <= 6000ms for NetworkLudoAuthorityBehaviour.ActiveInstance
    Note right of GSess: [MP-005] Remote spawn fails if m_InScenePlaced=1 blocks replication
    GSess-->>GCoord: RoomOperationResult(Succeeded, RoomCode)
    GCoord->>GCoord: BindNgoTransport(Authority, guestPid)
```

---

## 2. Ready Check & Match Start Handshake

```mermaid
sequenceDiagram
    actor Players as Host & Guests (OnlineRoomOverlay)
    participant HSess as Host MultiplayerSessionService
    participant UGS as UGS MPS Session
    participant HAuth as Host NetworkLudoAuthorityBehaviour
    participant AuthSess as AuthoritativeLudoSession
    participant Clients as All Clients (Host & Guests NetworkMatchManager)
    participant Views as All Clients (OnlineMatchCoordinator & LudoBoardView)

    Players->>UGS: SetReadyAsync(true) -> SaveCurrentPlayerDataAsync()
    UGS-->>HSess: PlayerPropertiesChanged
    HSess->>HSess: RebuildHostRoster() -> PublishRoster()
    Players->>HSess: Host taps START MATCH -> StartOnlineMatchAsync()
    HSess->>UGS: RefreshAsync() + CanHostStartMatch()
    HSess->>UGS: host.IsLocked = true -> SavePropertiesAsync()
    HSess->>HSess: Final CanHostStartMatch() recheck (unlocks on drop)
    HSess->>HAuth: StartAuthoritativeMatch(cfg, participants, roster)
    HAuth->>AuthSess: CreateSession(cfg, participants, allowAiFill=false)
    Note over AuthSess: Forces IsPractice=true, PotPrize=0, IsSeatsLocked=true
    AuthSess->>HAuth: BroadcastSnapshot("session_start") [Sequence=1]
    HAuth->>Clients: BroadcastWireClientRpc(SnapshotSync)
    Note over Clients: [MP-002] SnapshotSync arrives BEFORE PublishRoster! LocalSeatColor may be null/stale!
    HAuth->>Clients: PublishRoster(roster with MatchStarted=true, ActiveMatchId)
    Clients->>Views: OnAuthoritativeApplied(SnapshotSync)
    Views->>Views: EnterOnlineLudoMatch(netMgr, LocalSeatColor) -> StartOnlineMatch()
```

---

## 3. Authoritative Gameplay Turn, Capture, Victory & FIFO Playback

```mermaid
sequenceDiagram
    actor Local as Active Player (LudoBoardView)
    participant NMM as Client NetworkMatchManager
    participant NGO as NgoMatchTransport
    participant HAuth as Host NetworkLudoAuthorityBehaviour
    participant AuthSess as AuthoritativeLudoSession
    participant AllNMM as All Clients NetworkMatchManager
    participant AllUI as All Clients LudoBoardView (FIFO Queue)

    Local->>Local: OnDiceClicked() [Checks CanAcceptRollInput]
    Note over Local: [MP-013] No pending-ACK lock: rapid taps send duplicate RPCs
    Local->>NMM: SubmitCommand(GameCommand.CreateRoll)
    NMM->>NGO: SendCommand(localPid, cmd) [Strips ForcedDiceValue=null]
    NGO->>HAuth: SubmitWireServerRpc(wireJson)
    HAuth->>HAuth: Lookup ClientId->PlayerId; ValidateAndDeserialize (v1, <=32KB)
    Note over HAuth: [MP-010] No per-client RPC flood rate limit
    HAuth->>AuthSess: HandleClientCommand(senderPid, cmd)
    AuthSess->>AuthSess: Auth Seat + GameCommandValidator (Dup/StateVer/Phase)
    AuthSess->>AuthSess: LudoEngine.ExecuteRoll(null) [Host RNG]
    AuthSess->>HAuth: OnBroadcast(RollApplied, Seq=N, StateVer, DiceValue)
    HAuth->>AllNMM: BroadcastWireClientRpc(RollApplied)
    AllNMM->>AllNMM: Sequence check -> LocalMirror.ExecuteRoll(DiceValue)
    AllNMM->>AllUI: OnAuthoritativeApplied -> Enqueue(_onlineQueue)
    AllUI->>AllUI: OnlinePlaybackQueueRoutine -> Ease.AnimateDiceShuffle()

    Local->>NMM: OnTokenClicked -> SubmitCommand(PickToken)
    NMM->>HAuth: SubmitWireServerRpc(PickToken)
    HAuth->>AuthSess: HandleClientCommand -> LudoEngine.ExecuteMove(tokenIndex)
    AuthSess->>HAuth: OnBroadcast(MoveApplied, Seq=N+1, TokenIndex)
    opt If moveRes.WonMatch == true
        AuthSess->>HAuth: SettleAuthoritativeWinner -> OnBroadcast(MatchSettled, Snapshot)
    end
    HAuth->>AllNMM: BroadcastWireClientRpc(MoveApplied [+ MatchSettled])
    AllNMM->>AllNMM: LocalMirror.ExecuteMove() [+ ApplySnapshot(IsActive=false)]
    AllNMM->>AllUI: Enqueue MoveApplied [+ MatchSettled]
    Note over AllUI: [MP-004] MatchSettled sets IsActive=false so RefreshVisuals exits at L710 -> win token snaps back!
    AllUI->>AllUI: AnimateTokenHop -> Capture FlyBack -> OnOnlineMatchFinished (0 coins/stats)
```

---

## 4. Idle Heartbeat Failure (`MP-001`), Guest Disconnect, 30s Bot Takeover & Reconnect

```mermaid
sequenceDiagram
    participant HUpdate as Host Update() (15s TurnTimer)
    participant HAuth as Host AuthoritativeLudoSession
    participant GRec as Guest ConnectionRecoveryManager (12s Heartbeat)
    participant GCoord as Guest OnlineMatchCoordinator
    participant GNgo as Guest NgoMatchTransport

    Note over HUpdate,GRec: [MP-001] Initially stuck in Connected (0 heartbeat); post-reconnect InMatch times out at 12s (no Ping)!
    GRec->>GCoord: HeartbeatTimeout (12s post-reconnect) -> NotifyDisconnected() -> Reconnecting
    Note over HUpdate: If Host enters InMatch and hits 12s silence, Host skips reconnect and aborts match!

    Note over HAuth,GNgo: Real Guest Network Drop (Wi-Fi -> 4G)
    GNgo->>GRec: OnClientDisconnectCallback -> NotifyDisconnected()
    HUpdate->>HAuth: OnServerNgoClientDisconnected -> HandlePlayerDisconnect(guestPid)
    HAuth->>AllClients: Broadcast PlayerDisconnected (30s grace)
    loop Host TickServer(dt) for 30s
        HAuth->>HAuth: seat.DisconnectedSeconds += dt
    end
    HAuth->>HAuth: >= 30s -> seat.ReplacedByBot = true
    HAuth->>AllClients: Broadcast SeatControlChanged(ReplacedByBot=true)
    Note over HAuth: [MP-003] TickServer runs ExecuteAuthoritativeAutoAction() EVERY FRAME (60/sec) while bot owns turn!

    GRec->>GCoord: Backoff Timer -> OnReconnectAttempt
    GCoord->>GCoord: AttemptGuestReconnectAsync() -> _session.ReconnectAsync()
    Note over GCoord,GNgo: [MP-008] NgoMatchTransport._authority keeps OLD despawned ref -> IsConnected=false -> RequestSnapshot never sent!
    Note over HAuth: [MP-006] ValidateClientApproval calls NotifyClientReconnectedOnServer BEFORE client connects!
```

---

## 5. Host Disconnect & Safe Match Abort Flow

```mermaid
sequenceDiagram
    actor Host as Host Device
    participant HSess as Host MultiplayerSessionService
    participant HAuth as Host NetworkLudoAuthorityBehaviour
    participant UGS as UGS MPS Session
    participant GCoord as Guest OnlineMatchCoordinator
    participant GOverlay as Guest OnlineRoomOverlay
    participant GApp as Guest LudoVibeApp

    alt Host Leaves Gracefully
        Host->>HSess: LeaveRoomInternalAsync()
        HSess->>HAuth: AbortMatchFromServer("Host ended the room.")
        HAuth->>GCoord: BroadcastWireClientRpc(MatchAborted)
        HSess->>UGS: host.DeleteAsync() + ShutdownNetwork()
    else Host Crashes / Loses Internet
        UGS-->>GCoord: SessionDeleted or SessionHostChanged
        Note over GCoord: Host migration intentionally disabled in v1
    end

    GCoord->>GCoord: HandleMatchAborted(reason) -> State=Aborted
    GCoord->>GApp: OnOnlineMatchAborted(reason)
    GApp->>GApp: LudoView.StopMatch() + SetRunState(Ended)
    GApp->>GOverlay: ShowAbortModal(reason)
    Note over GOverlay: Friendly abort shown (0 coins/stats). [MP-007] Android Back opens Pause Settings here!
```
