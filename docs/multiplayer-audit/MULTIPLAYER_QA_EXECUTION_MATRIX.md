# Ludo Vibe — Official Physical Multiplayer QA Execution Matrix

> **QA Scope & Integrity Notice:**
> - **Executed Count:** **`0 / 15` scenarios executed** (`0` physical Android devices tested as of `2026-12-18`).
> - **Current Status:** **`BLOCKED`** — Do **NOT** begin full physical sign-off until P0 bugs `MP-001` through `MP-006` and P1 bug `MP-008` in [MULTIPLAYER_KNOWN_ISSUES.md](MULTIPLAYER_KNOWN_ISSUES.md) are fixed, Unity Dashboard Relay provisioning (`KI-001`) is confirmed, and automated regression tests pass on the latest commit.
> - **Product Scope Boundary:** Ludo Vibe's host-authoritative NGO + Unity Relay architecture is designed **exclusively for private, zero-economy friendly rooms** (`IsPractice = true`, `0` coins, `0` offline stats). Passing all 15 scenarios in this matrix proves **real-device reliability for private friendly play only** — it does **NOT** certify tamper-proof competitive or real-value multiplayer (which requires dedicated servers).

---

## 1. Execution Status Taxonomy

Every test row MUST use one of these five strict statuses:

| Status | Definition |
| :--- | :--- |
| **`NOT EXECUTED`** | No physical test run has been performed yet (prerequisites met, awaiting tester run). |
| **`BLOCKED`** | A verified P0/P1 code defect, unverified Relay dashboard dependency, or missing hardware prevents valid execution. |
| **`PASS`** | Executed on physical devices over live Unity Relay with **100%** of acceptance criteria satisfied and full evidence archived. |
| **`FAIL`** | Executed and one or more acceptance criteria failed (must link Defect ID + logs). |
| **`INCONCLUSIVE`** | Executed, but logs, timestamps, network controls, or observations were insufficient to prove pass/fail — must be re-run. |

---

## 2. Pre-Execution Prerequisites & Technical Configuration Notes

| Requirement | Verification Specification | Verified? |
| :--- | :--- | :---: |
| **P0/P1 Code Blockers Fixed** | `MP-001` (heartbeat/Ping), `MP-002` (seat ownership & start order), `MP-003` (bot turn pacing), `MP-004` (FIFO/win token visual), `MP-005` (`m_InScenePlaced: 0`), `MP-006` (`ConnectionApproval` race & pre-connect RPC), `MP-008` (guest reconnect authority re-bind) patched + regression-tested | `[ ]` Blocked |
| **Unity Dashboard Services** | Project `4514b9a4-4332-42e9-aa89-a49cca43449c`: Authentication, Multiplayer Services, and Relay active with zero `[ServicesCore]` link warnings | `[ ]` Pending |
| **Automated Regression Suite** | Full EditMode (`215+`) and PlayMode (`30+`, including new 2-peer NGO & heartbeat regression tests) passed on the exact tested Git commit | `[ ]` Pending |
| **Matched Release Builds** | Android Release APK/AAB (`LudoVibe-release.apk` / `.aab`) and Windows x64 Release (`LudoVibe.exe`) compiled from the **same Git commit**, with SHA-256 hashes recorded | `[ ]` Pending |
| **Physical Hardware** | 2–4 physical Android devices (at least 1 low-end Android 9–11 + 1 modern Android 13–15) + 1 Windows 10/11 x64 PC | `[ ]` Pending |
| **Independent Networks** | At least 2 distinct networks (e.g., ISP Wi-Fi + Carrier 4G/5G cellular); no LAN-only passes | `[ ]` Pending |
| **Network Conditioning & Logs** | Clumsy (Windows) / router netem / Android network conditioner for `200–400ms` RTT & `5–10%` loss; `adb logcat -s Unity` + Windows `Player.log` captured for every run | `[ ]` Pending |

