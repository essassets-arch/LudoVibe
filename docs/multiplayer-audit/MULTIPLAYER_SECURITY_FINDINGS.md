# Ludo Vibe — Multiplayer Security & Anti-Cheat Findings

> **Audit Scope:** Strictly **READ-ONLY** security audit of Phase 8 Online Multiplayer (`OnlineProtocolVersion.cs`, `MultiplayerArchitecture.cs`, `MultiplayerBootstrap.cs`, `NetworkLudoAuthorityBehaviour.cs`, `NgoMatchTransport.cs`, `MultiplayerSessionService.cs`, `OnlineMatchCoordinator.cs`, `UgsAuthenticationService.cs`, `LudoBoardView.cs`, `LudoEngine.cs`).
> **Audit Date:** `2026-12-17` (HEAD `a3fd59d`)

---

## 1. Fundamental Architectural Trust Warning: Host-Authoritative NGO != Trusted Dedicated Server

**Critical Security Classification:** Ludo Vibe Phase 8 uses **Host-Authoritative Netcode for GameObjects (`NetworkManager.StartHost`)** over Unity Relay. In this topology, **one human player's device (the Host) executes `AuthoritativeLudoSession`, `LudoEngine`, and dice RNG inside host process memory.**

- **What Host-Authoritative NGO Protects Against:**
  - Malicious **Guest** forging dice values (`ForcedDiceValue` stripped).
  - Malicious **Guest** acting out of turn, moving another player's token, spoofing `ActorColor`, or replaying old commands.
  - Unseated outsiders joining a locked in-progress room.
- **What Host-Authoritative NGO CANNOT Protect Against:**
  - A **modified Host APK / memory editor (Frida, GameGuardian, Cheat Engine)** forcing `DiceValue = 6` on Host's turns and `1` on Guests' turns.
  - A **malicious Host** silently dropping a specific Guest's `SubmitWireServerRpc` packets until the Guest times out, or selectively aborting the room when losing.
  - A **malicious Host** broadcasting tampered `SnapshotSync` / `MatchSettled` packets that are structurally valid (`-1..56`) yet fabricated to declare Host the winner.
- **Architectural Implication:** Keeping v1 Online Mode strictly locked to **zero-economy, zero-stat private friendly rooms** (`IsPractice = true`, `EntryFee = 0`, `PotPrize = 0`, `Wins`/`Matches` untouched) is **mandatory and non-negotiable**. Introducing coin wagers, leaderboards, tournaments, or real-money rewards requires migrating `AuthoritativeLudoSession` to **trusted dedicated servers** (headless Linux servers with CSPRNG dice).

---

## 2. Security Audit Checklist (11 Required Vectors)

