# Ludo Vibe — Phase 9 Hardened Network Architecture

**Scope:** Host-authoritative NGO `2.14.0` + UGS Multiplayer Services `2.4.1` + Unity Relay (Private 2–4P Zero-Economy Friendly Rooms).  
**Last Updated:** `2026-12-18` (Post-Phase 9D)

---

## 1. End-to-End Authoritative Pipeline (Post-Phase 9)

```mermaid
flowchart TD
    UI["LudoBoardView (Pending-ACK Lock 3.5s + Immutable OnlineQueuedFrame)"]
    NMM["NetworkMatchManager (Sequence Gap Guard + FNV-1a StateHash Check)"]
    NMT["NgoMatchTransport (OnPacketReceived + OnHeartbeatReceived + Rebindable Authority)"]
    AUTH["NetworkLudoAuthorityBehaviour (Rate Limiter + 3.5s Ping + Nonce Rotation + Spawned Prefab m_InScenePlaced=0)"]
    SESS["AuthoritativeLudoSession (Single LudoEngine + Paced Bot Scheduler + 30s Grace)"]
    DIAG["OnlineDiagnosticsOverlay (Editor/Dev Only - Stripped in Release)"]

    UI -->|"1. GameCommand (ACK-locked)"| NMM
    NMM -->|"2. SendCommand (ForcedDice stripped)"| NMT
    NMT -->|"3. SubmitWireServerRpc"| AUTH
    AUTH -->|"4. SenderClientId -> PlayerId + Rate Limit"| SESS
    SESS -->|"5. AuthoritativePacket + StateHash + SeatBindings"| AUTH
    AUTH -->|"6. BroadcastWireClientRpc / SendDirectWireClientRpc + 3.5s Ping"| NMT
    NMT -->|"7. Packet / Heartbeat"| NMM
    NMM -->|"8. Mirror Apply + Hash Verify -> Auto SnapshotSync on Drift"| UI
    NMM -.->|"Read-Only Telemetry"| DIAG
```

---

## 2. Wire Protocol v1.1 (`OnlineProtocolVersion.cs`)

All client ↔ server RPC strings pass through `OnlineProtocolVersion.ValidateAndDeserialize()` (`<= 32,768` bytes; snapshots `<= 24,576` bytes; rosters `<= 8,192` bytes).

| `OnlineWireKind` | Direction | Validation & Purpose |
| :--- | :---: | :--- |
| `Command` (`1`) | Client → Server | Strict `CommandId` (`<= 64` chars), valid `GameCommandType`, `TokenIndex [-1..3]`, `ForcedDiceValue` always stripped to `null`. |
| `AuthoritativePacket` (`2`) | Server → Clients | Monotonic `Sequence`, `StateVersion`, 32-bit FNV-1a `StateHash`, validated `SnapshotJson` on `SnapshotSync` / `MatchSettled`. |
| `LobbyRoster` (`3`) | Server → Clients | Host-first deterministic seat ordering, unique capacity colors, TMP-sanitized names, per-seat `TokenSkinId`. |
| `RequestSnapshot` (`4`) | Client → Server | Rate-limited (`1 / 2.0s` per client); triggers direct validated `SnapshotSync` (and idempotent seat reclaim if disconnected). |
| `EmojiReaction` (`5`) | Client ↔ Server | Strict `EmojiIndex [0..4]`, server-overwritten `ActorColor` from authenticated seat, rate-limited (`1 / 1.5s`), 1 active bubble/seat UI cap. |
| `Ping` (`6`) | Server → Clients | Broadcast every `3.5s` during active matches; resets guest `ConnectionRecoveryManager.SecondsSinceLastPacket` (`18s` timeout). |
| `ReconnectToken` (`7`) | Server → Client (Direct) | 128-bit hex single-use cryptographic nonce cached in `LatestReconnectToken`, consumed on reconnect approval and immediately rotated on `OnClientConnectedCallback`. |

---

## 3. Connection, Heartbeat & Reconnection Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Disconnected
    Disconnected --> Connected : NgoMatchTransport Bound (Pre-Match Lobby)
    Connected --> InMatch : First Validated SnapshotSync (SeatBindings + TurnRemainingSeconds)
    InMatch --> InMatch : AuthoritativePacket or 3.5s Ping Heartbeat
    InMatch --> Reconnecting : Transport Drop OR 18s Silence (Guest Only - Host Loopback Suppressed)
    Reconnecting --> SyncingSnapshot : TryReconnectSessionAsync + Nonce Validation + RefreshAuthorityAfterReconnectAsync + BindAuthority
    SyncingSnapshot --> InMatch : Validated SnapshotSync + Rotated ReconnectToken
    Reconnecting --> Abandoned : MaxReconnectAttempts (5) Exceeded
    Abandoned --> [*] : Safe Abort Modal (0 Coins / 0 Stats)
```

### Key Architectural Guarantees Restored in Phase 9
1. **Atomic Seat Recovery:** Every `SnapshotSync` embeds `SeatBindings` (`PlayerId -> PlayerColor`) and `TurnRemainingSeconds`. Even if a client receives `SnapshotSync` without a prior `LobbyRoster`, `AssignedSeatColor`, `IsLocalOwner`, and the visual countdown synchronize immediately.
2. **Respawned Authority Rebinding:** After transport teardown, NGO destroys the previous `NetworkLudoAuthorityBehaviour` and replicates a new instance. `MultiplayerSessionService.RefreshAuthorityAfterReconnectAsync()` locates the fresh instance via `NetworkLudoAuthorityBehaviour.FindFor(nm)`, replays `LatestReconnectToken` & `LatestRoster`, and `OnlineMatchCoordinator.RebindAuthorityAfterReconnect()` cleanly unsubscribes old delegates before binding `NgoMatchTransport.BindAuthority(fresh)`.
3. **Immutable FIFO Playback:** `LudoBoardView` snapshots `Engine.ExportSnapshot()` into `OnlineQueuedFrame` at packet enqueue time, preventing queued future packets or `Engine.IsActive = false` (winning move) from distorting in-flight hops or freezing winning completion percentages below `100%`.
4. **Paced Server Bot Takeover:** Disconnected seats tick their `30s` grace counters independently (no early return mid-loop). Upon promotion, `ExecuteAuthoritativeBotStep()` executes one phase step at a time (`0.95s` roll delay, `0.85s` pick delay, `0.90s` post-turn grace).
5. **State Divergence Self-Healing:** Every incremental `RollApplied` and `MoveApplied` carries the authoritative `ComputeStateHash()` (FNV-1a). Any mismatch in `StateVersion`, `Sequence` (including control packets), or `StateHash` automatically clears `HasSyncedSnapshot` and triggers a full `SnapshotSync` recovery.
6. **Host Pause Resilience:** Resuming from OS backgrounding as Host checks `NetworkManager.IsListening` and authority spawn state, immediately broadcasting a fresh heartbeat and direct snapshots to guests — or safely aborting if the OS terminated the Host socket.