> **Verified Codebase Timing & Transport Notes (Inspected from Source):**
> - **RPC Delivery Mode (`NetworkLudoAuthorityBehaviour.cs:166, 209, 215`):** `SubmitWireServerRpc`, `BroadcastWireClientRpc`, and `SendDirectWireClientRpc` omit an explicit `Delivery` argument and therefore inherit NGO `2.14.0` default **`RpcDelivery.Reliable`** over `UnityTransport` (`MultiplayerBootstrap.cs:31`, default UTP timeout parameters — not customized in code). Under `5–10%` UDP packet loss, UTP retransmits packets reliably (adding jitter/head-of-line delay) rather than silently dropping single RPCs; `NetworkMatchManager`'s sequence-gap `SnapshotSync` recovery (`MultiplayerArchitecture.cs:846`) triggers only if a transport drop/reconnect or out-of-band packet skips a sequence number or `StateVersion` diverges.
> - **Grace Timer Reference Point (`AuthoritativeLudoSession.TickServer`):** The `30s` bot-takeover grace window (`DisconnectGraceSeconds = 30f`) starts at **Host's authoritative `OnServerNgoClientDisconnected` timestamp** (`HandlePlayerDisconnect`), **NOT** the exact second a guest phone switches off Wi-Fi/radio (UTP's own transport disconnect detection adds several seconds before the Host observes the disconnect).

---

## 3. Recommended Phased Execution Order

Do **not** execute all 15 scenarios in a single unsequenced pass. Follow this strict 8-step gate sequence:

1. **Code Gate:** Fix `MP-001`–`MP-006` and `MP-008` (see [MULTIPLAYER_KNOWN_ISSUES.md](MULTIPLAYER_KNOWN_ISSUES.md)).
2. **Cloud Gate:** Verify Unity Dashboard Authentication, Multiplayer Services, and Relay provisioning (`4514b9a4-4332-42e9-aa89-a49cca43449c`).
3. **Automation Gate:** Re-run full automated EditMode + PlayMode suites (including new P0/P1 regression tests) on the candidate commit.
4. **Core Connectivity Smoke:** Execute **`QA-MP-01`** (Android ↔ Android) and **`QA-MP-02`** (Android Host → Windows Guest) first. Stop immediately if core Relay play fails.
5. **Network Recovery & Host Failure Gate:** Execute **`QA-MP-05`**, **`QA-MP-06`**, **`QA-MP-07`**, **`QA-MP-08`**, and **`QA-MP-09`**.
6. **Scaling, Room Lifecycle & Edge Cases:** Execute **`QA-MP-03`**, **`QA-MP-04`**, **`QA-MP-10`**, **`QA-MP-11`**, and **`QA-MP-12`**.
7. **Extended Stability & Stress Gate:** Execute **`QA-MP-13`** (3× repeated reconnect), **`QA-MP-14`** (simultaneous dual-guest disconnect), and **`QA-MP-15`** (30-min 4P soak).
8. **Sign-Off Gate:** Promote verdict to `PHYSICAL CROSS-DEVICE VERIFIED` **only** when `15 / 15` scenarios record **`PASS`** with complete archived evidence from Section 5.

---

## 4. Executable Physical Cross-Network QA Matrix (15 Mandatory Scenarios)

### Core Cross-Device & Scaling Scenarios (`QA-MP-01` – `QA-MP-04`)