| # | Security Vector | Status | Exact Source Code Evidence |
| :-: | :--- | :---: | :--- |
| 1 | **RPC Sender Identity** | **PASS (with Join Race `MP-006`)** | `NetworkLudoAuthorityBehaviour.SubmitWireServerRpc` (`L170–176`) resolves `senderClientId = rpcParams.Receive.SenderClientId` via server-side `_clientToPlayer` dictionary and rejects unmapped clients. |
| 2 | **Seat Ownership** | **PASS (Server) / DEFECT (Client Start `MP-002`)** | `AuthoritativeLudoSession.HandleClientCommand` (`MultiplayerArchitecture.cs:188–195`) verifies `_seatsByPlayer[senderPlayerId]`, `seat.IsConnected`, `!seat.ReplacedByBot`, and `seat.Color == cmd.ActorColor`. |
| 3 | **`ActorColor` Validation** | **PASS** | Validated in `OnlineProtocolVersion.ValidateAndDeserialize` (`L219`: `Enum.IsDefined(typeof(PlayerColor), msg.ActorColor)`), checked against owned seat (`L194`), and overwritten for emojis (`NetworkLudoAuthorityBehaviour.cs:201–204`). |
| 4 | **`ForcedDiceValue` Stripping** | **PASS** | `GameCommand.ForcedDiceValue` is `[NonSerialized]` (`MatchCoreSystems.cs:27`), cleared in `NgoMatchTransport.SendCommand` (`L46`), omitted from `OnlineWireMessage` (`OnlineProtocolVersion.cs:88–104`), forced `null` in `ExtractCommand` (`L429`), and gated by `AllowForcedDiceForTesting` (default `false`) in `AuthoritativeLudoSession` (`L215`). |
| 5 | **Protocol & Schema Validation** | **PASS** | `OnlineProtocolVersion.ValidateAndDeserialize` (`L209–218`) enforces exact `WireProtocolVersion == 1`, `PayloadSchemaVersion == 1`, valid `OnlineWireKind`, `GameCommandType`, `AuthoritativePacketType`, `DiceValue (1..6)`, and `TokenIndex`. NGO `ConnectionApproval` also checks protocol v1 (`MultiplayerBootstrap.cs:89`). |
| 6 | **Payload Byte Limits** | **PASS (Emoji Missing Range Check)** | UTF-8 byte checks occur **before** `JsonUtility.FromJson`: `MaxWireMessageBytes = 32768` (`L188`), `MaxSnapshotBytes = 24576` (`L287`), `MaxRosterBytes = 8192` (`L269`), connection payload `<= 512` B (`MultiplayerBootstrap.cs:80`). **Gap (`SEC-002`):** `EmojiIndex` is never bounds-checked. |
| 7 | **Command Replay Protection** | **PASS** | `GameCommandValidator` (`MatchCoreSystems.cs:80–99, 118–123`) rejects duplicate `CommandId`s (last `256`), `MatchId` mismatches, and stale `ExpectedStateVersion` (`checkStateVersion: true`). |
| 8 | **RPC Flood / DoS Protection** | **FAIL (`SEC-001` / `MP-010`)** | **Zero rate limiting** on `SubmitWireServerRpc` (`NetworkLudoAuthorityBehaviour.cs:166–207`). Any connected guest can flood `RequestSnapshot` (CPU/bandwidth amplification) or `EmojiReaction` (4× broadcast amplification + unbounded UI `GameObject` instantiation in `LudoBoardView.cs:1577`). |
| 9 | **Unauthorized Room Joining** | **PASS (with Race `MP-006`)** | Rooms set `IsPrivate = true` and `IsLocked = true` on match start (`MultiplayerSessionService.cs:126, 264`). `ValidateClientApproval` verifies room code, protocol v1, and seated membership mid-match (`L359–379`). **Gap (`SEC-003`):** No client-side brute-force join cooldown; host trusts client-sent `playerId` inside `ConnectionData` against `_session.HasPlayer(playerId)`. |
| 10 | **Snapshot Tampering** | **PARTIAL (`SEC-004`, `SEC-005`)** | `ValidateSnapshotObject` validates bounds (`-1..56`, `2..4` unique seats, `TurnIndex`, `DiceValue`, `MatchId`) before `LocalMirror.ApplySnapshot`. **Gaps:** (1) `NetworkMatchManager.HandlePacket` (`L834`) still invokes `OnAuthoritativeApplied` even when snapshot validation fails (`MP-011`); (2) a malicious host can craft a schema-valid but gameplay-impossible snapshot (inherent to host authority). |
| 11 | **Host Manipulation Limitations** | **INHERENT RISK (`SEC-005`)** | Host runs `AuthoritativeLudoSession` and non-cryptographic RNG (`UnityEngine.Random` / `System.Random`) in untrusted client memory. Safe ONLY while zero-economy constraint holds. |

---

## 3. Detailed Security Findings

### `SEC-001` [P1 — High] Missing RPC Flood / Rate Limiting & Unbounded Emoji DoS (`MP-010`)
- **Severity:** `P1 (High)`
- **Source Files & Methods:**
  - `Assets/Scripts/LudoVibe/Multiplayer/NetworkLudoAuthorityBehaviour.cs` — `SubmitWireServerRpc(string wireJson, RpcParams rpcParams)` (`L166–207`)
  - `Assets/Scripts/LudoVibe/Multiplayer/OnlineProtocolVersion.cs` — `ValidateAndDeserialize(...)` (`L180–278`)
  - `Assets/Scripts/LudoVibe/Gameplay/LudoBoardView.cs` — `ShowEmojiBubble(...)` & `EmojiBubbleRoutine(...)` (`L1354–1359`, `L1573–1605`)
- **Evidence:**
  - `SubmitWireServerRpc` accepts unlimited RPC calls per second from any connected `SenderClientId`.
  - Sending `OnlineWireKind.RequestSnapshot` in a tight loop forces the host to serialize the full `LudoMatchSnapshot` JSON and transmit `SendDirectWireClientRpc` every call (`L189–198`).
  - Sending `OnlineWireKind.EmojiReaction` in a tight loop broadcasts `BroadcastWireClientRpc` to all players (`L199–206`), and every receiving client runs `UiKit.CreatePanel("EmojiBubble", ...)` (`L1577`) with zero cooldown or bubble cap.
  - `OnlineProtocolVersion.ValidateAndDeserialize` has no `else if (msg.Kind == OnlineWireKind.EmojiReaction)` check, leaving `msg.EmojiIndex` completely unchecked.