| QA ID | Scenario | Topology | Exact Executable Procedure | Acceptance Criteria | Status |
| :---: | :--- | :--- | :--- | :--- | :---: |
| **`QA-MP-01`** | **Android ↔ Android (2P Complete Match)** | Phone A (Wi-Fi, Host) + Phone B (4G/5G, Guest) | 1. Record starting Coins, Wins, Matches on both phones. 2. Phone A creates `2 PLAYERS` private room and shares code. 3. Phone B joins via code; both tap `READY`; Phone A taps `START MATCH`. 4. Play to completion (`4` finished tokens), including >=1 capture, >=1 safe star landing, and >=1 emoji each. | 1. Both transition to `Screen_Ludo` cleanly (`<= 5s`). 2. Identical dice, hops, captures, safe squares, emojis, final `StateVersion`, and Victory `"FRIENDLY"` rankings on both devices. 3. Coins, Wins, and Matches remain **unchanged** on both devices. 4. **Zero unhandled exceptions, zero NGO/UGS networking failures, zero state corruption, and zero unexplained errors in `adb logcat`** (benign Unity/OS warnings triaged and noted). | **`BLOCKED`** *(Not Executed; `MP-001`..`006`)* |
| **`QA-MP-02`** | **Android → Windows Cross-Play (Android Host)** | Phone A (4G/5G, Host) + Windows PC (Wi-Fi/Ethernet, Guest) | 1. Phone A creates 2P room; Windows PC joins via room code. 2. Both Ready → Phone A starts. 3. Play 10+ turns (captures, 6-streaks, emojis) to full Victory completion. | 1. Clean Relay NAT traversal across carrier CGNAT ↔ desktop NAT. 2. Zero input locks, zero visual/logical desync, identical final rankings, zero economy/stat change. 3. Clean return to Lobby & subsequent offline match still works. | **`BLOCKED`** *(Not Executed; `MP-001`..`006`)* |
| **`QA-MP-03`** | **Windows → Android Cross-Play (Windows Host)** | Windows PC (Wi-Fi/Ethernet, Host) + Phone A & Phone B (4G/5G, Guests) | 1. Windows PC creates 3P room; both Android phones join via code. 2. All 3 tap Ready → Windows PC starts. 3. Play complete 3P match to finish. | 1. All 3 seats (`Red`, `Green`, `Yellow`) render accurate names, colors, turns, and completion % on all 3 devices. 2. Identical 1st/2nd/3rd Victory podium across all devices. 3. Zero wallet/stat mutations. | **`BLOCKED`** *(Not Executed; `MP-001`..`006`)* |
| **`QA-MP-04`** | **Full 2P, 3P & 4P Scaling + Partial Room Start** | 4 devices (mixed Android + Windows) on >=2 networks | 1. Complete one `2P` match (`Red`, `Yellow`). 2. Complete one `3P` match (`Red`, `Green`, `Yellow`). 3. Complete one `4P` match (`Red`, `Green`, `Yellow`, `Blue`). 4. Create a `4P` room with only 2 humans, both Ready, start and verify seat colors & human-only roster. | 1. Strict human-only seating (zero AI fill in lobby); zero duplicate Yellow indicators (`MP-009`). 2. Clockwise turn rotation matches seat count. 3. Winning token visually lands inside center finish triangle (`56`) and winner reaches `100%` before Victory modal opens (`MP-004`). | **`BLOCKED`** *(Not Executed; `MP-002`, `004`, `009`)* |

### Network Recovery, Latency, Loss & Host Failure Scenarios (`QA-MP-05` – `QA-MP-09`)

| QA ID | Scenario | Topology | Exact Executable Procedure | Acceptance Criteria | Status |
| :---: | :--- | :--- | :--- | :--- | :---: |
| **`QA-MP-05`** | **Wi-Fi ↔ Mobile Data Handoff** | Phone A (Host, Wi-Fi) + Phone B (Guest, Wi-Fi + 4G/5G SIM) | 1. Start 2P match on Wi-Fi; play 3 turns. 2. Record `T_guest_switch` and switch Wi-Fi OFF on Phone B (forcing 4G/5G) during Host's turn; record Host's `T_host_detect` if Host logs disconnect. 3. Wait for recovery; play 3 turns. 4. Switch Wi-Fi ON during Phone B's turn and verify recovery again. | 1. Phone B displays non-blocking `RECONNECTING` banner and locks inputs. 2. Using **Host's authoritative `T_host_detect` timestamp** as `t=0`, if Phone B reconnects before `T_host_detect + 30s`, it retains human control (zero bot takeover), re-binds authority (`MP-008`), applies `SnapshotSync`, and matches Host's `StateVersion` & token positions 100%. | **`BLOCKED`** *(Not Executed; `MP-001`, `006`, `008`)* |
| **`QA-MP-06`** | **High Latency (`200–400 ms` RTT) & Turn-Timeout vs. Heartbeat Independence** | Windows Host (Clumsy `300 ms` RTT) + Android Guest (4G) | 1. Apply `200–400 ms` symmetric RTT. 2. **Heartbeat Independence Check:** On own turn, wait `10s` (well inside `15s` turn timer) without clicking, then roll and move. 3. **Turn-Timeout & Late-Command Check:** Wait until Host's `15s` turn timer expires (`T_timeout`), and simultaneously tap Dice/Token right around expiration (`~14.8–15.1s`) so a late command arrives at Host after auto-play incremented `StateVersion`. 4. Play 10+ additional turns. | 1. Idle `10s` produces **zero** false heartbeat disconnect (`MP-001` fixed: heartbeats keep `InMatch` healthy independently of turn timer). 2. At `15s`, Host executes exactly 1 authoritative auto-action while connection stays `InMatch`. 3. Any late client command arriving post-timeout is rejected cleanly via stale `ExpectedStateVersion` (`CommandRejected`) with zero double-moves or state drift. | **`BLOCKED`** *(Not Executed; `MP-001`, `012`)* |
| **`QA-MP-07`** | **Packet Loss (`5–10%`) & Verified Delivery / Snapshot Recovery** | Windows Host (Clumsy `8%` UDP drop) + Android Guest | 1. Audit & confirm active NGO `[Rpc]` delivery (`RpcDelivery.Reliable` on `SubmitWireServerRpc`, `BroadcastWireClientRpc`, `SendDirectWireClientRpc`) and `UnityTransport` config. 2. Apply `5–10%` UDP drop rate and play 15+ turns with captures, 6-streaks, and emojis. 3. Trigger a forced transport hiccup (`100%` drop for `4s`, then restore) to verify post-gap `SnapshotSync` / `StateVersion` reconciliation. | 1. Reliable NGO RPCs recover across `5–10%` loss via UTP retransmission without dropping state or corrupting turn order. 2. On forced burst loss / reconnect, any sequence gap or `StateVersion` mismatch triggers `RequestSnapshot -> SnapshotSync` (`SnapshotResyncCount++`), restoring bit-identical `LocalMirror` and zero stuck `_onlineQueueBusy`. | **`BLOCKED`** *(Not Executed; `MP-001`, `008`, `011`)* |
| **`QA-MP-08`** | **Guest Disconnect → 30s Authoritative Bot Takeover → Reclaim** | Phone A (Host) + Phone B (Guest) | 1. Start match, play 2 turns. 2. Enable Airplane Mode on Phone B (`T_guest_drop`). 3. Log Host `OnServerNgoClientDisconnected` (`T_host_detect` = grace `t=0`). 4. Verify Host state at `T_host_detect + 15s` and `T_host_detect + 31s` (`T_takeover`). 5. Let bot take 2 turns. 6. Disable Airplane Mode on Phone B after takeover, return to app, log `T_reclaim` and `T_snapshot`. | 1. **All 5 timestamps recorded separately:** `T_guest_drop`, `T_host_detect`, `T_takeover`, `T_reclaim`, `T_snapshot`. 2. Seat stays human until `T_takeover >= T_host_detect + 30s`. 3. At `T_takeover`, `SeatControlChanged(ReplacedByBot=true)` shows `[BOT]` and bot executes **paced** turns (`MP-003` — never 60 turns/sec). 4. At `T_reclaim`, guest re-binds (`MP-008`), removes `[BOT]`, applies `SnapshotSync` at `T_snapshot`, and resumes human turns cleanly. | **`BLOCKED`** *(Not Executed; `MP-003`, `006`, `008`)* |
| **`QA-MP-09`** | **Host Disconnect (Graceful Leave vs. Force-Kill Crash vs. Pre-Start Leave)** | Phone A (Host) + Phone B & Phone C (Guests) | **Sub-test A (Graceful):** Host opens Settings → `LEAVE ONLINE MATCH`. **Sub-test B (Force-Kill Crash):** Swipe-kill Host app mid-match (**Host cannot send `MatchAborted`**). **Sub-test C (Pre-Start):** Host creates room, B joins, Host leaves before start. | 1. **Sub-test A:** Guests receive `MatchAborted`, enter `OnlineMatchState.Aborted`, show Safe Abort Modal. 2. **Sub-test B:** Without any Host packet, Guests detect transport/session loss locally (`OnClientDisconnectCallback` / `SessionDeleted` / `SessionHostChanged` / `ConnectionRecoveryManager -> Abandoned`), enter Safe Abort Modal within bounded timeout, **never** open fake Victory, and keep Coins/Wins/Matches unchanged. 3. **Sub-test C:** Guest lobby closes cleanly to Home (`MP-007`). 4. Android Back key on Abort Modal does not open Pause Settings (`MP-007`). | **`BLOCKED`** *(Not Executed; `MP-007`, `008`)* |

### Room Lifecycle, Input Concurrency & Animation Interruption (`QA-MP-10` – `QA-MP-12`)