- **Impact:** A single malicious or malfunctioning guest client can saturate Relay bandwidth, freeze the Host's main thread, and crash all connected clients' UI via unbounded GameObject spawning.
- **Reproduction Steps:**
  1. Connect a modified guest client to a private room.
  2. Call `authority.SendEmojiWire(matchId, color, 99999)` or `authority.RequestSnapshotWire(matchId)` 200 times/sec in `Update()`.
  3. Observe Host broadcasts all 200 emojis/sec to all players and spawns hundreds of overlapping UI panels with out-of-range sprite lookups.
- **Recommended Fix:**
  1. In `OnlineProtocolVersion.ValidateAndDeserialize`, validate `msg.EmojiIndex >= 0 && msg.EmojiIndex <= 4` (matching `_emojiButtons.Length == 5`).
  2. In `NetworkLudoAuthorityBehaviour`, maintain per-`SenderClientId` rate buckets: max `10` commands/sec, max `1` `RequestSnapshot` per `2s`, max `1` `EmojiReaction` per `1.5s`; disconnect `SenderClientId` on sustained violation (`> 30` dropped RPCs in 5s).
  3. In `LudoBoardView.ShowEmojiBubble`, clamp `emojiIndex` (`0..4`) and replace any existing active bubble on the same seat instead of stacking unbounded bubbles.

---