| QA ID | Scenario | Topology | Exact Executable Procedure | Acceptance Criteria | Status |
| :---: | :--- | :--- | :--- | :--- | :---: |
| **`QA-MP-10`** | **Room Lifecycle Edge Cases (Invalid / Full / Locked / Observed Expiry)** | Phone A (Host), Phone B (Guest 1), Phone C (Guest 2) | 1. Join bogus code `"ZZZZZZ"` → expect `InvalidCode`. 2. Create `2P` room on A, join on B, attempt join on C → expect `RoomFull`. 3. Start match on A+B (`IsLocked = true`), attempt join on C → expect `RoomClosed`. 4. Create room on A, leave idle (or suspend Host) under actual UGS MPS configuration and **record observed session expiry elapsed time** without assuming a fixed TTL; attempt join on B after expiry. 5. Confirm Host cannot start with `< 2` players or any unready player. | 1. Every rejected join shows accurate inline error (`InvalidCode`, `RoomFull`, `RoomClosed`) without crashing or leaking `NetworkManager`. 2. Observed UGS expiry duration is logged in evidence. 3. Player can immediately create or join a fresh valid room after every failure case. | **`BLOCKED`** *(Not Executed; `MP-005`, `006`, `007`)* |
| **`QA-MP-11`** | **Rapid Input, Double-Taps & Out-of-Turn Taps** | Phone A (Host) + Phone B (Guest) over `>= 200ms` RTT | 1. Rapidly triple-tap `CREATE ROOM`, `JOIN ROOM`, `TAP READY`, and `START MATCH`. 2. Spam Dice 5× rapidly on own turn. 3. Spam an eligible token 5× rapidly during `PickToken`. 4. Spam Dice and opponent tokens during opponent's turn and mid-animation. | 1. Zero overlapping session creations or `NetworkManager` races (`MP-007`). 2. Exactly 1 roll and 1 move execute per turn; pending-ACK lock prevents duplicate-RPC error toast spam (`MP-013`). 3. Out-of-turn / opponent taps produce zero server state mutation. | **`BLOCKED`** *(Not Executed; `MP-007`, `013`)* |
| **`QA-MP-12`** | **Repeatable Network Interruption During Dice & Token Animations** | Phone A (Host) + Phone B (Guest, `adb`-connected or dev build) | Use either the **dev diagnostic `"Simulate Drop Now"` hook** (preferred repeatable trigger) OR scripted `adb shell svc wifi disable` with timestamped screen recording: 1. Trigger guest disconnect while dice tumble (`0.78s` `AnimateDiceShuffle`) is actively running; reconnect after `5s`. 2. Trigger guest disconnect during a 5–6-step token hop (`~1.0s`) and during a capture fly-back (`0.46s`); reconnect after `5s`. | 1. Recording / dev logs confirm disconnect occurred strictly mid-animation. 2. Post-reconnect `SnapshotSync` invokes `ForceReconstructVisuals()`, clears `_onlineQueue`, resets dice/token transforms, and leaves `_isAnimating == false`, `_diceTumbling == false`, `_onlineQueueBusy == false`. 3. Match continues smoothly to completion. | **`BLOCKED`** *(Not Executed; `MP-004`, `008`)* |

### Extended Recovery, Multi-Guest & Stability Soak Scenarios (`QA-MP-13` – `QA-MP-15`)