### `SEC-002` [P1 — High] Identity Spoofing Risk via Client-Supplied `playerId` in NGO `ConnectionData`
- **Severity:** `P1 (High)` (Mitigated in private rooms by secret room code + session membership, High if guest knows another member's `PlayerId`)
- **Source Files & Methods:**
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerBootstrap.cs` — `SetConnectionPayload(...)` (`L68–73`), `TryParseConnectionPayload(...)` (`L75–95`)
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerSessionService.cs` — `ValidateClientApproval(byte[] payload, ulong clientNetworkId)` (`L359–389`)
- **Evidence:**
  - Client constructs plaintext `ConnectionData = "1|{playerId}|{roomCode}"` (`L71`) without any cryptographic proof linking that NGO transport connection to the UGS JWT token of `playerId`.
  - Host `ValidateClientApproval` (`L364–387`) only checks whether the claimed `playerId` string is in `_session.HasPlayer(playerId)` (pre-match) or `_roster.Seats` (mid-match), and then overwrites `_playerToClient[playerId] = clientNetworkId` (`NetworkLudoAuthorityBehaviour.cs:69`) even if another connected `clientNetworkId` already owns that `playerId`!
- **Impact:** Inside a 3–4 player room, a malicious participant who reads another player's `PlayerId` from the public `OnlineLobbyRosterPayload` (broadcast to all room members!) can reconnect claiming the victim's `PlayerId`, hijacking `_playerToClient[victimPid]` and submitting rolls/moves on the victim's seat!
- **Reproduction Steps:**
  1. Join a 3-player room as Guest C; read Guest B's `PlayerId` from `OnlineLobbyRosterPayload.Seats`.
  2. Disconnect and reconnect NGO passing `"1|{guestB_PlayerId}|{roomCode}"` in `ConnectionData`.
  3. `ValidateClientApproval` sees `guestB_PlayerId` is seated (`L373`), calls `BindClientIdentity(guestC_NewClientId, guestB_PlayerId)`, and allows Guest C to command Guest B's seat!
- **Recommended Fix:**
  1. Reject `ValidateClientApproval` if the claimed `playerId` is **currently bound to an already connected `clientNetworkId`** (prevent active-session hijack).
  2. Do not broadcast raw `PlayerId` strings if avoidable, OR issue a host-generated per-seat cryptographic reconnect nonce (`Guid.NewGuid().ToString("N")`) sent strictly via `SendDirectWireClientRpc` to each client on initial connection and require that nonce inside reconnect `ConnectionData`.

---

### `SEC-003` [P2 — Medium] Failed Snapshot Validation Still Fires `OnAuthoritativeApplied` (`MP-011`)
- **Severity:** `P2 (Medium)`
- **Source Files & Methods:** `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` — `NetworkMatchManager.HandlePacket(AuthoritativePacket pkt)` (`L817–836`)
- **Evidence:**
  ```csharp
  if (pkt.Type == AuthoritativePacketType.SnapshotSync || pkt.Type == AuthoritativePacketType.MatchSettled)
  {
      if (pkt.Snapshot != null && OnlineProtocolVersion.ValidateSnapshotObject(...))
      { ... }
      OnAuthoritativeApplied?.Invoke(pkt); // <-- Fires even when Snapshot is null or INVALID!
      return;
  }
  ```
- **Impact:** If a malformed/tampered `MatchSettled` or `SnapshotSync` packet fails `ValidateSnapshotObject` (or arrives with `pkt.Snapshot == null` on a direct transport), `NetworkMatchManager` skips mutating `LocalMirror` **yet still invokes `OnAuthoritativeApplied`**, causing `OnlineMatchCoordinator` (`L198, L204`) and `LudoBoardView` (`L1400, L1410`) to navigate to the board or trigger Victory on unvalidated data!
- **Reproduction Steps:** Deliver a `MatchSettled` packet with `Snapshot = null` or invalid `DiceValue = 9` to `NetworkMatchManager`; `OnAuthoritativeApplied` fires and `LudoBoardView` enqueues `MatchSettled` → opens Victory modal.
- **Recommended Fix:** Return immediately inside an `else` branch (logging a warning / requesting snapshot) when `pkt.Snapshot == null || !ValidateSnapshotObject(...)`, never firing `OnAuthoritativeApplied`.

---

### `SEC-004` [P2 — Medium] `OnlineLobbyRosterPayload` Lacks Structural Bounds Validation After Deserialization
- **Severity:** `P2 (Medium)`
- **Source Files & Methods:**
  - `Assets/Scripts/LudoVibe/Multiplayer/OnlineProtocolVersion.cs` — `ValidateAndDeserialize(...)` (`L267–274`)
  - `Assets/Scripts/LudoVibe/Multiplayer/NetworkLudoAuthorityBehaviour.cs` — `ProcessInboundClientWire(...)` (`L236–251`)
- **Evidence:** `ValidateAndDeserialize` verifies `RosterJson` is `<= 8192` bytes, but `ProcessInboundClientWire` deserializes `OnlineLobbyRosterPayload` without verifying `roster.Seats != null`, `roster.Seats.Count <= 4`, `DisplayName` length caps, or valid `PlayerColor` enums inside `Seats`.
- **Impact:** A malicious host could inject oversized `DisplayName` strings or rich-text TMP tags (e.g., `<size=500>`) into `OnlineRoomOverlay` / `LudoBoardView` seat name labels!
- **Reproduction Steps:** Set `PlayerProperty("name")` to `"<size=999>SPAM</size>"` before joining a room; `MultiplayerSessionService.BuildPlayerProps` passes it unsanitized into `OnlineRoomOverlay` and `LudoBoardView` TMP labels where TMP rich text is enabled by default!
- **Recommended Fix:** Sanitize player display names on host & client (strip `<` / `>` TMP tags, trim, max `16` chars — matching `GameStateManager.SetProfile`) and validate `Seats.Count <= 4` before invoking `OnClientRosterReceived`.

---

### `SEC-005` [Architectural Boundary — Accepted for v1 Zero-Economy Only] Untrusted Host & Non-CSPRNG Dice
- **Severity:** `P0 (if economy/ranked ever enabled)` / `Accepted (v1 Zero-Economy Friendly Only)`
- **Source Files & Methods:**
  - `Assets/Scripts/LudoVibe/Gameplay/LudoEngine.cs` — `RollDice(int? forcedValue)` (`L620–629`)
  - `Assets/Scripts/LudoVibe/Multiplayer/MultiplayerArchitecture.cs` — `AuthoritativeLudoSession` (`L77–519`)
- **Evidence:** `LudoEngine.RollDice` uses `UnityEngine.Random.Range(1, 7)` (or `System.Random`) inside the Host's client process.
- **Impact:** A technical Host can cheat in private matches against friends; **completely unsuitable for coin wagers, IAP-backed economies, or public ranked matchmaking.**
- **Recommended Fix:** Keep zero-economy enforcement permanently gated in v1 (`IsPractice = true`, `PotPrize = 0`, verified in `Phase8OnlineSecurityAndSyncTests`); for v2 competitive play, host `AuthoritativeLudoSession` on dedicated server instances using `System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, 7)`.