| QA ID | Scenario | Topology | Exact Executable Procedure | Acceptance Criteria | Status |
| :---: | :--- | :--- | :--- | :--- | :---: |
| **`QA-MP-13`** | **Repeated 3× Reconnect & Recovery (Single Match)** | Phone A (Host, Wi-Fi) + Phone B (Guest, Wi-Fi/4G) | 1. Start a 2P/3P match and record Guest B's initial `PlayerId` and `AssignedSeatColor`. 2. Disconnect and reconnect Guest B **3 separate times** during the same match: Disconnect #1 during **Guest B's own turn**, Disconnect #2 during **Host's turn**, Disconnect #3 during **PickToken** (attempting to tap a stale token right as disconnect hits). 3. Complete the match after Reconnect #3. | 1. Across all 3 recoveries, Guest B retains the **exact same `PlayerId` and `AssignedSeatColor`** (never reassigned or duplicated). 2. Pre-disconnect stale commands cannot execute after recovery (`CommandRejected` / ignored). 3. Zero listener leaks (no duplicate packet playback or double animations after 3× re-bind). 4. Match finishes with identical `StateVersion` and rankings. | **`BLOCKED`** *(Not Executed; `MP-001`, `006`, `008`)* |
| **`QA-MP-14`** | **Simultaneous Multi-Guest Disconnection** | Phone A (Host) + Phone B (Guest 1) + Phone C (Guest 2) | 1. Start a 3P match (`Red` Host, `Green` B, `Yellow` C); play 3 turns. 2. Enable Airplane Mode on **both Phone B and Phone C simultaneously**. 3. Hold for `35s` so Host transitions both guests through `30s` grace into bot takeover while Host continues playing. 4. Disable Airplane Mode on Phone B first, verify recovery, then disable Airplane Mode on Phone C (and repeat once with both reconnecting simultaneously). | 1. Host remains 100% stable with zero exceptions, zero crashes, and paced bot turns (`MP-003`). 2. Phone B reclaims strictly `Green` and Phone C reclaims strictly `Yellow` — neither guest's reconnect overwrites the other's seat binding, roster entry, or `LocalMirror` ownership (`SEC-002` / `MP-008`). 3. All 3 devices converge on identical `StateVersion` and complete the match. | **`BLOCKED`** *(Not Executed; `MP-003`, `006`, `008`)* |
| **`QA-MP-15`** | **Long-Duration 30-Minute 4P Stability Soak** | 4 physical devices (mixed Android + Windows) on >=2 networks | 1. Run a continuous 4P match (or back-to-back 4P matches in the same app session without restart) keeping all 4 devices connected for **`>= 30 minutes`**. 2. Exercise full mechanics: repeated rolls, captures, consecutive sixes (including 3-six forfeiture), safe stars, token finishes, emojis, and turn handoffs. 3. Capture `adb shell dumpsys meminfo <pkg>` at `t=0m`, `t=15m`, and `t=30m`, plus final `StateVersion` and `LastAppliedSequence` across all 4 clients. | 1. Zero memory-related freezes, OOM kills, or runaway PSS growth (`delta < 40 MB` between `t=15m` and `t=30m`). 2. `_onlineQueue.Count` stays bounded (drains cleanly to `0` after every turn). 3. Zero duplicate commands, zero `StateVersion` or token-position divergence across all 4 devices, and zero unhandled exceptions across 30+ minutes. | **`BLOCKED`** *(Not Executed; `MP-001`..`006`)* |

---

## 5. Mandatory Evidence Capture Standard & Sign-Off Log

Every executed test run MUST archive all **8 mandatory evidence categories** before a `PASS` status may be recorded:

| Evidence Category | Required Fields to Record |
| :--- | :--- |
| **1. Build Identity** | Git commit SHA, exact Android APK/AAB & Windows EXE SHA-256 hash, Unity version (`6000.6.11f1`), Release vs. Dev flag |
| **2. Device Identity** | Exact device model(s), Android OS version / Windows build, RAM tier, Tester ID |
| **3. Network** | ISP / mobile carrier name(s), Wi-Fi vs. 4G/5G topology, Clumsy/netem RTT & packet-loss settings |
| **4. Match Identity** | UGS `SessionId`, Room Code, `MatchId`, Relay Region / Allocation ID |
| **5. State Consistency** | Final `StateVersion`, `LastAppliedSequence`, sample `CommandId`s, each player's `PlayerId` & `AssignedSeatColor`, before/after Coins & Wins/Matches |
| **6. Timing** | Timestamps (`UTC ISO-8601` or monotonic logcat ms): `T_join`, `T_start`, `T_guest_drop`, `T_host_detect`, `T_takeover`, `T_reclaim`, `T_snapshot`, `T_finish` |
| **7. Result** | Strictly one of `NOT EXECUTED` / `BLOCKED` / `PASS` / `FAIL` / `INCONCLUSIVE` + attached screen recording / screenshots |
| **8. Defects** | Linked Issue ID (`MP-xxx` / new ID), reproduction steps, and exact `adb logcat` / `Player.log` filename & line numbers |

### Official Execution Sign-Off Table

| Run Date | Commit & Binary Hashes | Devices & Tester | Network Topology | Match / Session IDs | State & Timing Summary | Result (`Pass / 15`) | Linked Defects / Logs | Verdict Upgrade Eligible? |
| :--- | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :---: |
| *Not yet run* | *Blocked pending P0/P1 fixes* | *0 physical Android devices* | *Pending* | *Pending* | *Pending* | **`BLOCKED` (`0 / 15`)** | `MP-001`–`MP-006`, `MP-008`, `KI-001` | **NO** |
