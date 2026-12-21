# Ludo Vibe — Complete Technical & Production Documentation

> **Master Single-File Reference** for product design, gameplay rules, virtual economy, UI/UX, Unity architecture, core subsystems, online multiplayer, art/audio pipelines, security threat modeling, cloud operations, performance engineering, device compatibility, production monetization, analytics, Google Play release, and disaster recovery for **Ludo Vibe**.

---

## Document Governance & Status Taxonomy

To prevent engineers, QA, or stakeholders from mistaking a **planned production architecture** or **unexecuted QA target** for **already shipped code**, every feature, subsystem, and release gate in this document uses one of six controlled status tags:

| Status Tag | Meaning |
| :--- | :--- |
| `IMPLEMENTED` | Code or configuration exists in the repository, but has not yet been independently verified end-to-end. |
| `TESTED` | Implemented and verified by automated EditMode/PlayMode tests or local builds (linked to commit & execution date). |
| `PENDING QA` | Implemented and locally verified, but requires real physical device, cross-network, profiling, or dashboard verification. |
| `BLOCKED` | Cannot advance to store release until an external dependency, configuration, or P0 defect is resolved. |
| `PLANNED` | Target production specification or roadmap item **not yet implemented** in the repository. |
| `DEPRECATED` | Legacy pattern retained only for backward compatibility and scheduled for removal. |

- **Document Version:** `2.2` (Expanded 18-Section Production Reference — **LUDORA** Brand & Phase 11 Synchronized)
- **Last Codebase Audit Date:** `2026-12-18` (Working Tree atop `d297d8a`)
- **Last Full Automated Test Execution:** `2026-12-18` (Unity `6000.6.11f1` — `283/283` passed locally: `240` EditMode + `43` PlayMode, `0` failed; CI automation is `PLANNED`)
- **Overall Production Release Verdict:** **`CONDITIONAL PASS` (Internal / Closed Beta Ready Today; Public Store Launch Pending Physical QA)** — core engineering, **LUDORA** full public rebrand (`com.emperorsmartsolutions.ludora`), Unity Cloud Relay/Auth/Cloud Diagnostics (`8946862a-0fd6-4685-a1f7-f493817af275`), Google Sign-In + Guest auth, upload keystore, Target API 36, 60 FPS lock, Safe-Area fitter, ASTC + SpriteAtlas V2, R8, tapjacking defense, Free-Only v1 UI gating, Play Store `512×512` Icon & `1024×500` Feature Graphic, static legal site (`docs/legal-site/`), and signed `LUDORA-Release.aab` (`46.93 MB`) are complete and verified (`283/283` tests), while **physical cross-device Relay + Google Sign-In QA (`0/15`), HTTPS legal site hosting, keystore backup, and Play Store Closed Track** remain open launch gates.

---

## Table of Contents

1. [Executive Summary & Project Identity](#1-executive-summary--project-identity)
2. [Product & Game Design Specification (GDD)](#2-product--game-design-specification-gdd)
3. [UI/UX Architecture & Design System](#3-uiux-architecture--design-system)
4. [Unity System Architecture](#4-unity-system-architecture)
5. [Core Engineering Subsystems](#5-core-engineering-subsystems)
6. [Online Multiplayer Architecture](#6-online-multiplayer-architecture)
7. [Art, Animation & Audio Pipeline](#7-art-animation--audio-pipeline)
8. [Development Environment & Build Configuration](#8-development-environment--build-configuration)
9. [Testing & Quality Assurance](#9-testing--quality-assurance)
10. [Current Status, Feature Governance Matrix & Development Roadmap](#10-current-status-feature-governance-matrix--development-roadmap)
11. [Security & Anti-Cheat (Threat Model)](#11-security--anti-cheat-threat-model)
12. [Cloud Services & Backend Integration](#12-cloud-services--backend-integration)
13. [Performance & Optimization](#13-performance--optimization)
14. [Device Compatibility](#14-device-compatibility)
15. [Monetization & Payment Integration (Production Wallet Security)](#15-monetization--payment-integration-production-wallet-security)
16. [Analytics & Monitoring](#16-analytics--monitoring)
17. [Release & Deployment (Google Play & Windows)](#17-release--deployment-google-play--windows)
18. [Maintenance, Recovery, ADRs, QA Matrix & Operations](#18-maintenance-recovery-adrs-qa-matrix--operations)

---

## 1. Executive Summary & Project Identity

**Ludo Vibe** is a portrait-first casual board game built in **Unity 6** combining **Classic Ludo** (vs. Computer, Local Pass & Play, Free Practice, and Private Online Friendly Rooms) with **Snake & Ladder**, wrapped in a glossy 3D mobile-game UI, offline virtual coin economy, cosmetic progression (18 token skins, 5 dice skins, 3 arena themes), LiveOps events, UGS Cloud Save conflict merging, procedural PCM music/SFX, and a host-authoritative online friendly multiplayer architecture.

| Attribute | Current Verified Value | Production Readiness Status |
| :--- | :--- | :--- |
| **Product Name** | **`LUDORA`** (internal Unity repo/namespace: `LudoVibe`) | `TESTED` |
| **Company Name** | `Emperor Smart Solutions` | `TESTED` |
| **Unity Editor Version** | `6000.6.11f1` (`34837772f4f8`) | `TESTED` |
| **Render Pipeline** | Universal Render Pipeline (URP) 2D `17.6.0` | `TESTED` |
| **Input System** | New Unity Input System `1.20.1` (`activeInputHandler: 1`) | `TESTED` |
| **Primary Build Scene** | `Assets/Scenes/Main.unity` (sole scene in `EditorBuildSettings`, `0` diff) | `TESTED` |
| **Reference Resolution** | `1080 × 1920` portrait viewport + runtime `SafeAreaViewportFitter` (notch/gesture-bar safe) | `TESTED` |
| **Target Platforms** | Android (IL2CPP, Min SDK `26`, Explicit Target SDK `36`, ARM64, R8 Release, Tapjacking ON) & Windows x64 Standalone | `PENDING QA` |
| **Application Identifier** | **`com.emperorsmartsolutions.ludora`** (Android & Standalone) | `TESTED` |
| **Bundle Version / Code** | `bundleVersion: 1.0` / `AndroidBundleVersionCode: 1` | `IMPLEMENTED` (Increment policy defined in [Section 17](#17-release--deployment-google-play--windows)) |
| **UGS Cloud Project ID** | `8946862a-0fd6-4685-a1f7-f493817af275` (`emperorsmartsolutions`, env `production`: `35ee706b-4957-4249-adf3-9757e928370a`) | `TESTED` (Dashboard Auth, Google IdP, Cloud Save, Relay, Sessions & Cloud Diagnostics verified) |
| **Authentication & Sign-In** | Guest (Anonymous) + Real Google Sign-In (Desktop PKCE + Android Credential Manager `GoogleSignInBridge.java`; GCP Branding = `LUDORA`, Upload + Debug Android OAuth clients for `com.emperorsmartsolutions.ludora` in `Testing`), Guest→Google Link & Delete Account | `PENDING QA` (`8/8` unit tests + R8 DEX verified; physical Android QA pending) |
| **Networking Stack** | NGO `2.14.0`, UGS Multiplayer Services `2.4.1` (Sessions + Relay), UTP `6.6.0` (Phase 9 `MP-001`–`MP-017` resolved) | `PENDING QA` (Two-peer NGO + loopback passed; live cross-device Relay `0/15` executed) |
| **Monetization (v1 Free Play)** | **Free-Only v1 Release Edition** (`UnavailableAdService` / `UnavailableIapService` active; all ad/IAP UI and `"BANNER AD SPACE"` hidden in Release) | `TESTED` (`FreeOnlyV1Mode` PlayMode + Release DLL strip verified) |
| **Automated Test Suite** | `283` tests (`240` EditMode + `43` PlayMode) — passed `2026-12-18` (`0` failed) | `TESTED` (CI automation `PLANNED`) |
| **Release Verdict** | **CONDITIONAL PASS** (signed `LUDORA-Release.aab` `46.93 MB` ready for Play Internal Testing; physical cross-device Relay + Google Sign-In QA & HTTPS legal hosting open) | `PENDING QA` for public Play Store launch |

### Core Architectural Strengths
- **Pure C# Deterministic Game Engines (`TESTED`):** `LudoEngine` and `SnakeLadderEngine` are decoupled from `MonoBehaviour` and animation coroutines. Every turn commits logical state atomically before UI animation plays.
- **Zero-Edit Baked Scene + Runtime Online Overlay (`TESTED`):** All 5 screens, 13 modals, and `221` art assets are pre-baked into `Assets/Scenes/Main.unity` for WYSIWYG Edit Mode editing, while `OnlineRoomOverlay` and `MultiplayerBootstrap` attach dynamically at runtime without mutating `Main.unity`.
- **Application-Level Economy Escrow & Crash Recovery (`TESTED`):** Local paid matches use an idempotent escrow lifecycle (`PendingEntry -> Active -> Settled/Refunded/Abandoned`) and startup snapshot validation to prevent accidental double-charges, free rematches, or crash losses. *(Note: These protect against application-level bugs/duplication, not rooted-device `PlayerPrefs` tampering — see [Section 11](#11-security--anti-cheat-threat-model) and [Section 15](#15-monetization--payment-integration-production-wallet-security)).*
- **Host-Authoritative Friendly Online Ludo (`PENDING QA`):** Host and guest clients execute the identical NGO RPC packet pipeline with wire schema v1 validation, `ForcedDiceValue` stripping, and 30s disconnect bot takeover. *(Note: Host-authoritative NGO is not a trusted dedicated server — see [Section 6.1](#61-scope--architectural-invariants-pending-qa) and [Section 11](#11-security--anti-cheat-threat-model)).*

---

## 2. Product & Game Design Specification (GDD)

### 2.1 Game Modes Matrix

| Mode | Board | Players | Opponents | Economy / Entry Fee | Stats (`Wins` / `Matches`) | Crash / Disconnect Recovery | Status |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :---: |
| **vs Computer (Classic)** | 15×15 Ludo | 2, 3, or 4 | 1–3 AI Bots (`Easy` / `Medium` / `Hard`) | Offline virtual coins (`100`–`5,000`); Winner takes `EntryFee × PlayerCount` | Recorded | Local `MatchRecoveryManager` | `TESTED` |
| **Local Multiplayer** | 15×15 Ludo | 2, 3, or 4 | Pass & Play humans on one device | Offline virtual coins (`100`–`5,000`); pot credited if Seat 0 (`IsLocalOwner`) wins | Recorded | Local `MatchRecoveryManager` | `TESTED` |
| **Snake & Ladder** | 10×10 Grid (1–100) | 2, 3, or 4 | AI Bots (default in setup; engine supports Pass & Play) | Offline virtual coins (`100`–`5,000`); Winner takes `EntryFee × PlayerCount` | Recorded | Local `MatchRecoveryManager` | `TESTED` |
| **Free Practice Mode** | Ludo or Snake & Ladder | 2, 3, or 4 | AI Bots or Local humans | `0` fee, `0` pot, `0` payout (auto-selected when coins `< 100`) | **Not modified** | Local `MatchRecoveryManager` | `TESTED` |
| **Online Private Room** | 15×15 Ludo | 2, 3, or 4 | Human-only via Relay room code (bot takeover only after 30s disconnect) | **Zero economy** (`IsPractice = true`, `0` fee, `0` pot, `"FRIENDLY"`) | **Not modified** | Live Relay reconnect + `SnapshotSync` | `PENDING QA` |

---

### 2.2 Ludo Core Rules, Geometry & RuleSets (`TESTED`)

Implemented in `Assets/Scripts/LudoVibe/Gameplay/LudoEngine.cs` and `Assets/Scripts/LudoVibe/Gameplay/RuleSets.cs`.

#### Board Coordinate System (`15 × 15` Grid)
- **Outer Track (`OuterTrack`):** `52` clockwise `(row, col)` cells indexed `0..51`, starting at Green's start cell `(6, 1) = 0`.
- **Start Offsets (`StartOffset`):** `Green: 0` `(6,1)` | `Yellow: 13` `(1,8)` | `Blue: 26` `(8,13)` | `Red: 39` `(13,6)`.
- **8 Safe Outer Squares (`SafeOuterIndices`):** `{ 0, 8, 13, 21, 26, 34, 39, 47 }` (4 color start cells + 4 star cells). Captures and same-color blockades are disabled on safe squares.
- **Home Lanes (`HomeLanes`):** `5` protected cells per color (`progress 51..55`), entered orthogonally after outer progress `50`:
  - `Green`: `(7,1) → (7,5)` | `Yellow`: `(1,7) → (5,7)` | `Blue`: `(7,13) → (7,9)` | `Red`: `(13,7) → (9,7)`
- **Token Progress Values:** `-1` = Home Yard (`YardSlots`), `0..50` = Outer Track, `51..55` = Home Lane, `56` = Finished (`FinishPositions` around center `(7.5, 7.5)`).
- **2-Player Opposite Seating:** Automatically seats the opponent diagonally opposite (`(humanIndex + 2) % 4`) for symmetrical track distance.

#### Configurable `LudoRuleSet` Presets

| Rule Flag | `Classic` (Default) | `Quick` | `BlockadePro` |
| :--- | :---: | :---: | :---: |
| `MaxConsecutiveSixes` | `3` | `3` | `3` |
| `ThreeSixesForfeitsTurn` | `true` | `true` | `true` |
| `RequireSixToExitYard` | `true` | `true` | `true` |
| `ExactFinishRequired` | `true` | `true` | `true` |
| `BonusTurnOnSix` | `true` | `true` | `true` |
| `BonusTurnOnCapture` | `true` | `true` | `true` |
| `BonusTurnOnFinish` | `true` | `true` | `true` |
| `GrantBonusRollOnUnplayableSix` | `false` | `false` | `false` |
| `EnableSameColorBlockades` | `false` | `false` | `true` |
| `PreDeployedTokens` | `0` | `1` | `0` |

#### Key Rules & Static Validation
- **Three-Sixes Forfeiture:** Rolling a 3rd consecutive `6` forfeits the turn **before** movement, resets `SixStreak = 0`, and advances the turn.
- **Captures:** Landing on a non-safe outer cell sends all opponent tokens on that cell back to yard (`-1`) and grants a bonus roll.
- **Same-Color Blockades:** When `EnableSameColorBlockades == true`, `2+` same-color tokens on a non-safe outer square block opponents from landing on or passing through that cell.
- **Deterministic Ranking (`BuildFinalRankings`):** Winner → `FinishedCount` desc → `CompletionPercent` desc (`sum(max(0, prog)) / 224 * 100`) → `MaxTokenProgress` desc → Seat index asc.
- **Static Validator (`GameRuleValidator.ValidateLudoBoardGeometry`):** Asserts all 52 unique contiguous track cells, valid safe indices, 5-cell contiguous home lanes connecting orthogonally from progress `50`, and 4 yard slots per color.

---

### 2.3 Multi-Tier Ludo Bot AI (`TESTED`)

Implemented in `Assets/Scripts/LudoVibe/Gameplay/LudoBotAi.cs` via `ILudoAiStrategy` and `LudoBotAiFactory` (default saved difficulty: `BotDifficulty.Hard`).

| Difficulty | Class | Decision Logic |
| :--- | :--- | :--- |
| **Easy** | `EasyLudoAiStrategy` | 65% pure random legal move; 35% light heuristic favoring higher progress, finishes (`+60`), and yard deployment (`+25`). |
| **Medium** | `MediumLudoAiStrategy` | Deterministic scoring: Finish (`+220`), Captures (`+170 × victims`), Home lane entry (`+100`), Yard exit (`+85`), Safe square (`+65`), plus forward progress. |
| **Hard** | `HardLudoAiStrategy` | Full tactical evaluator: Finish (`+280`), High-value captures (`+200 + 2 × victimProgress` per victim), Home lane entry (`+135`), Threat escape (`+115 + 25 × threats + curProgress` when in 1..6 enemy range), Adaptive yard exit (`+130 / +95 / +70`), Safe square (`+95`, `-35` for vacating safe cell), Blockade formation (`+85` when enabled), and Risk avoidance (`-threats × (65 + next/2)` when exposing token to 1..6 enemy range). |

Default AI opponent names: `Badshahx100` (Green), `Aditya_K7` (Yellow), `Rohan_112` (Blue), `GolGappaGirl` (Red).

---

### 2.4 Snake & Ladder Core Rules & Board Geometry (`TESTED`)

Implemented in `Assets/Scripts/LudoVibe/Gameplay/SnakeLadderEngine.cs` and `RuleSets.cs`.

- **Board:** `10 × 10` boustrophedon grid (`Tile 1` bottom-left → `Tile 100` top-left).
- **Default RuleSet (`Classic100`):** `BoardSize = 100`, `ExactFinishRequired = true`, `BonusTurnOnSix = true`, `MaxConsecutiveSixes = 3`.
- **Single-Warp Invariant:** Landing on a ladder base or snake head performs at most **one** mutually exclusive warp. `GameRuleValidator.ValidateSnakeRuleSet` prevents duplicate starts, out-of-bounds warps, and chained loops.

| Ladders (7 Ascents) | Snakes (7 Descents) |
| :--- | :--- |
| `5 → 14`, `9 → 31`, `20 → 42`, `28 → 84`, `40 → 59`, `63 → 81`, `71 → 91` | `25 → 17`, `36 → 16`, `54 → 34`, `62 → 19`, `88 → 74`, `95 → 56`, `97 → 78` |

---

### 2.5 Virtual Economy, Cosmetics & Monetization

> **Economy Trust Classification:** All coins described below are **offline client-side virtual coins** (`PlayerSaveData.Coins`). Escrow and idempotency protect against application bugs and double-settlement, **not** rooted-device save editing. Real-money IAP and rewarded ad networks are **NOT production-integrated** (`Fail-Closed` in Release builds). See [Section 15](#15-monetization--payment-integration-production-wallet-security) for the production server-authoritative wallet architecture.

#### Starting Profile & Entry Fees (`TESTED`)
- **Default New Save (`PlayerSaveData`):** Name `SUPER PLAYER`, Avatar `0`, Coins `5,000`, Owned Tokens `["pin", "pawn"]` (equipped: `pin`), Owned Dice `["white"]` (equipped: `white`), Sound ON (`MusicVolume = 0.55`, `SfxVolume = 0.85`), Arena Theme `RoyalBlue`, Bot Difficulty `Hard`.
- **Entry Fee Tiers (`GameCatalog.EntryFees`):** `100`, `250`, `500` (default index `2`), `1,000`, `2,500`, `5,000`. Winner Pot = `EntryFee × PlayerCount`.
- **Auto-Practice Safeguard:** When coins `< 100` (`MinimumEntryFee`), `LudoVibeApp.PrepareSetupConfig()` auto-selects **Free Practice** so players are never stuck, reverting to paid mode once they earn `>= 100` coins (unless Practice was chosen manually).

#### Cosmetics Catalog (`18` Token Skins, `5` Dice Skins, `3` Arena Themes — `TESTED`)

| Type | Count | Free / Default Owned | Unlockable Skins (`5` verified rewarded ads each unless granted via event/pack) |
| :--- | :---: | :--- | :--- |
| **Token Skins** (`GameCatalog.TokenSkins`) | **18** | `pin` (Classic Pin), `pawn` (Royal Pawn) | `doll` (Matryoshka), `cat` (Lucky Cat), `heart` (Candy Heart), `bear` (Teddy Bear), `balloon` (Hot Balloon — *Day 7 reward*), `soccer` (Goal Ball), `lollipop` (Swirl Pop), `crown` (King Medallion), `lantern` (Lamp Pawn — *Diwali pack*), `diya` (Dia Pawn — *Diwali pack*), `flag_in` (India Coin), `flag_ae` (UAE Coin), `flag_pk` (Pakistan Coin), `flag_sa` (Saudi Coin), `flag_bd` (Bengal Coin), `flag_qa` (Qatar Coin) |
| **Dice Skins** (`GameCatalog.DiceSkins`) | **5** | `white` (Classic White) | `star` (Golden Star), `ruby` (Crimson Gold), `citrus` (Citrus Lime), `diwali` (Diwali Dice — *Diwali pack*) |
| **Arena Themes** (`ArenaTheme`) | **3** | `RoyalBlue`, `Crimson`, `Emerald` (free in Settings) | — |

#### Rewards & UTC Cooldowns (`TESTED` in Sandbox; Ad-Dependent Flows Fail-Closed in Release)

| Feature | Reward | Cooldown / Gate | LiveOps Gated? | Release Status |
| :--- | :--- | :--- | :---: | :---: |
| **Daily Spin Wheel** | 8 slices: `100`, `200`, `250`, `500`, `750`, `1,000`, `2,000`, `5,000` coins | `3 hours` UTC (`LastDailySpinUtcTicks`) | Yes | `TESTED` |
| **7-Day Daily Rewards** | Days 1–6: `500`–`2,000` coins; Day 7: `+3,000` + `72h` No-Ads + `balloon` | Sequential Day 1..7, `20 hours` UTC cooldown | Yes | `TESTED` |
| **Reward Rush** | 4 tiers: `200` (1 ad), `1,200` (1 ad), `1,800` (2 ads), `2,500` (3 ads) | Verified ad `"reward_rush"` | Yes | `BLOCKED` (No live Ad SDK) |
| **Shop Free Coins** | `200`, `500`, or `600` coins | `2 minutes` UTC + verified ad `"shop_free_coins"` | No | `BLOCKED` (No live Ad SDK) |
| **Match Setup `+500`** | `+500` coins | `15 minutes` UTC + verified ad `"match_setup_500"` + idempotency token | No | `BLOCKED` (No live Ad SDK) |
| **Remove Ads (Ads)** | `16 hours` No-Ads after `5` completed ads | Verified ad `"remove_ads_16h"` | No | `BLOCKED` (No live Ad SDK) |
| **Victory `2×` Reward** | `2×` offline winning pot (`1×` per settled `MatchId`) | Verified ad `"victory_double"` + idempotency | No | `BLOCKED` (No live Ad SDK) |
| **Facebook Group** | `+500` coins | One-time per account (`FbClaimed`) | No | `TESTED` |

#### Store / IAP Offers Catalog (`PLANNED` — UI Built, Billing SDK Not Production-Integrated)

> **Important:** Display prices (`$0.21`, `$0.99`, etc.) are UI placeholders. In Release builds, `ServiceProviderFactory` binds **`UnavailableIapService`** and cleanly refuses all purchases until real Google Play Billing / Unity IAP + server receipt verification are integrated.

| Offer / Product Name | Placeholder UI Price | Contents Granted on Verified Receipt | Location |
| :--- | :--- | :--- | :--- |
| `Starter Pack` | `$0.21` (was `$1.21`) | `20,000` coins + `3 days` No-Ads | Shop Screen |
| `No Ads 5 Days` / `Renew No Ads` | `$0.21` (was `$1.21`) | `5 days` No-Ads | Shop / Renew No Ads Modal |
| `No Ads 15 Days` | `$0.21` | `15 days` No-Ads | Shop Screen |
| `6K Coin Pack` | `$0.21` | `9,000` coins (`6K + 3K Extra`) | Shop Screen |
| `15K Coin Pack` | `$0.21` | `22,500` coins (`15K + 7.5K Extra`) | Shop Screen |
| `50K Coin Pack` | `$0.21` | `75,000` coins (`50K + 25K Extra`) | Shop Screen |
| `50,000 Coin Chest` | `$0.21` (was `$1.21`) | `50,000` coins | Special Coin Offer Modal |
| `diwali_special` (`Diwali Special`) | `$0.99` | `lantern` + `diya` tokens, `diwali` dice (auto-equipped), `3 days` No-Ads, `6,000` coins | Diwali Special Modal (*LiveOps gated*) |

---

## 3. UI/UX Architecture & Design System

### 3.1 Viewport & Canvas Layout (`TESTED`)
- `MainCanvas` uses `RenderMode.ScreenSpaceCamera` (`planeDistance = 10`, Orthographic URP 2D `Main Camera`) with `CanvasScaler` (`ScaleWithScreenSize`, `1080 × 1920`, `ScreenMatchMode.Expand`).
- `DesktopStageBg` fills widescreen displays with a radial dark-navy backdrop, centering the `1080 × 1920` `PortraitViewport` (`RectMask2D`) so phones fill edge-to-edge while desktop windows sit cleanly framed with zero aspect squashing.

### 3.2 The 5 Screens & Persistent Navigation (`TESTED`)

```mermaid
flowchart LR
    Lobby["Screen_Lobby\n(Title State · Lobby Music)"]
    Inv["Screen_Inventory\n(18 Tokens / 5 Dice)"]
    Shop["Screen_Shop\n(Packs / No-Ads / Free Coins)"]
    Setup["Modal: MatchSetup\n(2-4P · Color · Skin · Fee/Practice)"]
    OnlineUI["Overlay: OnlineRoomOverlay\n(Create / Join Code / Ready)"]
    Ludo["Screen_Ludo\n(15x15 Board · Gameplay Music)"]
    Snake["Screen_SnakeLadder\n(10x10 Board · Gameplay Music)"]
    Victory["Modal: Victory\n(Podium · 2x Reward · Rematch)"]

    Lobby <--> Inv
    Lobby <--> Shop
    Inv <--> Shop
    Lobby --> Setup
    Setup --> Ludo
    Setup --> Snake
    Lobby --> OnlineUI
    OnlineUI -->|"SnapshotSync"| Ludo
    Ludo --> Victory
    Snake --> Victory
    Victory -->|"Lobby"| Lobby
    Victory -->|"Restart (Offline)"| Ludo
    Victory -->|"Restart (Offline)"| Snake
```

| Screen (`ScreenId`) | View Controller | Key Components & Responsibilities |
| :--- | :--- | :--- |
| **`Lobby`** | `LobbyScreenView` | Top HUD (Profile edit, Coin Pill → Shop, Settings); 4 meta buttons (`Daily Spin`, `FB Group`, `Get Coin`, `No Ads Offer`); animated `LUDO VIBE` logo; 2×2 glossy 3D mode cards (`vs Computer`, `Local Multiplayer`, `Snake Ladder`, `Online` — hides baked `ComingSoonPill` at runtime); 5-tab Bottom Nav Bar. |
| **`Inventory`** | `InventoryScreenView` | `Tokens` / `Dice` folder tabs; 3-column scrollable grid of cream cards with 2×2 color previews; equipped halo; `0/5 ADS` progress bars; opens `ItemPreview` or equips owned skins. |
| **`Shop`** | `ShopScreenView` | Scalloped awning; Starter Pack; Remove Ads sunburst cards (`16h` ad-track / `5d` / `15d`); Free Coins (`200`/`500`/`600`); Coin Packs (`6K`/`15K`/`50K`); Special Offers (`Diwali`, `50K Chest`). |
| **`Ludo`** | `LudoBoardView` | Arena backdrop (3 themes); 4 corner player HUD seats (Avatar, Name, `[BOT]` takeover tag, Completion %, Turn Timer ring, Emoji bubble); 15×15 board with 60fps dice shuffle, destination highlights, parabolic hops, multi-token stacking, pooled VFX, quick-emoji tray, and unified offline/online command gateway. |
| **`SnakeLadder`** | `SnakeBoardView` | 10×10 grid with rendered ladders & snakes, 2–4 player seats, 60fps dice shuffle, step hops, ladder climbs / snake slides, turn timer, and crash recovery. |

#### Persistent 5-Tab Bottom Navigation (`UiKit.CreateBottomNavBar`)
1. `TabSoonLeft` → `DailyRewards` modal | 2. `TabInventory` (`NEW!`) → `Inventory` | 3. `TabHome` → `Lobby` | 4. `TabShop` (`Free` + `!`) → `Shop` | 5. `TabSoonRight` → `DiwaliSpecial` modal.
- Includes a bottom `BANNER AD SPACE` placeholder that automatically hides when `State.IsNoAdsActive == true`.

---

### 3.3 The 13 Modals & Dynamic Online Overlay (`TESTED`)

Managed by `ModalManager` (`Assets/Scripts/LudoVibe/UI/ModalManager.cs`), using scrim `#040C22` @ 90% alpha and Escape / Android Back routing via `LudoVibeApp.HandleBackPress()`.

| # | `ModalId` | Purpose | Special Behavior |
| :-: | :--- | :--- | :--- |
| 1 | `MatchSetup` | Configure 2–4P, Color, Token Skin carousel, Entry Fee (`100–5,000` or `FREE PRACTICE`), `GET +500` | Auto-Practice when coins `< 100` |
| 2 | `RewardRush` | 4-tier progressive ad ladder (`200` → `2,500`) | Gated by `LiveOpsEnabled` |
| 3 | `DailyRewards` | 7-day sequential login rewards (Day 7: `+3,000` + `72h` No-Ads + `balloon`) | Gated by `LiveOpsEnabled`; 20h UTC cooldown |
| 4 | `DiwaliSpecial` | Festive bundle (`lantern`, `diya`, `diwali` dice, `3d` No-Ads, `6,000` coins) + 9 twinkling lights | Gated by `LiveOpsEnabled` |
| 5 | `RenewNoAds` | Retro TV + wood card comparing current vs. 5-day No-Ads extension | Linked from Lobby `NO ADS OFFER` |
| 6 | `FacebookGroup` | Community join prompt granting one-time `+500` coins | Tracks `FbClaimed` |
| 7 | `CoinOffer` | 50,000 Coin Treasure Chest offer | Linked from Shop Special Offers |
| 8 | `DailySpin` | 8-slice animated prize wheel (`100`–`5,000` coins) | Gated by `LiveOpsEnabled`; 3h UTC cooldown |
| 9 | `ItemPreview` | Full 4-color skin showcase + equip or watch-ad unlock (`unlock_skin`) | Opened from Inventory / MatchSetup |
| 10 | `Congrats` | Celebration dialog for purchases, rewards, and unlocks | Triggered post-reward |
| 11 | `Profile` | Edit player name (uppercased, max 16 chars), 4 avatars, Wins / Matches | Opened from Lobby top bar |
| 12 | `Settings` | Sound toggle, Music/SFX sliders, 3 Arena Themes, LiveOps shortcuts; in-match Resume / Restart (offline only) / Leave | Sets `Time.timeScale = 0` offline only; never pauses online matches |
| 13 | `Victory` | Ranked podium (`1st`–`4th`), prize (or `"FRIENDLY"` online), `1×` `2X REWARD` (offline wins), Rematch / Lobby | Idempotent settlement |

- **Dynamic `OnlineRoomOverlay` (`TESTED` in loopback / `PENDING QA` cross-device):** Created at runtime inside `portraitViewport` (`Main.unity` untouched). Renders **Home** (`2P/3P/4P` create + code join/paste), **Private Room Lobby** (code, Copy, live seats, Ready, Host Start, Leave), non-blocking top **Reconnect Banner**, and **Safe Host-Abort Modal**.

---

### 3.4 Visual Art Bible, Typography, Motion & VFX (`TESTED`)
- **Single-Source Palette (`Palette.cs`):** Brand navy (`#040D22`, `#081C4A`), gold accents (`#FFE629`, `#FFA01C`), 4 player hues (`Red #E81726`, `Green #08B51F`, `Yellow #FFB400`, `Blue #1189F5`), and 3 arena gradients (`RoyalBlue`, `Crimson`, `Emerald`).
- **Typography (`LudoDisplay SDF`):** Rounded bold TMP SDF font built from `ArialRoundedBold.ttf` (`1024×1024` `SDFAA`, `LiberationSans SDF` fallback) + 3 shared stroke materials (`StrokeSM`, `StrokeMD`, `WarmStroke`).
- **Motion (`Ease.cs` & `UiButtonJuice.cs`):** Zero-dependency easing curves, 3-phase 60fps dice shuffle (`0.065s` squash → `0.52s` 720° parabolic tumble → `0.21s` elastic settle), `0.165s` parabolic token hops (`38px` lift, `±9°` forward tilt), and hover (`1.04×`) / press (`0.94×`) button scale damping.
- **Transitions & VFX:** Unscaled-time `ScreenTransitionOverlay` (Deep Navy cross-fade, gold milestone flash, toast pill) + `UiParticleBurst` (`56`-slot zero-GC confetti burst pool).

---

## 4. Unity System Architecture

### 4.1 High-Level Architecture

```mermaid
flowchart TD
    subgraph Entry["Bootstrap & UGS Layer"]
        Auth["PlayerAuthentication\n(BeforeSceneLoad Anon Sign-In)"]
        Cloud["PlayerSave\n(UGS Cloud Save 'progress')"]
        LO["LiveOps\n(Remote Config 'liveops_enabled')"]
    end

    subgraph Core["LudoVibe.Runtime — Core Coordinator"]
        App["LudoVibeApp\n(Top-Level Singleton Owner)"]
        State["GameStateManager\n(PlayerPrefs + Cloud Merge + Timers)"]
        Tx["MatchTransactionManager\n(Escrow + Idempotency Ledger)"]
        Rec["MatchRecoveryManager\n(Active Match Snapshots)"]
        Providers["ServiceProviderFactory\n(Fail-Closed Ads & IAP)"]
        Audio["SfxManager\n(Procedural PCM Music & 6-Voice SFX)"]
    end

    subgraph Gameplay["Pure C# Engines & Board Views"]
        LE["LudoEngine + LudoBotAi + RuleSets"]
        SE["SnakeLadderEngine"]
        Val["GameCommandValidator + TurnTimer + Replay"]
        LV["LudoBoardView"]
        SV["SnakeBoardView"]
    end

    subgraph Online["Phase 8 Online Multiplayer"]
        Coord["OnlineMatchCoordinator"]
        Sess["MultiplayerSessionService\n(UGS Multiplayer Sessions + Relay)"]
        Boot["MultiplayerBootstrap\n(DontDestroyOnLoad NGO + UTP)"]
        AuthBeh["NetworkLudoAuthorityBehaviour\n(Host ServerRpc / ClientRpc)"]
        AuthSess["AuthoritativeLudoSession"]
        NetMgr["NetworkMatchManager + LocalMirror"]
    end

    subgraph UI["Baked 5-Screen UI & Overlays"]
        Views["Lobby / Inventory / Shop Views"]
        Modals["ModalManager (13 Modals)"]
        Overlay["OnlineRoomOverlay (Runtime)"]
        Trans["ScreenTransitionOverlay + UiParticleBurst"]
    end

    Auth --> State
    Cloud --> State
    LO --> State
    App --> State
    App --> Tx
    App --> Rec
    App --> Providers
    App --> Audio
    App --> Views
    App --> Modals
    App --> Overlay
    App --> Trans
    App --> LV
    App --> SV
    LV --> LE
    LV --> Val
    SV --> SE
    SV --> Val
    App --> Coord
    Coord --> Sess
    Coord --> NetMgr
    Sess --> Boot
    Boot --> AuthBeh
    AuthBeh --> AuthSess
    AuthBeh <-->|"NgoMatchTransport"| NetMgr
    NetMgr -->|"FIFO Playback"| LV
```

---

### 4.2 Assembly Definitions & Dependency Graph (`TESTED`)

```mermaid
flowchart BT
    PA["PlayerAuthentication.asmdef"]
    PS["PlayerSave.asmdef"]
    LO["LiveOps.asmdef"]
    RT["LudoVibe.Runtime.asmdef"]
    ET["LudoVibe.Tests.EditMode.asmdef\n(Editor Only)"]
    PT["LudoVibe.Tests.PlayMode.asmdef"]
    ED["Assembly-CSharp-Editor\n(Assets/Editor)"]

    PS --> PA
    LO --> PA
    RT --> PA
    RT --> PS
    RT --> LO
    ET --> RT
    PT --> RT
    ED --> RT
```

| Assembly | Path | Key References | Scope |
| :--- | :--- | :--- | :--- |
| **`LudoVibe.Runtime`** | `Assets/Scripts/LudoVibe/LudoVibe.Runtime.asmdef` | `Unity.TextMeshPro`, `Unity.InputSystem`, `UnityEngine.UI`, `Unity.Netcode.Runtime`, `Unity.Services.Multiplayer`, `Unity.Services.Core`, `Unity.Services.Authentication`, `Unity.Networking.Transport`, `PlayerAuthentication`, `PlayerSave`, `LiveOps` | All runtime platforms (`rootNamespace: LudoVibe`) |
| **`PlayerAuthentication`** | `Assets/PlayerAuthentication/PlayerAuthentication.asmdef` | `Unity.Services.Core`, `Unity.Services.Authentication` | Runtime UGS anonymous startup sign-in |
| **`PlayerSave`** | `Assets/PlayerSave/PlayerSave.asmdef` | `Unity.Services.Core`, `Unity.Services.CloudSave`, `PlayerAuthentication` | Runtime UGS Cloud Save wrapper |
| **`LiveOps`** | `Assets/LiveOps/LiveOps.asmdef` | `Unity.Services.Core`, `Unity.Services.RemoteConfig`, `PlayerAuthentication` | Runtime Remote Config kill switch |
| **`LudoVibe.Tests.EditMode`** | `Assets/Tests/EditMode/LudoVibe.Tests.EditMode.asmdef` | `LudoVibe.Runtime`, TestRunner, NUnit | Editor only (`UNITY_INCLUDE_TESTS`) |
| **`LudoVibe.Tests.PlayMode`** | `Assets/Tests/PlayMode/LudoVibe.Tests.PlayMode.asmdef` | `LudoVibe.Runtime`, `Unity.Netcode.Runtime`, `Unity.Networking.Transport`, `Unity.TextMeshPro`, `Unity.InputSystem`, TestRunner, NUnit | PlayMode (`UNITY_INCLUDE_TESTS`) |
| **`Assembly-CSharp-Editor`** | `Assets/Editor/` | `LudoVibe.Runtime` (auto-referenced) | Editor baking & scene builder tools |
| **`Unity.2D.Welcome`** | `Assets/Welcome/Unity.2D.Welcome.asmdef` | None | Unity 2D template helper |

---

### 4.3 Runtime Bootstrap & App Lifecycle (`TESTED`)

1. **`SubsystemRegistration`:** Resets static singletons and test flags (`LudoVibeApp.ResetStatics`, `SfxManager.ResetStatics`, `NetworkLudoAuthorityBehaviour.ResetStatics`, `PlayerAuthentication.ResetForPlaySession`) to guarantee domain-reload-off safety.
2. **`BeforeSceneLoad`:** `PlayerAuthentication.SignInAtStartup()` initializes UGS and signs in anonymously without blocking offline play.
3. **`LudoVibeApp.Awake()`:** Instantiates `GameStateManager`, `MatchTransactionManager`, `MatchRecoveryManager`, `MatchEventDispatcher`, `GameplayAnalytics`, `OnlineMatchCoordinator`, and default `Ads`/`Iap` providers; refunds any interrupted `PendingEntry` transactions; initializes `SfxManager`; binds baked UI and attaches `OnlineRoomOverlay`.
4. **`LudoVibeApp.Start()`:** Runs `TryRecoverInterruptedActiveMatch()` (resuming valid `Active` local matches without re-charging fees) or opens `Lobby`; unless `SuppressLiveServicesForTests`, awaits `State.InitializeLiveServicesAsync()` to fetch `liveops_enabled`, merge UGS Cloud Save, enforce LiveOps modal gates, and refresh all views.
5. **Focus / Pause / Quit:** `OnApplicationFocus(true)` refreshes `liveops_enabled` and closes disabled LiveOps modals; `OnApplicationPause(true)` persists active offline match snapshots and local/cloud saves (and checks online guest reconnect on resume); `OnApplicationQuit()` saves state (unless `PersistenceFrozenForTests`) and calls `MultiplayerBootstrap.ShutdownNetwork()`.

---

### 4.4 Complete Codebase & Directory Map

```text
D:\LudoVibe\
├── PROJECT_DOCUMENTATION.md                              # Complete 18-section production documentation (this file)
├── PHASE_8_ONLINE_MULTIPLAYER_IMPLEMENTATION_REPORT.md   # Phase 8 verification & QA sign-off report
├── LudoVibe.slnx                                         # Visual Studio / Rider solution
├── Packages/manifest.json                                # Unity 6 UPM package manifest
├── ProjectSettings/                                      # ProjectSettings, EditorBuildSettings, QualitySettings, etc.
└── Assets/
    ├── Scenes/Main.unity                                 # Sole build scene (baked 5-screen hierarchy + URP 2D camera)
    ├── Settings/                                         # UniversalRP.asset, Renderer2D.asset, InputSystem_Actions, LudoVibeVolumeProfile
    ├── Resources/
    │   ├── Art/LudoVibe/                                 # 221 baked PNG sprites & tiles (5.89 MB disk / 39.28 MB RGBA32)
    │   ├── Fonts/                                        # ArialRoundedBold.ttf, LudoDisplay SDF.asset, 3 SDF stroke materials
    │   └── LudoVibe/NetworkLudoAuthority.prefab          # Runtime-spawned NGO authority prefab
    ├── LiveOps/LiveOps.cs                                # UGS Remote Config liveops_enabled wrapper
    ├── PlayerAuthentication/PlayerAuthentication.cs      # UGS BeforeSceneLoad anonymous auth wrapper
    ├── PlayerSave/PlayerSave.cs                          # UGS Cloud Save ("progress" slot) wrapper
    ├── Editor/
    │   ├── LudoArtBaker.cs                               # Bakes 221 PNGs/9-slice borders while preserving custom 3D art
    │   ├── LudoFontBuilder.cs                            # Builds LudoDisplay SDF & 3 stroke presets
    │   └── LudoVibeSceneBuilder.cs                       # Rebuilds & validates Assets/Scenes/Main.unity in Edit Mode
    ├── Scripts/LudoVibe/
    │   ├── Core/                                         # LudoVibeApp, GameModels, GameStateManager, EconomyAndServices, Palette, Ease
    │   ├── Gameplay/                                     # LudoEngine, LudoBotAi, SnakeLadderEngine, RuleSets, MatchCoreSystems, LudoBoardView, SnakeBoardView
    │   ├── Multiplayer/                                  # OnlineProtocolVersion, MultiplayerArchitecture, MultiplayerBootstrap, NetworkLudoAuthorityBehaviour, NgoMatchTransport, MultiplayerSessionService, OnlineMatchCoordinator, UgsAuthenticationService
    │   ├── UI/                                           # LobbyScreenView, InventoryScreenView, ShopScreenView, ModalManager, OnlineRoomOverlay, ScreenTransitionOverlay, UiKit, UiButtonJuice
    │   ├── Art/LudoArtFactory.cs                         # Resource sprite loader & procedural fallback generator
    │   ├── Audio/SfxManager.cs                           # Procedural PCM music (Lobby/Gameplay) & 20-cue 6-voice SFX engine
    │   └── VFX/UiParticleBurst.cs                        # 56-slot pooled UI confetti burst VFX
    └── Tests/
        ├── EditMode/                                     # 8 test files (215 NUnit test cases)
        └── PlayMode/                                     # 2 test files (30 PlayMode integration tests)
```

---

## 5. Core Engineering Subsystems

### 5.1 Atomic Command Pipeline & Validation (`TESTED`)
Defined in `Assets/Scripts/LudoVibe/Gameplay/MatchCoreSystems.cs`:
- **`GameCommand`:** Encapsulates `CommandId`, `MatchId`, `TurnNumber`, `ExpectedStateVersion`, `ActorColor`, `GameCommandType` (`RollDice`, `PickToken`, `TimeoutAutoAction`, `Forfeit`), and `TokenIndex`.
- **`GameCommandValidator`:** Tracks the latest `256` processed `CommandId`s and rejects duplicates, wrong `RunState`, open modals, active animations, `MatchId` mismatches, stale `StateVersion`, out-of-turn actors, human clicks on bot turns, wrong phases, and illegal token selections.
- **`TurnTimerManager`:** `15s` turn countdown (`4s` warning) paused during animations/menus; auto-executes on timeout (host-only in online mode).
- **`MatchReplayRecorder` & `GameplayAnalytics`:** Logs accepted command sequences and buffers up to `200` structured events in memory.

---

### 5.2 Match Economy Escrow, Idempotency & Crash Recovery (`TESTED`)

> **Scope Clarification:** `MatchTransactionManager` (`EconomyAndServices.cs`) and `MatchRecoveryManager` (`MatchCoreSystems.cs`) guarantee **application-level transactional integrity** (zero double-charges, zero free-rematch exploits, safe crash resume/refund). Because `PlayerSaveData` currently lives in local `PlayerPrefs` and player-writable Cloud Save, this is **not** a tamper-proof server wallet (see [Section 11](#11-security--anti-cheat-threat-model) and [Section 15](#15-monetization--payment-integration-production-wallet-security)).

```mermaid
stateDiagram-v2
    [*] --> PendingEntry : BeginMatchEntry() [Escrow EntryFee]
    PendingEntry --> Active : MarkMatchActive() [CrossFade Midpoint]
    PendingEntry --> Refunded : Crash / Abort Before Gameplay [RefundPendingMatch]
    Active --> SettledWin : SettleMatch(localOwnerWon=true) [Award PotPrize]
    Active --> SettledLoss : SettleMatch(localOwnerWon=false) [0 Payout]
    Active --> Abandoned : Leave / Restart / Corrupt Snapshot
    SettledWin --> SettledWin : TryClaimDoubleReward() [1x Verified Ad]
    Refunded --> [*]
    SettledLoss --> [*]
    Abandoned --> [*]
```

- **Idempotency Keys (`CompletedTransactionIds`, bounded to `96`):** `entry_{matchId}`, `refund_{matchId}`, `settle_{matchId}`, `double_{matchId}`, `setup_bonus_{token}`, `shop_free_{token}`, `noads_ad_{token}`, `{receiptId}_coins`, `{receiptId}_noads`. `MatchTransactions` retains up to `24` completed records while never trimming `PendingEntry` or `Active` entries.
- **Startup Recovery Matrix (`EvaluateMatchRecovery`):**

| Stored Transaction Status | Snapshot Valid? | `RecoveryDisposition` | Action Taken at Startup |
| :--- | :---: | :--- | :--- |
| `Active` | Yes | `ResumeActive` | Resumes match in-place with **zero duplicate fee deduction** |
| `Active` | No (corrupt/ended/OOB) | `AbandonCorruptActive` | Marks `Abandoned`, clears snapshot, returns to Lobby cleanly |
| `PendingEntry` | Any | `RefundPendingAndClear` | Refunds escrowed `EntryFee` once (never also resumes), clears snapshot |
| `Settled*` / `Refunded` / `Abandoned` / Unknown | Any | `IgnoreAndClear` | Clears stale snapshot without modifying coins |

---

### 5.3 Persistence, Cloud Save Merge & LiveOps Kill Switch (`TESTED`)

- **Persistence Keys:** Local save `PlayerPrefs["ludo_vibe_unity_save_v1"]` (`SaveSchemaVersion = 2`), active match recovery `PlayerPrefs["ludo_vibe_active_match_recovery_v1"]`, UGS Cloud Save slot `"progress"`.
- **Serialized Cloud Write Queue (`DrainCloudSyncQueueAsync`):** Coalesces rapid `Save()` calls using `_cloudSyncInFlight` + `_cloudSyncDirty` to prevent out-of-order HTTP overwrites.
- **Deterministic Per-Field Merge (`GameStateManager.MergeSaveData`):**
  - **Newer Revision Wins** (higher `SaveRevision`, tie-broken by `LastUpdatedUtcTicks`): `PlayerName`, `AvatarIndex`, `Coins`, `EquippedToken`, `EquippedDice`, `SoundOn`, `MusicVolume`, `SfxVolume`, `ArenaThemeIndex`, `BotDifficultyIndex`.
  - **Monotonic Max:** `NoAdsAdProgress`, `NoAdsExpiryUtcTicks`, `NoAdsDays`, `RewardRushUnlocked`, `Wins`, `Matches`, all UTC cooldown ticks; `FbClaimed = local || cloud`.
  - **Set Unions:** `OwnedTokens`, `OwnedDice`, `RewardRushClaimed`, `DailyClaimed`, `AdProgress` (max per key), `CompletedTransactionIds` (`<= 96`), `MatchTransactions` (highest status per `MatchId`, `<= 24`).
- **Tampering & Account Recovery Risk:** Because `PlayerPrefs` is plaintext JSON/registry/XML on the client and anonymous UGS IDs are bound to local install tokens, a rooted user can edit local coins or bump `SaveRevision` before cloud sync, and uninstalling without an upgraded social login loses access to the anonymous UGS profile (full threat model in [Section 11](#11-security--anti-cheat-threat-model) and [Section 12](#12-cloud-services--backend-integration)).
- **LiveOps Kill Switch (`liveops_enabled`):**
  - **During Remote Config Outage (Fail-Open):** `LiveOps.IsEnabledAsync()` returns `true` on network error or missing key so outages do not break the app; all 4 LiveOps modals (`RewardRush`, `DailyRewards`, `DiwaliSpecial`, `DailySpin`) and Cloud Save remain enabled.
  - **During Emergency Shutdown (`liveops_enabled = false` in Unity Dashboard):** Refreshed on app startup and refocus (`OnApplicationFocus`). Immediately blocks opening and auto-closes `RewardRush`, `DailyRewards`, `DiwaliSpecial`, and `DailySpin`, and halts Cloud Save sync writes. Core offline Ludo, Snake & Ladder, Free Practice, Inventory, Settings, and Private Online Rooms remain playable.

---

### 5.4 Fail-Closed Ad & IAP Provider Architecture (`TESTED` — Production SDKs `PLANNED`)

| Build Configuration | Ad Provider (`ServiceProviderFactory`) | IAP Provider (`ServiceProviderFactory`) | Security & Runtime Behavior |
| :--- | :--- | :--- | :--- |
| **Unity Editor** | `SandboxAdService` | `SandboxIapService` | Returns unique `sandbox_ad_*` / `sandbox_iap_*` tokens; supports `SimulateFailure = true` |
| **Development Build** (`DEBUG && Debug.isDebugBuild`) | `SandboxAdService` | `SandboxIapService` | QA/development testing only |
| **Release Build** (Non-Development) | `UnavailableAdService` | `UnavailableIapService` | **Fail-closed:** Sandbox classes are compiled out via `#if UNITY_EDITOR || DEBUG` (verified absent in Android `global-metadata.dat`); all placements cleanly refuse and grant zero rewards |

---

## 6. Online Multiplayer Architecture

### 6.1 Scope & Architectural Invariants (`PENDING QA`)
- **Private Friendly Rooms Only:** 2–4 human players connected via private Unity Relay room codes (`MultiplayerService.Instance`). Zero AI lobby fill.
- **Strict Zero-Economy Isolation:** Forces `IsPractice = true`, `EntryFee = 0`, `PotPrize = 0`, `WinnerReward = 0`, zero wallet mutations, zero `Wins`/`Matches` increments, `"FRIENDLY"` Victory badge.
- **Critical Trust Boundary Notice:** **Host-authoritative NGO is NOT equivalent to a trusted dedicated server.** The host client runs `AuthoritativeLudoSession` and local RNG in host process memory, meaning a modified host client can inspect or manipulate match outcomes. This architecture is intentionally restricted to **zero-economy private friendly rooms** and MUST be replaced with dedicated authoritative servers before introducing competitive leaderboards, wagering, or coin prizes (see [Section 11](#11-security--anti-cheat-threat-model)).
- **No Host Migration in v1:** Host disconnect aborts the match cleanly via `MatchAborted` / `SessionHostChanged` with zero fake winner attribution.

---

### 6.2 End-to-End Authoritative Pipeline

```mermaid
sequenceDiagram
    participant UI as Client LudoBoardView
    participant NMM as NetworkMatchManager
    participant NGO as NgoMatchTransport
    participant Auth as NetworkLudoAuthorityBehaviour (Host)
    participant Sess as AuthoritativeLudoSession (Host)
    participant All as All Clients (Host & Guests)

    UI->>NMM: SubmitCommand(GameCommand)
    Note over NMM: Gate: Connected && HasSyncedSnapshot && !IsReconnecting
    NMM->>NGO: SendCommand(localPlayerId, cmd)
    Note over NGO: Strips ForcedDiceValue = null
    NGO->>Auth: SubmitWireServerRpc(wireJson)
    Note over Auth: Auth ClientId->PlayerId; validate byte cap, v1 schema, bounds
    Auth->>Sess: HandleClientCommand(senderPlayerId, cmd)
    Note over Sess: Verify seat ownership, connected, !bot, CommandId, StateVersion, rules
    Sess->>Sess: LudoEngine.ExecuteRoll / ExecuteMove (Host RNG)
    Sess-->>Auth: OnBroadcast(AuthoritativePacket)
    Auth->>All: BroadcastWireClientRpc(wireJson)
    All->>All: ValidateAndDeserialize -> NetworkMatchManager.LocalMirror
    Note over All: Sequence gap? RequestSnapshot resync!
    All->>UI: Enqueue packet -> FIFO OnlinePlaybackQueueRoutine
```

---

### 6.3 Wire Protocol, Security & Validation (`TESTED`)

Implemented in `Assets/Scripts/LudoVibe/Multiplayer/OnlineProtocolVersion.cs` and `MultiplayerBootstrap.cs`:

| Control | Implementation & Verified Limits |
| :--- | :--- |
| **Protocol & Schema Versioning** | `WireProtocolVersion = 1`, `PayloadSchemaVersion = 1` validated in `ConnectionApproval` and every JSON envelope (`OnlineWireMessage`). |
| **Connection Approval** | Payload `"{WireProtocolVersion}|{playerId}|{roomCode}"` (`<= 512` bytes). Pre-match verifies `session.HasPlayer(playerId)`; post-start permits **only** seated players to reconnect. |
| **Wire Payload Size Caps** | `MaxWireMessageBytes = 32,768`, `MaxSnapshotBytes = 24,576`, `MaxRosterBytes = 8,192`, `MaxRoomCodeLength = 12`. Oversized payloads dropped before JSON parse. |
| **Client Dice-Forge Strip** | `NgoMatchTransport.SendCommand` and `OnlineProtocolVersion.ExtractCommand` unconditionally clear `ForcedDiceValue = null`; `AllowForcedDiceForTesting` defaults to `false`. |
| **Sender Identity Binding** | Host binds `rpcParams.Receive.SenderClientId -> PlayerId` server-side; guests cannot forge another seat's `ActorColor` or `PlayerId`. |
| **Pre-Mutation Snapshot Checks** | `ValidateSnapshotObject` validates `MatchId`, `IsActive`, player count (`2..4`), unique seat colors, `TurnIndex`, `DiceValue (1..6)`, `StateVersion >= 1`, and token progress (`-1..56`) before updating `LocalMirror`. |
| **Cross-Match & Ownership Safety** | Drops packets with mismatched `MatchId`, gates input on `HasSyncedSnapshot`, and reconstructs `IsLocalOwner` locally from `AssignedSeatColor`. |
| **Emoji Spoof Protection** | Server overwrites incoming emoji `ActorColor` with the verified seat color for `senderPlayerId` before broadcasting. |

---

### 6.4 Disconnect Grace, Bot Takeover, Reconnect & Host Abort (`TESTED` in Loopback / `PENDING QA` Live)
- **Host-Side Disconnect Grace (`30s`):** Guest disconnect broadcasts `PlayerDisconnected` and starts a `30s` timer (`DisconnectGraceSeconds = 30f`). On expiry, host sets `ReplacedByBot = true`, broadcasts `SeatControlChanged("disconnect_grace_expired")`, and executes immediate authoritative bot play if active turn. On reconnect, host reclaims the seat (`SeatControlChanged("player_reclaimed")`) and sends direct `SnapshotSync`.
- **Client Recovery (`ConnectionRecoveryManager`):** `12s` heartbeat timeout → `Reconnecting` (non-blocking banner, locked input) → up to `5` retries with backoff `1.5s × 1.75^(attempt - 1)` → `SnapshotSync` resync or `Abandoned` safe abort.
- **Host Disconnect:** Deleting/leaving room calls `AbortMatchFromServer("Host ended the room.")`; unexpected host loss triggers `OnlineRoomOverlay.ShowAbortModal(reason)`.

---

### 6.5 Transport Abstraction & Runtime Bootstrap (`TESTED`)
- **`IMatchTransport`:** Implemented by `NgoMatchTransport` (production NGO RPC adapter) and `LocalMatchTransport` (in-process deterministic transport for EditMode/PlayMode tests).
- **`MultiplayerBootstrap`:** Lazily creates a single `DontDestroyOnLoad` `LudoVibeNetworkManager` (`NetworkManager` + `UnityTransport`, `EnableSceneManagement = false`, `ConnectionApproval = true`, `ForceSamePrefabs = true`) and registers `Assets/Resources/LudoVibe/NetworkLudoAuthority.prefab` without touching `Main.unity`.

---

## 7. Art, Animation & Audio Pipeline

### 7.1 Baked 2D/3D Sprite Asset Pipeline (`TESTED`)
- **Asset Inventory (`Assets/Resources/Art/LudoVibe/` — `221` PNGs, `5.89 MB` compressed on disk, `39.28 MB` uncompressed RGBA32):** `72` sculpted 3D tokens (`tok_v2_*`), `32` dice sprites (`dice_v2_*`), `13` icons, `12` 9-slice panels, `9` buttons, `9` inventory widgets, `8` avatars, `8` mode artworks, `6` nav icons, `5` radial backgrounds, `5` emojis, plus badges, ribbons, wheel, board textures, and pattern tiles. Max texture dimension: `512 × 512` (`0` textures > 512px).
- **Custom 3D Art Protection (`LudoArtBaker.cs`):** Preserves `PreservedCustomArtKeys`, `tok_v2_*`, and `dice_v2_*` on disk while enforcing `Sprite / Single / PPU=100 / FullRect / Bilinear / No Mipmaps` and exact 9-slice borders. *(Note: Currently imports as `Uncompressed` — see [Section 13](#13-performance--optimization) for ASTC mobile optimization plan).*

### 7.2 SDF Font & Stroke Material Pipeline (`TESTED`)
- `LudoFontBuilder` builds `Assets/Resources/Fonts/LudoDisplay SDF.asset` from `ArialRoundedBold.ttf` (`90pt`, `9px` padding, `1024×1024` Dynamic `SDFAA`, `LiberationSans SDF` fallback) + 3 stroke materials (`LudoDisplay_StrokeSM`, `LudoDisplay_StrokeMD`, `LudoDisplay_WarmStroke`). Total font directory size: `249,572` bytes (`0.24 MB`).

### 7.3 Procedural PCM Music & Polyphonic SFX Engine (`TESTED`)
- `SfxManager.cs` synthesizes all audio into 44.1 kHz mono PCM buffers on `Awake()` (**zero external audio files on disk**, ~`4–5 MB` runtime PCM memory):
  - **Music (`0.65s` dual-source crossfade, `4ms` seamless splice):** `Lobby` (`104 BPM`, `C–G–Am–F`, ~`9.23s` loop) and `Gameplay` (`112 BPM`, `Am–F–C–G`, ~`8.57s` loop), with `0.42×` pause mellowing and stinger ducking.
  - **6-Voice SFX Pool (`20` cues):** `Click`, `Dice`, `Step`, `Capture`, `Safe`, `Coin`, `Ladder`, `Snake`, `Tick`, `Win`, `Six`, `FinishToken`, `Invalid`, `TurnStart`, `TimerWarn`, `Forfeit`, `ModalOpen`, `ModalClose`, `Emoji`, `Equip`.

---

## 8. Development Environment & Build Configuration

### 8.1 Environment & Package Dependencies (`TESTED`)
- **Unity Editor:** `6000.6.11f1` (Unity 6) with Android Build Support (SDK/NDK/IL2CPP) and Windows Build Support.

| UPM Package (`Packages/manifest.json`) | Version | Purpose |
| :--- | :---: | :--- |
| `com.unity.render-pipelines.universal` | `17.6.0` | URP 2D rendering |
| `com.unity.ugui` | `2.6.0` | UGUI + TextMeshPro |
| `com.unity.inputsystem` | `1.20.1` | New Input System & UI navigation |
| `com.unity.netcode.gameobjects` | `2.14.0` | Host-authoritative RPCs & `NetworkObject` |
| `com.unity.services.multiplayer` | `2.4.1` | Private Relay Sessions |
| `com.unity.services.authentication` | `3.9.1` | Anonymous player identity |
| `com.unity.services.cloudsave` | `3.4.2` | Cloud Save `"progress"` sync |
| `com.unity.remote-config` | `4.3.1` | LiveOps `liveops_enabled` flag |
| `com.unity.test-framework` | `1.8.0` | EditMode & PlayMode test runner |
| `com.unity.pipeline` | `1.1.0` | Headless/CLI Unity automation (`unity command ...`) |

### 8.2 Custom Unity Editor Menu Tools (`TESTED`)

| Unity Menu Item | Script | Behavior |
| :--- | :--- | :--- |
| `Ludo Vibe/Rebuild Main Scene` | `LudoVibeSceneBuilder.cs` | Rebuilds `Assets/Scenes/Main.unity` cleanly, bakes all 5 screens, verifies **0 unpersisted sprites/textures**, updates `EditorBuildSettings`. |
| `Ludo Vibe/Bake All Sprites to PNG Assets` | `LudoArtBaker.cs` | Generates procedural PNGs into `Assets/Resources/Art/LudoVibe/` (skipping preserved custom 3D PNGs) and applies 9-slice importer settings. |
| `Ludo Vibe/Build Display Font & Stroke Materials` | `LudoFontBuilder.cs` | Rebuilds `LudoDisplay SDF.asset` and 3 SDF stroke presets from `ArialRoundedBold.ttf`. |

### 8.3 Current Platform & Build Settings (`ProjectSettings.asset`)

| Setting | Current Verified Value | Store Readiness Notes |
| :--- | :--- | :--- |
| **Build Scene** | `Assets/Scenes/Main.unity` (enabled) | Ready |
| **Android Scripting Backend** | IL2CPP (`scriptingBackend.Android: 1`) | Ready |
| **Android Architectures** | ARM64 (`AndroidTargetArchitectures: 2`) | Ready (64-bit Google Play compliant) |
| **Android Min SDK** | API `26` (Android 8.0 Oreo) | Ready |
| **Android Target SDK** | Explicit API `36` (`AndroidTargetSdkVersion: 36`, Android 16) | Satisfies Google Play API `35+` mandate & Unity `6000.6.11f1` SDK |
| **Android App Entry / Pacing** | `GameActivity` (`2`), Swappy Frame Pacing ON (`1`), Multi-Threaded Rendering ON (`1`), Incremental GC ON (`1`), `Application.targetFrameRate = 60` (`vSyncCount = 0`) | Ready (`FrameRatePolicy_Targets60FpsOnStartup` passing) |
| **Android Keystore / Minify / Tapjacking** | `androidUseCustomKeystore: 1` (external upload keystore outside Git), `AndroidMinifyRelease: 1` (R8 + `proguard-user.txt`), `AndroidFilterTouchesWhenObscured: 1` | Ready (passwords stored strictly outside Git/ProjectSettings) |
| **Android App Bundle Size Check** | `AndroidValidateAppBundleSize: 1` (`150 MB` limit) | Ready |
| **Application Identifier** | `com.emperorsmartsolutions.ludora` (Android & Standalone) | Ready (`overrideDefaultApplicationIdentifier: 1`) |
| **Android Asset Optimization** | Android ASTC overrides (`213 × ASTC_4x4`, `8 × ASTC_6x6`) + Built-in SpriteAtlas V2 (`LudoVibe_Gameplay.spriteatlasv2` = 112 sprites, `LudoVibe_UI.spriteatlasv2` = 108 sprites; `IPreprocessBuildWithReport`) + `512×512` 3D App Icon bound | Verified in Editor & Android/Windows builds (`canBind=True`) |
| **Measured Build Artifacts (LUDORA, `2026-12-18`)** | Android Signed Release AAB (`LUDORA-Release.aab`, R8 + ASTC + SpriteAtlas V2 + ARM64): **`46.93 MB`** (`49,211,293` B, `jar verified.`, `< 150 MB` Play limit); Android Dev APK (`LUDORA-Dev.apk`): **`60.39 MB`** (`63,323,897` B); Windows x64 Dev & Release (`LUDORA.exe`, `LudoVibe.Runtime.dll` verified stripped of Dev/Sandbox types). **Installed on-device footprint:** `PENDING MEASUREMENT` on physical phone | Measure installed footprint & PSS RAM on physical Android device during QA |

---

## 9. Testing & Quality Assurance

### 9.1 Test Execution Metadata & Isolation Guarantees
- **Last Verified Full Run:** `2026-12-18` (Phase 11 working tree atop `d297d8a`, **`278/278` passed, `0` failed, `0` errors**) on Unity `6000.6.11f1` via local CLI (`com.unity.pipeline`): `235` EditMode + `43` PlayMode (including Phase 9 `MP-001`–`MP-017` two-peer NGO & security tests, `8` `GoogleAndGuestAuthTests`, `60 FPS` target lock, Free-Only v1 UI gating, and Privacy & Terms modal verification).
- **CI/CD Pipeline Status:** `PLANNED` — no `.github/workflows` or automated cloud build pipeline currently exists in the repository; all test runs to date were executed locally.
- **Test Isolation Safeguards (`TESTED`):** `LudoVibeApp.SuppressLiveServicesForTests = true` blocks all live UGS Auth/Cloud Save/Remote Config calls; `LudoVibeApp.PersistenceFrozenForTests = true` + PlayerPrefs backup/restore guarantees zero developer save corruption; `MultiplayerBootstrap.DestroyForTests()` cleanly tears down runtime NGO instances.

### 9.2 Automated Test Suite Breakdown (`278` Cases — `TESTED` `2026-12-18`)

| Suite | Test File | Cases | Verified Scope |
| :--- | :--- | :---: | :--- |
| **EditMode** | `Assets/Tests/EditMode/LudoRulesAndBoardTests.cs` | `101` | 52 outer track cells, start offsets, 8 safe cells, 4 home lanes, exact finish, 3-sixes forfeiture, captures, blockades, static geometry validator |
| **EditMode** | `Assets/Tests/EditMode/SnakeLadderEngineTests.cs` | `41` | 10×10 boustrophedon mapping, 7 ladders & 7 snakes, exact-100 finish, 3-sixes penalty, single-warp rule, snapshots, validator cycle checks |
| **EditMode** | `Assets/Tests/EditMode/LudoTurnAndMovementTests.cs` | `20` | Atomic `ExecuteRoll`/`ExecuteMove`, bonus turns, unplayable-6 policy, turn progression, deterministic ranking tie-breakers |
| **EditMode** | `Assets/Tests/EditMode/EconomyAndSaveSyncTests.cs` | `15` | `MatchTransactionManager` escrow/refund/idempotency/double-reward, `MergeSaveData` conflict merge, UTC cooldowns, fail-closed Release providers, recovery dispositions |
| **EditMode** | `Assets/Tests/EditMode/LudoBotAiTests.cs` | `13` | `Easy` / `Medium` / `Hard` strategy legality, captures, threat escape, safe-square & blockade tactics |
| **EditMode** | `Assets/Tests/EditMode/PracticeModeTests.cs` | `12` | Zero-fee practice entry, zero payout, untouched `Wins`/`Matches`, auto-practice below `100` coins |
| **EditMode** | `Assets/Tests/EditMode/MultiplayerSyncTests.cs` | `8` | `AuthoritativeLudoSession` auth, `LocalMatchTransport` multi-client sync, sequence-gap resync, disconnect grace & reconnect |
| **EditMode** | `Assets/Tests/EditMode/Phase8OnlineSecurityAndSyncTests.cs` | `5` | 2–4 human-only seats, wire v1 byte-cap/schema/snapshot checks & `ForcedDiceValue` strip, `IsLocalOwner` reconstruction, `HasSyncedSnapshot` gate, 30s bot takeover → reclaim → host abort |
| **EditMode** | `Assets/Tests/EditMode/Phase9MultiplayerRegressionTests.cs` | `12` | Phase 9 `MP-001`–`MP-017` heartbeat state machine, seat hijack defense, nonce rotation, rate limits, `StateHash` validation, timer sync |
| **EditMode** | `Assets/Tests/EditMode/GoogleAndGuestAuthTests.cs` | `8` | RFC 7636 `S256` PKCE & CSRF state validation, JWT profile decode + TMP sanitize, Guest sign-in, Google sign-in, Guest→Google link, `AccountAlreadyLinked` switch, Guest-safe Sign Out, compliant Delete Account |
| **PlayMode** | `Assets/Tests/PlayMode/LudoVibePlayModeTests.cs` | `29` | 5 screens & 14 modals integration, LiveOps gating, startup crash recovery, MatchSetup `+500` verified reward + cooldown, audio, `60 FPS` policy, Free-Only v1 UI gating (zero `"BANNER AD SPACE"`/dead buttons), Privacy & Terms modal |
| **PlayMode** | `Assets/Tests/PlayMode/OnlineMultiplayerPlayModeTests.cs` | `9` | Lobby `OnlineRoomOverlay`, `LudoBoardView` online command gateway + FIFO playback + winning token finish `56`, safe host-abort modal, pending-ACK lock, diagnostics overlay |
| **PlayMode** | `Assets/Tests/PlayMode/Phase9TwoPeerNgoPlayModeTests.cs` | `5` | Genuine two-peer NGO Host + Client UDP loopback, dynamic `NetworkLudoAuthority` prefab replication, connection approval, atomic seat binding, reconnect rebind |
| **Combined** | **13 Test Files** | **`278`** | **`235` EditMode + `43` PlayMode (`0` failed)** |

### 9.3 Running Automated Tests
```powershell
# Run all 215 EditMode tests
unity command test run -- --mode editor

# Run all 30 PlayMode tests (including NGO loopback)
unity command test run -- --mode playmode --async-tests true
```
*(For real physical cross-network multiplayer QA test cases, see [Section 18.1](#181-real-multiplayer-cross-network-qa-matrix-pending-qa)).*

---

## 10. Current Status, Feature Governance Matrix & Development Roadmap

### 10.1 Master Feature Governance Matrix

| Feature ID | Feature / Subsystem | Status | Primary Source Files | Related Tests | Verification Evidence | Known Limitations | Dependencies | Next Action | Last Verified |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- | :--- | :--- | :---: |
| `LV-001` | 15×15 Ludo Engine & RuleSets | `TESTED` | `LudoEngine.cs`, `RuleSets.cs` | `LudoRulesAndBoardTests` (101), `LudoTurnAndMovementTests` (20) | 121/121 EditMode pass (`01d5cd8`) | Local RNG (`System.Random`/`UnityEngine.Random`) | None | Maintain regression coverage | `2026-12-14` |
| `LV-002` | 3-Tier Ludo Bot AI | `TESTED` | `LudoBotAi.cs` | `LudoBotAiTests` (13) | 13/13 EditMode pass (`01d5cd8`) | Single-turn heuristic (no multi-ply search) | `LV-001` | Tune difficulty telemetry post-launch | `2026-12-14` |
| `LV-003` | 10×10 Snake & Ladder Engine | `TESTED` | `SnakeLadderEngine.cs`, `SnakeBoardView.cs` | `SnakeLadderEngineTests` (41), `LudoVibePlayModeTests` | 41/41 EditMode + PlayMode pass (`01d5cd8`) | Offline-only (no online mode in v1) | `RuleSets.cs` | Optional online mode in Phase 9+ | `2026-12-14` |
| `LV-004` | Free Practice & Auto-Practice Safeguard | `TESTED` | `LudoVibeApp.cs`, `ModalManager.cs`, `EconomyAndServices.cs` | `PracticeModeTests` (12) | 12/12 EditMode pass (`01d5cd8`) | None | `LV-005` | Monitor player coin exhaustion rates | `2026-12-14` |
| `LV-005` | Offline Match Escrow & Crash Recovery | `TESTED` | `EconomyAndServices.cs`, `MatchCoreSystems.cs`, `LudoVibeApp.cs` | `EconomyAndSaveSyncTests` (15), `LudoVibePlayModeTests` | EditMode + PlayMode pass (`01d5cd8`) | **Client-side only**; not tamper-proof on rooted devices | `LV-006` | Add server wallet before real-value wagering | `2026-12-14` |
| `LV-006` | Local Save + UGS Cloud Save Merge | `TESTED` | `GameStateManager.cs`, `PlayerSave.cs` | `EconomyAndSaveSyncTests` (15) | Unit merge tests + Windows boot auth check | Anonymous UGS ID lost on uninstall; client can spoof revision | `PlayerAuthentication` | Add Google Play Games / social sign-in upgrade | `2026-12-14` |
| `LV-007` | LiveOps `liveops_enabled` Kill Switch | `TESTED` | `LiveOps.cs`, `LudoVibeApp.cs`, `ModalManager.cs` | `LudoVibePlayModeTests` | PlayMode modal-gating tests (`01d5cd8`) | Single boolean flag (no per-event granularity); fail-open on outage | UGS Remote Config | Add granular per-event Remote Config keys | `2026-12-14` |
| `LV-008` | 5 Screens, 13 Modals, Baked UI & 3D Art | `TESTED` | `UI/*.cs`, `LudoArtFactory.cs`, `LudoArtBaker.cs` | `LudoVibePlayModeTests` (26) | 0 unpersisted sprites; `Main.unity` clean | 221 PNGs imported uncompressed (`39.28 MB` RGBA32) | `LudoFontBuilder` | Apply ASTC compression + Sprite Atlases for mobile | `2026-12-17` |
| `LV-009` | Procedural PCM Music & 6-Voice SFX | `TESTED` | `SfxManager.cs` | `LudoVibePlayModeTests` | PlayMode pass (`01d5cd8`) | Synthesized on `Awake()` (~4–5 MB PCM RAM) | None | Profile `Awake()` init latency on low-end Android | `2026-12-14` |
| `LV-010` | Online Private Rooms (NGO + UGS Relay) | `PENDING QA` | `Multiplayer/*.cs`, `OnlineRoomOverlay.cs`, `LudoBoardView.cs` | `MultiplayerSyncTests` (8), `Phase8OnlineSecurityAndSyncTests` (5), `OnlineMultiplayerPlayModeTests` (4) | 17/17 automated tests + NGO loopback + Release builds (`01d5cd8`) | Host-authoritative (host untrusted); zero-economy only; no host migration; Relay dashboard & physical 2-device QA unexecuted | UGS Relay Dashboard, 2+ physical devices | Verify Dashboard Relay + execute [Section 18.1](#181-real-multiplayer-cross-network-qa-matrix-pending-qa) | `2026-12-14` |
| `LV-011` | Free-Only v1 Release Gate (Future Ads/IAP Deferred) | `TESTED` | `EconomyAndServices.cs`, `LudoVibeApp.cs`, `LobbyScreenView.cs`, `ShopScreenView.cs`, `InventoryScreenView.cs`, `ModalManager.cs` | `EconomyAndSaveSyncTests`, `FreeOnlyV1Mode` PlayMode | Release DLL verified stripped of Sandbox providers; all dead Ad/IAP UI & `"BANNER AD SPACE"` hidden in Free-Only v1 | Production AdMob + UMP + IAP deferred cleanly to v1.1+ | AdMob/LevelPlay SDK, Unity IAP, Receipt Server | Ship v1.0 Free Play Edition first; add SDKs in v1.1 ([Section 15](#15-monetization--payment-integration-production-wallet-security)) | `2026-12-18` |
| `LV-012` | Cloud Analytics & Crash Reporting | `PLANNED` | `MatchCoreSystems.cs` (`GameplayAnalytics`) | None dedicated | 6 events logged in memory (`LudoVibeApp.cs`) | In-memory 200-item ring buffer only; no remote telemetry or crash sink | Firebase / Unity Analytics / Crashlytics | Integrate cloud analytics & Crashlytics ([Section 16](#16-analytics--monitoring)) | `2026-12-18` |
| `LV-013` | Android 60 FPS Lock, ASTC & SpriteAtlas V2 | `PENDING QA` | `LudoVibeApp.cs`, `LudoArtBaker.cs`, `LudoVibeSpriteAtlasPrebuild.cs`, `ProjectSettings.asset` | `FrameRatePolicy_Targets60FpsOnStartup` | `targetFrameRate = 60`, `221` ASTC overrides (`213` 4×4, `8` 6×6), `2` V2 atlases (`220` sprites, `canBind=True`), `0` null URP volume slots | Live physical low-end Android Profiler & thermal measurement pending | Physical Android test devices | Profile PSS RAM & 60 FPS stability on physical Android ([Section 13](#13-performance--optimization)) | `2026-12-18` |
| `LV-014` | Google Play Store Package, Signing & Native Google Sign-In | `PENDING QA` | `ProjectSettings.asset`, `Assets/Plugins/Android/GoogleSignInBridge.java`, `mainTemplate.gradle`, `proguard-user.txt`, `docs/PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md` | `GoogleAndGuestAuthTests` (8), `SettingsModal_OpensPrivacyAndTermsModalCleanly` | Final ID `com.emperorsmartsolutions.ludovibe`, external upload keystore created, Android Upload + Debug OAuth clients live (`Testing`), Target API `36`, R8 + Tapjacking ON, in-app Privacy modal | Physical Android Credential Manager sign-in QA, signed `.aab` size audit, public HTTPS legal URL hosting, and store graphics pending | Physical Android device, public HTTPS domain, Play Console | Complete physical Android Google Sign-In + Relay QA & host legal URLs ([Section 17](#17-release--deployment-google-play--windows)) | `2026-12-18` |
| `LV-015` | CI/CD Automated Testing & Build Pipeline | `PLANNED` | None (`.github/` absent) | — | Local CLI only (`278/278` verified locally) | Manual test execution | GitHub Actions / Unity Build Automation | Add automated EditMode/PlayMode + Android build CI | `2026-12-18` |

### 10.2 Phased Development Roadmap

| Release Milestone | Required Gate Deliverables | Current Status |
| :--- | :--- | :---: |
| **Milestone A — Offline + Friendly Online Beta (Free Play v1)** | ~~(1) Re-run automated tests (278/278 PASS); (2) Verify Unity Dashboard Relay + Auth + Google IdP (`8946862a-...`); (3) Set `targetFrameRate = 60`, ASTC, SpriteAtlas V2, clean 3 null URP slots, Free-Only v1 UI gate, Android package ID/keystore/API 36/R8/Java bridge;~~ **(4) Pass physical cross-device Relay (`QA-MP-01`..`QA-MP-15`) & Android Google Sign-In QA.** | `PENDING QA` |
| **Milestone B — Google Play Soft Launch (v1.0 Free Play)** | (1) Host Privacy Policy, Terms & Web Deletion URL over HTTPS (`docs/PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md`); (2) Build & measure signed Play `.aab` + device PSS RAM/FPS; (3) Integrate Crashlytics + cloud analytics; (4) Publish store graphics (`512×512` icon, `1024×500` feature graphic, screenshots) & flip Google OAuth Consent Screen from `Testing` → `Production` after physical verification; (5) Run Internal → Closed (12+ testers × 14d) → Staged Production rollout. | `PENDING QA` |
| **Milestone C — Monetization (v1.1) & Competitive Servers (v2.0)** | (1) Integrate AdMob + UMP consent + Unity IAP with server receipt verification (re-enabling hidden Shop/Ad surfaces); (2) Migrate competitive online Ludo to dedicated authoritative servers (CSPRNG dice + anti-cheat) + server-authoritative double-entry coin wallet + audit trail. | `PLANNED` |

---

## 11. Security & Anti-Cheat (Threat Model)

### 11.1 System Trust Boundaries

```mermaid
flowchart TD
    subgraph Untrusted["Untrusted Zone — Client Devices"]
        Guest["Guest Device\n(Modified APK / Memory Editor / Local PlayerPrefs)"]
        Host["Host Device (v1 Online)\n(Controls Host Process Memory & Local RNG)"]
    end

    subgraph SemiTrusted["UGS Managed Services (Authenticated via PlayerId)"]
        Auth["UGS Authentication\n(Anonymous JWT Token)"]
        Relay["UGS Multiplayer Services + Relay\n(Encrypted Transport & Room Codes)"]
        CloudSave["UGS Cloud Save\n(Player-Writable 'progress' Slot)"]
        RC["UGS Remote Config\n(Read-Only 'liveops_enabled')"]
    end

    subgraph TrustedFuture["Trusted Authoritative Backend (PLANNED for v2 / Real-Value Economy)"]
        DedSrv["Dedicated Match Server\n(CSPRNG Dice + Authoritative Rules)"]
        WalletAPI["Wallet & Receipt Server\n(Double-Entry Ledger + Play/App Store API)"]
    end

    Guest -->|"Signed Wire v1 RPCs (Validated by Host)"| Relay
    Relay --> Host
    Host -->|"Authoritative Broadcast (NOT Cheat-Proof vs Host)"| Relay
    Guest -->|"Direct Client Write (Tamper Risk)"| CloudSave
    Guest --> Auth
    Guest --> RC
    Guest -.->|"v2 Migration Path"| DedSrv
    Guest -.->|"v2 Migration Path"| WalletAPI
```

> **Foundational Security Truth:**
> 1. **Host-authoritative NGO (`v1`) is NOT equivalent to a trusted dedicated server.** The host executes `AuthoritativeLudoSession` and RNG in host RAM. A compromised host can alter dice rolls, selectively drop guest packets, or inspect state. Therefore, v1 online mode is **strictly locked to zero-economy private friendly rooms** (`IsPractice = true`, `0` coins, `0` stats).
> 2. **Client-side escrow & idempotency (`MatchTransactionManager`) are NOT tamper-proof anti-cheat.** They protect against application bugs, double-taps, free-rematch exploits, and crash loss — they do **not** stop a rooted Android user from editing local `PlayerPrefs` or pushing inflated balances to a player-writable Cloud Save slot.

---

### 11.2 Dedicated Threat Model Matrix

| Threat ID | Attack Vector | Risk Rating | Current Mitigations (`IMPLEMENTED` / `TESTED`) | Residual Risk / Known Gap | Required Production Mitigation (`PLANNED`) |
| :---: | :--- | :---: | :--- | :--- | :--- |
| `TM-01` | **Host Manipulation & Modified Clients** (host memory editing, altered APK forcing wins/rolls) | **High** (if economy added) / **Low** (friendly zero-coin v1) | Online rooms force zero economy (`IsPractice = true`), zero win/match stats, and private invite codes; guests validate wire schema/bounds before applying packets. | Compromised host still controls authoritative RNG & packet broadcast in private friendly rooms. | Migrate competitive / coin-wagered online modes to **dedicated headless servers** (Multiplay / AWS ECS / Colyseus) where no player holds host authority. |
| `TM-02` | **Dice RNG Integrity** (predictable PRNG or client-forged dice values) | **Medium** | `NgoMatchTransport` and `OnlineProtocolVersion.ExtractCommand` strip `ForcedDiceValue = null`; `AllowForcedDiceForTesting` defaults to `false`. | `LudoEngine` uses `UnityEngine.Random` / `System.Random` (non-cryptographic PRNG) running on client/host memory. | Use server-side `System.Security.Cryptography.RandomNumberGenerator` (CSPRNG) inside dedicated match servers for all competitive/rewarded online rolls. |
| `TM-03` | **Replay & Command Injection** (re-sending valid roll/pick RPCs, spoofed `ActorColor`, oversized JSON) | **Low** (mitigated) | `GameCommandValidator` deduplicates last `256` `CommandId`s, enforces `ExpectedStateVersion`, `MatchId`, turn phase, and legal tokens; host authenticates `SenderClientId -> PlayerId -> PlayerColor`; hard byte caps (`32 KB` wire / `24 KB` snapshot / `8 KB` roster). | No per-second RPC rate-limit / token-bucket disconnect kick on `SubmitWireServerRpc` if a guest floods rejected packets. | Add per-`SenderClientId` sliding-window rate limiter (`max 15 RPCs/sec`, auto-disconnect repeat abusers) in `NetworkLudoAuthorityBehaviour`. |
| `TM-04` | **Room-Code Abuse & Connection Flooding** (brute-forcing codes, joining after match start) | **Medium** | Private UGS Sessions (`IsPrivate = true`); host sets `IsLocked = true` on match start; `ConnectionApproval` validates `version|playerId|roomCode` and rejects non-seated clients mid-match. | No client-side exponential cooldown on repeated failed `JoinPrivateRoomAsync` calls; relies solely on UGS service-side limits. | Add client join-attempt backoff + UGS Relay quota alerting; move to invite tokens / authenticated friend invites in v2. |
| `TM-05` | **Player Identity Validation & Account Takeover** | **Medium** | Anonymous UGS sign-in provides per-install JWT-authenticated `PlayerId`; host binds `ClientId -> PlayerId` at approval time. | Anonymous credentials live on device; uninstalling loses account permanently; no binding to Google Play Games / Apple ID; spoofable display names (no profanity filter). | Upgrade auth to Google Play Games Services / Sign in with Apple; add server-side display-name profanity/impersonation filter. |
| `TM-06` | **Offline Economy Manipulation via `PlayerPrefs`** (editing local JSON for unlimited coins/skins/cooldowns or system-clock manipulation) | **High** (if real-value) / **Accepted** (offline virtual v1) | `GameStateManager.Sanitize()` clamps negative coins, validates equipped skins against owned lists, and records UTC ticks. | `PlayerPrefs` is plaintext on rooted Android / Windows Registry; changing device system clock bypasses local UTC cooldowns (`3h` spin, `20h` daily, `15m` setup bonus). | Enforce server-time UTC and server-authoritative wallet before attaching any real-money value, redeemable prizes, or competitive leaderboards ([Section 15](#15-monetization--payment-integration-production-wallet-security)). |
| `TM-07` | **Cloud Save Tampering & Rollback** (writing edited JSON with high `SaveRevision` to overwrite legitimate cloud slot) | **High** (if real-value) | Deterministic `MergeSaveData` prevents accidental data loss during legitimate multi-device play. | UGS Cloud Save `"progress"` slot is directly player-writable from the client SDK; a tampered client can bump `SaveRevision` to force inflated coins or unlock all skins. | Move sensitive balances/entitlements to **Cloud Save Protected Data** (writable only by UGS Cloud Code / trusted backend) and separate cosmetic preferences from economy ledgers. |
| `TM-08` | **Android Binary Tampering & UI Overlay (Tapjacking)** | **Medium** | IL2CPP native compilation (`scriptingBackend.Android: 1`); fail-closed Release builds strip `SandboxAdService` / `SandboxIapService` at compile time. | `AndroidMinifyRelease: 0` (R8 disabled); `AndroidFilterTouchesWhenObscured: 0` (tapjacking filter off); no Play Integrity API attestation. | Enable `AndroidMinifyRelease: 1` (R8) and `AndroidFilterTouchesWhenObscured: 1` before store submission; add Google Play Integrity API verification for v2 server endpoints. |
| `TM-09` | **Ad / IAP Client Spoofing** | **Low** (current fail-closed) / **Critical** (once SDKs live) | Release builds compile out all sandbox mocks and bind `UnavailableAdService` / `UnavailableIapService`. | Once real Ad/IAP SDKs are added, client-only callbacks can be hooked via Frida/Lucky Patcher. | Mandatory server-side Google Play / Apple receipt verification + Ad Network Server-Side Verification (SSV) callbacks before granting coins or No-Ads ([Section 15](#15-monetization--payment-integration-production-wallet-security)). |

---

### 11.3 Security Incident Response Runbook (`PLANNED` Operations)
1. **Detection:** Anomaly alerts (unexpected Relay quota spike, Cloud Save volume surge, Crashlytics tamper/exception burst, or store refund spike).
2. **Immediate Containment (< 15 min):**
   - Toggle `liveops_enabled = false` in Unity Dashboard Remote Config to immediately shut down LiveOps reward modals and Cloud Save sync without a client build.
   - If Relay abuse or severe online exploit occurs, disable Multiplayer Services / Relay allocation in Unity Dashboard or rotate minimum `WireProtocolVersion` in an expedited hotfix release.
3. **Forensics & Remediation:** Capture offending `PlayerId`s, inspect Cloud Save JSON / server ledger logs, revoke fraudulent entitlements (v2 backend), patch vulnerability, and add a regression test to `Phase8OnlineSecurityAndSyncTests.cs`.
4. **Post-Mortem:** Record root cause, affected scope, and preventive control in the Known Issues & ADR registers within 48 hours.

---

## 12. Cloud Services & Backend Integration

### 12.1 Unity Gaming Services (UGS) Dependency Matrix

All cloud integrations connect to Unity Cloud Project **`8946862a-0fd6-4685-a1f7-f493817af275`** (`organizationId: emperorsmartsolutions`, Organization ID `13470006790802`, active `production` environment `35ee706b-4957-4249-adf3-9757e928370a`, COPPA `not_compliant`). *(Note: Legacy docs prior to Phase 10 referenced the unlinked project `4514b9a4-4332-42e9-aa89-a49cca43449c`; `ProjectSettings.asset` and Unity Dashboard are now permanently unified on `8946862a-0fd6-4685-a1f7-f493817af275`.)*

| UGS Service | Package & Version | Wrapper / Owner | Configuration & Keys | Failure / Offline Fallback Behavior | Current Status |
| :--- | :---: | :--- | :--- | :--- | :---: |
| **Services Core** | `com.unity.services.core` `1.19.1` | `PlayerAuthentication.cs`, `UgsAuthenticationService.cs` | Linked via `cloudProjectId: 8946862a-0fd6-4685-a1f7-f493817af275` & `Settings.json` (`production`) | Single-flight init; retries lazily if app booted offline | `TESTED` (Dashboard verified `2026-12-18`) |
| **Authentication** | `com.unity.services.authentication` `3.9.1` | `PlayerAuthentication.cs`, `UgsAuthenticationService.cs`, `GoogleOAuthProvider.cs`, `GoogleSignInBridge.java` | Anonymous Guest + **Google Identity Provider** enabled (Web + Desktop Client IDs linked; Android Upload & Debug OAuth clients configured in GCP `ludo-vibe-518109` in `Testing` mode) | Logs warning; game remains 100% playable offline; Welcome overlay lets players pick Continue with Google or Play as Guest; supports Guest→Google link & Delete Account | `PENDING QA` (`8/8` unit tests passed; physical Android Credential Manager QA pending) |
| **Cloud Save** | `com.unity.services.cloudsave` `3.4.2` | `PlayerSave.cs`, `GameStateManager.cs` | Single player slot key `"progress"` (JSON `PlayerSaveData` v2) + `DeleteAllAsync()` on account deletion | Local `PlayerPrefs` remains primary; serialized write queue coalesces saves; failed sync logs warning and retries on next `Save()` | `TESTED` (Dashboard active; merge unit-tested; live multi-device QA `PENDING QA`) |
| **Remote Config** | `com.unity.remote-config` `4.3.1` | `LiveOps.cs`, `GameStateManager.cs` | Key `liveops_enabled` (bool, default `true`) | **Fail-Open:** missing key, offline boot, or HTTP timeout returns `true` so outages never break the app | `TESTED` (Gating verified in PlayMode) |
| **Multiplayer Services (Sessions + Relay)** | `com.unity.services.multiplayer` `2.4.1` | `MultiplayerSessionService.cs` | Relay + Lobby/Sessions enabled (free tier); `SessionOptions.WithRelayNetwork()`, `IsPrivate = true`, `MaxPlayers = 2..4`, custom player props (`name`, `avatar`, `skin`, `ready`) | Classifies `SessionException` into user-friendly `RoomJoinErrorKind` (`InvalidCode`, `RoomFull`, `RoomClosed`, `AuthFailed`, `ConnectionError`) and cleans up cleanly | `PENDING QA` (Dashboard provisioned `2026-12-18`; physical cross-device Relay QA `0/15`) |

### 12.2 Remote Config Defaults, Outage Behavior & Emergency Shutdown
- **Default Value:** `liveops_enabled = true` (hardcoded fallback in `LiveOps.IsEnabledAsync()`).
- **Features Gated by `liveops_enabled`:**
  - `ModalId.RewardRush`, `ModalId.DailyRewards`, `ModalId.DiwaliSpecial`, `ModalId.DailySpin` (auto-closed on refocus if toggled off).
  - `GameStateManager` Cloud Save reads/writes (`if (LiveOpsEnabled && CloudReady)`).
- **Features Unaffected by `liveops_enabled = false`:** Offline Ludo (`vs Computer`, `Local Multiplayer`), `Snake & Ladder`, `Free Practice`, `Inventory`, `Profile`, `Settings`, `Shop` (non-Diwali items), and `Online Private Rooms`.
- **Emergency Shutdown Procedure:** Unity Dashboard → Project `LudoVibe` → Remote Config → set `liveops_enabled = false` → Publish. Clients pick up the kill switch on next app launch or foreground focus (`OnApplicationFocus(true)`).
- **Planned Expansion (`PLANNED`):** Split the single boolean into granular keys (`online_enabled`, `ads_enabled`, `iap_enabled`, `diwali_event_enabled`, `min_supported_version`) so individual subsystems can be toggled independently.

### 12.3 Account Lifecycle & Recovery Policy
- **Current Limitation (`IMPLEMENTED`):** Anonymous UGS sessions persist via local app storage. Clearing app data or uninstalling permanently orphans the anonymous `PlayerId` and its Cloud Save slot unless the player links an external identity.
- **Target Account Upgrade (`PLANNED`):** Integrate **Google Play Games Services (Android)** and **Sign in with Apple (iOS)** via UGS `LinkWith*Async`, preserving existing anonymous progress seamlessly across devices and reinstalls.

---

## 13. Performance & Optimization

### 13.1 Current Measured Asset & Engine Baseline (`2026-12-17`)

| Metric / Setting | Measured Value from Repo | Assessment & Action |
| :--- | :--- | :--- |
| **Baked Art Disk Footprint** | `221` PNGs = `6,177,064` bytes (`5.89 MB`), max `512 × 512` (`0` textures > 512px) | Lean disk size |
| **Uncompressed Art Texture RAM** | `10,297,552` total pixels = **`39.28 MB` RGBA32** (`TextureImporterCompression.Uncompressed` in `LudoArtBaker.cs`) | **Optimization opportunity:** Switch Android overrides to `ASTC 6×6` / `4×4` + Sprite Atlases → reduces texture VRAM to ~`5–10 MB` and cuts draw calls |
| **Font Asset Footprint** | `5` files = `249,572` bytes (`0.24 MB`), `1024×1024` Dynamic `SDFAA` atlas (~`1–4 MB` VRAM) | Good; lock static glyph set for Release if dynamic atlas growth is unneeded |
| **Procedural Audio RAM** | ~`4–5 MB` runtime PCM (`Lobby` 9.23s + `Gameplay` 8.57s + 20 SFX @ 44.1 kHz mono); `0 MB` disk | Good; profile `SfxManager.Awake()` synthesis duration on low-end CPUs (move to async/staged init if `> 250ms`) |
| **Target Frame Rate** | `Application.targetFrameRate` **NOT SET** in code; `QualitySettings` mobile tiers have `vSyncCount = 0` | **Action Required (`KI-006`):** Unity Android defaults to **30 FPS** when `targetFrameRate == -1` and `vSyncCount == 0`. Set `Application.targetFrameRate = 60` in `LudoVibeApp.Awake()` |
| **Android Frame Pacing & GC** | `androidUseSwappy: 1`, `mobileMTRendering.Android: 1`, `gcIncremental: 1` | Well configured |
| **VFX & Button Pooling** | `UiParticleBurst` pre-allocates `56` pooled slots (zero per-burst Instantiate/Destroy); `LudoArtFactory` caches loaded sprites | Good; audit `ModalManager` & `InventoryScreenView` `Destroy`/`Instantiate` spikes on modal open |

### 13.2 Target Production Performance Budgets (`PENDING PROFILING`)

*No physical-device Unity Profiler captures have been recorded yet. Every target below must be measured and signed off on low-end and mid-tier Android hardware prior to store launch.*

| Category | Target Budget (Mid-Tier Android) | Target Budget (Low-End 3 GB RAM Android) | Measurement Method | Status |
| :--- | :--- | :--- | :--- | :---: |
| **Frame Rate (FPS)** | Locked `60 FPS` (avg `>= 58 FPS`, 1% low `>= 50 FPS`) | `60 FPS` target (`>= 45 FPS` floor during heavy VFX) | Unity Profiler + Android GPU Inspector / Perfetto | `PENDING QA` |
| **Frame Time** | `<= 16.6 ms` CPU & GPU | `<= 22.0 ms` peak | Unity Profiler Timeline | `PENDING QA` |
| **Total Process Memory (PSS)** | `<= 350 MB` peak | `<= 250 MB` peak | `adb shell dumpsys meminfo <pkg>` | `PENDING QA` |
| **Cold Start to Interactive Lobby** | `<= 3.0 s` | `<= 4.5 s` | Stopwatch + Android `Displayed` logcat metric | `PENDING QA` |
| **GC Allocations (Gameplay Steady-State)** | `0 B/frame` during idle & hops (`< 2 KB` on turn commit) | `0 B/frame` steady-state | Unity Profiler GC.Alloc column | `PENDING QA` |
| **Draw Calls / Batches (Board Screen)** | `<= 45` batches (after Sprite Atlas packing) | `<= 45` batches | Unity Frame Debugger | `PENDING QA` |
| **Battery & Thermal (30-Min Match Soak)** | `<= 6%` battery drain / 30 min; zero thermal FPS throttling | `<= 8%` drain / 30 min; skin temp `< 41°C` | 30-min continuous 4P Ludo match on physical phone | `PENDING QA` |
| **Online Network Bandwidth** | `< 2 KB/s` average per match (packets typically `200–600 B`, snapshot `< 6 KB`, hard cap `32 KB`) | Same | Unity Network Profiler / Wireshark / `dumpsys netstats` | `PENDING QA` |

---

## 14. Device Compatibility

### 14.1 Supported Platform & Hardware Baseline

| Dimension | Specification (Verified in `ProjectSettings.asset`) | Verification Status |
| :--- | :--- | :---: |
| **Android Minimum OS** | Android 8.0 Oreo (`API 26`, `AndroidMinSdkVersion: 26`) | `IMPLEMENTED` |
| **Android CPU Architecture** | `ARM64` (`arm64-v8a`, `AndroidTargetArchitectures: 2`) — 32-bit `ARMv7` not bundled | `TESTED` (APK built) |
| **Android Graphics API** | Unity Auto (`Vulkan` preferred on supported devices, automatic fallback to `OpenGL ES 3.x`) | `PENDING QA` |
| **Android Activity Entry** | `GameActivity` (`androidApplicationEntry: 2`) | `TESTED` (APK built) |
| **Aspect Ratios Supported** | `1:1` to `2.4:1` (`androidMinAspectRatio: 1`, `androidMaxAspectRatio: 2.4`), `androidRenderOutsideSafeArea: 1` | `PENDING QA` |
| **Windows Desktop** | Windows 10/11 64-bit (`x86_64`), Direct3D 11/12, default `540×960` windowed chassis | `TESTED` (Boot verified) |

### 14.2 Screen Resolution, Notch & Safe-Area Matrix (`PENDING QA`)

| Form Factor | Example Resolutions | Expected Behavior (`ScaleWithScreenSize / Expand`) | QA Checks Required |
| :--- | :--- | :--- | :--- |
| **Standard 9:16 Phone** | `1080×1920`, `720×1280` | `PortraitViewport` fills 100% edge-to-edge | Verify crisp TMP strokes and zero clipped borders |
| **Tall Modern Phone (9:19.5 – 9:21)** | `1080×2340`, `1080×2400`, `1440×3120` | Centered portrait chassis framed vertically by `DesktopStageBg` | **Check punch-hole / status-bar notch & bottom gesture bar overlap** (`androidRenderOutsideSafeArea: 1` — verify `Screen.safeArea` insets on `TopBar` and `BottomNav`) |
| **Tablets & Foldables (3:4 / 1:1)** | `1536×2048`, `1812×2176` | Centered `1080×1920` chassis with navy stage margins | Verify `androidResizeableActivity: 1` does not stretch UI or break touch raycasts during fold/unfold |
| **16:9 Desktop Window** | `1920×1080`, `1280×720`, `540×960` | Framed `1080×1920` phone viewport centered over radial dark-navy stage | Verified in Windows Release boot & Editor GameView |

### 14.3 Physical Device Test Matrix (`PENDING QA`)

| Tier | Representative Hardware Profile | RAM / SoC Class | Required Sign-Off Checks |
| :--- | :--- | :--- | :--- |
| **Low-End Android** | Android 9–11 budget handset (e.g., Helio G35 / Snapdragon 450 class) | `3 GB RAM`, `720p` | Cold-start `< 4.5s`, PSS `< 250 MB`, stable `>= 45–60 FPS`, smooth dice/hop coroutines, zero OOM |
| **Mid-Tier Android** | Android 12–14 mainstream handset (e.g., Snapdragon 6xx/7xx, Dimensity 7xx) | `6–8 GB RAM`, `1080×2400` | Locked `60 FPS`, safe-area notch fit, 30-min battery/thermal soak, Wi-Fi ↔ 4G/5G online Relay handoff |
| **Flagship / High-Refresh Android** | Android 14–15 flagship (`120 Hz` OLED, tall `20:9` + gesture nav) | `12 GB RAM`, `1440p` | Swappy frame pacing stability, no animation speed bugs on 120 Hz displays, Android predictive back behavior |
| **Desktop Cross-Play** | Windows 11 x64 | `8+ GB RAM` | Cross-network Relay match with Android devices, keyboard `Escape` back navigation |

---

## 15. Monetization & Payment Integration (Production Wallet Security)

### 15.1 Explicit Economy Trust Separation

| Economy Tier | Current Scope in Repo | Storage Authority | Status | Permitted Use |
| :--- | :--- | :--- | :---: | :--- |
| **Tier 1: Offline Virtual Coins (Current v1)** | All `vs Computer`, `Local Multiplayer`, `Snake & Ladder` matches, Daily Spin, Daily Rewards, Cosmetics | Local `PlayerPrefs` + client-writable UGS Cloud Save (`MatchTransactionManager` escrow & idempotency) | `TESTED` | Casual offline progression only. **NOT tamper-proof**; zero real-money cash-out; zero online wagering. |
| **Tier 2: Purchased-Value / Production IAP & Competitive Economy (Future v1.1 / v2)** | Paid Coin Packs, No-Ads Passes, Diwali Bundles, Server-Verified Rewarded Ads, Online Ranked Pots | **Server-Authoritative Double-Entry Ledger** (PostgreSQL / UGS Cloud Code + Protected Cloud Save) | `PLANNED` | Mandatory before enabling real-money IAP in Release builds or any online coin stakes. |

### 15.2 Production Wallet & Receipt Verification Architecture (`PLANNED`)

```mermaid
flowchart LR
    Client["Unity Client\n(Google Play Billing / AdMob SDK)"]
    Store["Google Play / App Store\n(Purchase Token / Receipt)"]
    AdNet["Ad Network SSV\n(Signed Reward Callback)"]
    API["Trusted Backend API\n(Idempotency + Receipt Verifier)"]
    Ledger["Double-Entry Coin Ledger DB\n(SELECT FOR UPDATE + Audit Trail)"]
    Cloud["Protected Cloud Save\n(Server-Write Only)"]

    Client -->|"1. Initiate Purchase"| Store
    Store -->|"2. Return PurchaseToken"| Client
    Client -->|"3. POST /iap/verify (Token + PlayerId + IdempotencyKey)"| API
    API -->|"4. Server-to-Server Verify & Acknowledge"| Store
    AdNet -->|"Signed SSV Callback (RewardId + Signature)"| API
    API -->|"5. Atomic Credit / Debit Transaction"| Ledger
    Ledger -->|"6. Sync Authoritative Balance"| Cloud
    API -->|"7. Return Verified Balance + ReceiptId"| Client
```

### 15.3 Mandatory Production Monetization Controls (`PLANNED`)
1. **Server-Authoritative Double-Entry Wallet Ledger:** Every coin movement writes an immutable ledger row (`transaction_id`, `player_id`, `delta`, `balance_after`, `source_type`, `external_ref_id`, `idempotency_key`, `created_utc`) inside an ACID database transaction with row-level locking (`SELECT ... FOR UPDATE`) and `CHECK (balance >= 0)`.
2. **Purchase Receipt Verification & Consumption:** Never grant coins or No-Ads from a client IAP callback alone. Verify every Android `purchaseToken` via the **Google Play Developer API (`purchases.products.get`)** on the backend, enforce unique `(store, order_id)` constraint, credit the ledger once, and acknowledge/consume the purchase.
3. **Refund & Chargeback Handling:** Poll Google Play **Voided Purchases API** (or subscribe to Real-Time Developer Notifications via Google Cloud Pub/Sub) on a schedule; automatically record compensating debit/clawback entries, revoke active `NoAdsExpiryUtcTicks` if refunded, and flag repeat chargeback accounts.
4. **Rewarded Ad SSV & Duplicate Prevention:** Configure **Server-Side Verification (SSV)** callbacks on AdMob / Unity LevelPlay using unique `custom_data = matchId/placement/nonce`; reject replayed `transaction_id`s and enforce server-clock UTC cooldowns (`2m`, `15m`, `3h`, `20h`).
5. **Cloud / Local Balance Reconciliation:** Once server-authoritative wallets launch, the server ledger is the **sole source of truth** for `Coins`, `NoAdsExpiryUtcTicks`, and paid entitlements. Local `PlayerPrefs` becomes a read-only cache for instant UI display until refreshed on connect (offline matches earn practice/offline XP only or reconcile through capped offline-safe grants).
6. **Policy-Safe AdMob & Consent Integration:**
   - Initialize **Google UMP SDK** (GDPR / EEA / UK / US state privacy consent) **before** initializing ad SDKs; provide a Privacy Options button inside `ModalId.Settings`.
   - Maintain policy-safe placements: opt-in Rewarded Ads (`match_setup_500`, `shop_free_coins`, `remove_ads_16h`, `reward_rush`, `unlock_skin`, `victory_double`), zero banners during active gameplay boards (already respected — `BANNER AD SPACE` exists only in Lobby/Inventory/Shop bottom nav and hides when `IsNoAdsActive`), and verify Test Ad Unit IDs are strictly stripped in Release builds.

---

## 16. Analytics & Monitoring

### 16.1 Currently Implemented Events (`IMPLEMENTED` — In-Memory Only)

`GameplayAnalytics` (`Assets/Scripts/LudoVibe/Gameplay/MatchCoreSystems.cs`) stores up to **`200`** `AnalyticsRecord` entries in RAM and fires `OnTracked`. **Limitation:** No remote analytics SDK or HTTP uploader is currently subscribed to `OnTracked`, so events are lost when the app closes.

| Event Name | Source Call Site | Logged Properties |
| :--- | :--- | :--- |
| `match_started` | `LudoVibeApp.cs:612` | `mode`, `players`, `entry_fee`, `practice` |
| `match_recovered` | `LudoVibeApp.cs:201` | `mode` |
| `match_completed` | `LudoVibeApp.cs:763` | `mode`, `local_owner_won`, `awarded_coins` |
| `online_match_completed` | `LudoVibeApp.cs:431` | `players`, `zero_economy` |
| `match_abandoned` | `LudoVibeApp.cs:730` | *(MatchId only)* |
| `iap_completed` | `LudoVibeApp.cs:807` | `pack`, `coins`, `no_ads_days` |

### 16.2 Planned Production Telemetry, Crash Reporting & Support (`PLANNED`)
- **Cloud Analytics Sink:** Subscribe a concrete adapter (Unity Analytics or Firebase Analytics) to `LudoVibeApp.Analytics.OnTracked` and add missing lifecycle events: `app_open`, `online_room_created`, `online_room_joined`, `online_join_failed` (`error_kind`), `online_disconnect`, `online_bot_takeover`, `online_host_abort`, `ad_impression`, `ad_reward_verified`, `liveops_modal_opened`, `save_cloud_merge`.
- **Crash & ANR Reporting:** Integrate **Firebase Crashlytics** or **Sentry Unity SDK** with automatic IL2CPP debug symbol upload (`symbols.zip` generated by Android build) and custom keys (`player_id`, `active_screen`, `match_id`, `is_online`, `wire_protocol_version`). Target SLA: **>= 99.5% crash-free sessions** and **< 0.47% ANR rate** (Google Play bad-behavior threshold).
- **LiveOps & Health Dashboards:** Track D1/D7/D30 retention, session length, mode split (`vsAI` / `Local` / `Snake` / `Online`), Relay connection success rate (`>= 98%` target), average match completion rate, coin faucet-vs-sink ratio, and ad fill/eCPM.
- **Player Support & Issue Investigation Workflow:**
  1. Display a copyable `PlayerId` + `App Version` footer in `ModalId.Settings` (planned UI addition) so players can include it in support tickets.
  2. Support looks up `PlayerId` in Unity Dashboard (Authentication + Cloud Save) and Crashlytics/Ledger logs to verify missing rewards, cloud merge states, or IAP order IDs (`GPA.xxxx-xxxx-xxxx-xxxxx`).

---

## 17. Release & Deployment (Google Play & Windows)

### 17.1 Google Play Store Pre-Submission Checklist

| # | Release Gate Item | Current Repo State | Target Production Requirement | Status |
| :-: | :--- | :--- | :--- | :---: |
| 1 | **Final Android Application ID** | `com.emperorsmartsolutions.ludovibe` set across Android & Standalone (`overrideDefaultApplicationIdentifier: 1`) | Unique immutable Play Store package ID locked before Play Console upload | `TESTED` |
| 2 | **AAB Generation & Size Audit** | Signed Release `.aab` built & verified (`46.33 MB` / `48,578,666` B, `jar verified.`, R8 DEX keep rules verified, `< 150 MB` Play limit) | Measure installed device footprint & PSS RAM on ARM64 device during physical QA | `TESTED` (Device footprint `PENDING QA`) |
| 3 | **Upload Key & Keystore Backup** | External RSA 2048-bit PKCS12 upload keystore created outside Git (`C:\Users\SYSTEM3\.ess-keystores\ludovibe-upload.keystore`, alias `ludovibe_upload`), bound in `ProjectSettings.asset` without persisting passwords | Enroll in **Google Play App Signing**; back up keystore + credentials file to 2 encrypted offline/password-manager vaults — **NEVER commit to Git** | `TESTED` (Owner offline backup pending) |
| 4 | **Version Name & Code Strategy** | `bundleVersion: 1.0`, `AndroidBundleVersionCode: 1` | Adopt SemVer `MAJOR.MINOR.PATCH` (e.g., `1.0.0`) + strictly monotonic `AndroidBundleVersionCode` (`+1` per Play Console upload) | `IMPLEMENTED` |
| 5 | **Android Target SDK Compliance** | Explicit `AndroidTargetSdkVersion: 36` (Android 16; `minSdkVersion: 26`) | Satisfies Google Play API `35+` mandate; verify merged `AndroidManifest.xml` in final AAB | `TESTED` |
| 6 | **R8 Minification, Tapjacking & Symbols** | `AndroidMinifyRelease: 1`, `AndroidFilterTouchesWhenObscured: 1`, `Assets/Plugins/Android/proguard-user.txt` keeping `com.ludovibe.auth.**`, `androidx.credentials.**`, `googleid.**`, `UnityPlayer` | Upload native IL2CPP symbols (`symbols.zip`) to Play Console alongside Release AAB | `TESTED` (Release AAB smoke test pending) |
| 7 | **Privacy Policy & User Deletion Rights** | Complete Policy, Terms & Web Deletion drafts in `docs/PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md` + in-app `Settings → PRIVACY & TERMS` modal + `Profile → DELETE` permanent cloud/account deletion | Host public HTTPS URLs (`/privacy`, `/terms`, `/delete-account`) and paste into Play Console before submission | `PENDING QA` |
| 8 | **Google Play Data Safety Declaration** | Complete mapped declaration table documented in `docs/PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md` | Submit exact Data Safety form in Play Console matching v1.0 Free Play Edition | `PENDING QA` |
| 9 | **Ads & Content Rating Declarations** | **Free-Only v1 Edition:** zero Ad/IAP SDKs; all ad/IAP UI and `"BANNER AD SPACE"` hidden in Release (`FreeOnlyV1Mode` PlayMode + Release DLL verified) | Declare **"No, my app does not contain ads"** & **"No in-app purchases"** for v1.0; complete IARC questionnaire | `TESTED` (Console submission pending) |
| 10 | **Store Listing Visual Assets** | In-game art baked (`221` PNGs) + ASTC/SpriteAtlas V2 | Prepare `512×512` 32-bit PNG App Icon, `1024×500` Feature Graphic, 4–8 portrait Phone screenshots (`1080×1920`), 7"/10" Tablet screenshots, and short/full store descriptions | `PLANNED` |
| 11 | **Testing Tracks & Staged Rollout** | None published | Follow gated progression: **Internal Testing** (team devices) → **Closed Testing** (Google Play mandatory 12+ testers × 14 days for personal accounts / beta cohort) → **Production Staged Rollout** (`5% → 20% → 50% → 100%`, monitoring Crashlytics/ANR at each step) | `PLANNED` |

### 17.2 Windows x64 Standalone Distribution Checklist
- Final studio identifier `com.emperorsmartsolutions.ludovibe` configured (`TESTED`).
- Verified Release build (`D:\LudoVibe\Builds\Windows\LudoVibe-Release\LudoVibe.exe`, `0` errors) strips `OnlineDiagnosticsOverlay`, `SandboxAdService`, and `SandboxIapService` from `LudoVibe.Runtime.dll` (`TESTED`).
- Sign `LudoVibe.exe` with an Authenticode code-signing certificate prior to public desktop distribution to prevent Windows SmartScreen warnings (`PLANNED`).

---

## 18. Maintenance, Recovery, ADRs, QA Matrix & Operations

### 18.1 Real Multiplayer Cross-Network QA Matrix (`PENDING QA` — Canonical Registry `QA-MP-01`..`QA-MP-15`)

*Automated NGO loopback and two-peer UDP tests (`OnlineMultiplayerPlayModeTests`, `Phase9TwoPeerNgoPlayModeTests`) verify local transport behavior, NOT real-world internet Relay reliability. All 15 canonical scenarios below (synchronized verbatim with [MULTIPLAYER_QA_EXECUTION_MATRIX.md](file:///d:/LudoVibe/docs/multiplayer-audit/MULTIPLAYER_QA_EXECUTION_MATRIX.md)) remain `NOT EXECUTED` / `BLOCKED` on Unity Dashboard Relay provisioning + physical devices and are mandatory release gates before enabling public online rooms.*

| QA ID | Scenario | Device / Network Setup | Core Verification Criteria | Verifies Defects | Status |
| :---: | :--- | :--- | :--- | :--- | :---: |
| `QA-MP-01` | **Android ↔ Android Full 2P Match** | 2 Android phones on separate networks (Wi-Fi vs 4G/5G) | Room create/join, Ready, Start, captures, safe squares, Victory `"FRIENDLY"`, `0` coins/stats, zero unhandled exceptions/state corruption | `MP-001`, `MP-002`, `MP-004`, `MP-005`, `MP-006`, `MP-012`, `MP-014` | `BLOCKED` |
| `QA-MP-02` | **Android ↔ Windows Cross-Play (Both Host Directions)** | 1 Windows x64 PC + 1 Android phone (swap Host/Guest) | Clean Relay NAT traversal both ways, identical token coords, zero input lock | `MP-002`, `MP-005`, `MP-006`, `MP-009` | `BLOCKED` |
| `QA-MP-03` | **3-Player Human Match (Full Completion)** | 3 physical devices (mix Android/Windows) | `Red / Green / Yellow` seat assignment, Host Seat 0, unique lobby colors, full finish + rankings | `MP-004`, `MP-009`, `MP-015` | `BLOCKED` |
| `QA-MP-04` | **4-Player Human Match (Full Completion)** | 4 physical devices | All 4 colors (`Red/Green/Yellow/Blue`), simultaneous multi-capture & safe stacking, identical final ranking | `MP-004`, `MP-009`, `MP-015` | `BLOCKED` |
| `QA-MP-05` | **Wi-Fi ↔ Mobile Data Handoff** | Guest phone switches Wi-Fi OFF → 4G/5G mid-match | Host-authoritative grace timestamp, `RECONNECTING` banner, respawned authority rebind + rotated nonce + `SnapshotSync` | `MP-001`, `MP-006`, `MP-008`, `MP-010` | `BLOCKED` |
| `QA-MP-06` | **High Latency (`200–400ms` RTT)** | Network conditioner `200–400ms` RTT | Pending-ACK lock prevents duplicate RPCs, `TurnTimer` vs heartbeat independent, late commands rejected cleanly | `MP-001`, `MP-012`, `MP-013`, `MP-014` | `BLOCKED` |
| `QA-MP-07` | **Packet Loss (`5–10%` Drop)** | Network conditioner `5–10%` loss | NGO reliable delivery + sequence-gap & `StateHash` mismatch auto-trigger `SnapshotSync` | `MP-011`, `MP-014` | `BLOCKED` |
| `QA-MP-08` | **Guest Disconnect (`>30s` Bot Takeover → Reclaim)** | Guest Airplane Mode `45s`, then reconnect | Separate timestamps for disconnect, 30s takeover (`[BOT]`), paced bot turns, reconnect, seat reclaim + snapshot | `MP-003`, `MP-006`, `MP-008`, `MP-010` | `BLOCKED` |
| `QA-MP-09` | **Host Disconnect / Force-Kill Safe Abort** | Force-kill Host process mid-match | Guests detect transport loss locally, open `ShowAbortModal`, Back key dismisses safely (no Settings modal), `0` false Victory / `0` coins | `MP-001`, `MP-007` | `BLOCKED` |
| `QA-MP-10` | **Room Lifecycle (Invalid / Expired / Full / Locked)** | 3rd device tests bad/expired/full/in-progress room codes + host pre-match leave | Clean `RoomJoinErrorKind` errors, Guest exits dead pre-match lobby on host leave, non-seated joiner blocked | `MP-006`, `MP-007`, `MP-010`, `MP-015` | `BLOCKED` |
| `QA-MP-11` | **Rapid Multi-Tap & Out-of-Turn Spam** | Rapidly tap Dice/Tokens/Emojis + out-of-turn inputs | `_awaitingOnlineAck` lock sends 1 RPC; server rate-limiter throttles floods; 1 emoji bubble/seat cap | `MP-010`, `MP-013` | `BLOCKED` |
| `QA-MP-12` | **Network Interruption Mid-Animation** | Trigger dev `"SIM DROP (QA-12)"` mid-dice-tumble & mid-token-hop | Reconnect `SnapshotSync` runs `ForceReconstructVisuals()`, clears queue, zero stuck `_isAnimating` lock | `MP-004`, `MP-008`, `MP-016` | `BLOCKED` |
| `QA-MP-13` | **Repeated Reconnect Stability (3× Same Guest)** | Disconnect & reconnect same guest 3× (own turn + host turn) | Same seat `Yellow` retained across all 3 cycles, rotated single-use nonce, zero duplicate subscriptions | `MP-006`, `MP-008`, `MP-010` | `BLOCKED` |
| `QA-MP-14` | **Simultaneous Multi-Guest Disconnection (3P)** | Disconnect both guests simultaneously in 3P match, then reconnect both | Host ticks both grace timers independently (no mid-loop abort), independent seat recovery without clobbering | `MP-003`, `MP-008`, `MP-010` | `BLOCKED` |
| `QA-MP-15` | **Long-Duration 4P Stability (`≥30 min`)** | 4 physical devices, complete `≥30m` match with captures/sixes | Zero memory freezes, bounded animation queue & emoji pool, zero `StateHash` divergence | `MP-001`, `MP-004`, `MP-014`, `MP-016` | `BLOCKED` |

---

### 18.2 Architecture Decision Records (ADRs)

| ADR ID | Date | Decision | Context & Rationale | Trade-Offs / Consequences | Status |
| :---: | :---: | :--- | :--- | :--- | :---: |
| `ADR-001` | `2026-12-12` | **Pure C# Atomic Gameplay Engines** (`LudoEngine`, `SnakeLadderEngine`) | Decouple rules, geometry, and state mutation from Unity `MonoBehaviour` and animation coroutines. | Enables 215 fast deterministic EditMode unit tests and prevents mid-animation state corruption; requires views to animate from returned result paths. | `TESTED` |
| `ADR-002` | `2026-12-12` | **Baked `Main.unity` UI + Runtime `OnlineRoomOverlay`** | Bake 5 screens and `221` sprites into `Main.unity` for WYSIWYG Edit Mode editing, while spawning `OnlineRoomOverlay` and `NetworkManager` dynamically at runtime. | Zero scene merge conflicts or risk of breaking baked UI during Phase 8 online integration; online overlay cannot be visually previewed in Edit Mode without entering Play Mode. | `TESTED` |
| `ADR-003` | `2026-12-14` | **Host-Authoritative NGO + UGS Relay Restricted to Zero-Economy Private Rooms** | Ship playable 2–4P private friendly Ludo without running paid dedicated server infrastructure in v1. | Zero server hosting cost and fast delivery; **host is untrusted** and host disconnect aborts the match, strictly prohibiting coin stakes or leaderboards until dedicated servers are built. | `PENDING QA` |
| `ADR-004` | `2026-12-12` | **Compile-Time Fail-Closed Ad & IAP Providers in Release** | Guard `SandboxAdService`/`SandboxIapService` inside `#if UNITY_EDITOR || DEBUG` so Release builds always bind `Unavailable*` until real SDKs are wired. | Eliminates risk of shipping free infinite-coin mock buttons to Play Store; requires concrete SDK integration before monetization goes live. | `TESTED` |
| `ADR-005` | `2026-12-12` | **Deterministic Per-Field Cloud Save Merge** (`MergeSaveData`) | Union unlocked cosmetics/transactions, take max monotonic stats/expiries, and take mutable balance/prefs from highest `(SaveRevision, LastUpdatedUtcTicks)`. | Prevents accidental loss of unlocked skins during multi-device offline play; does not defend against intentional rooted-device `SaveRevision` spoofing until server wallet migration. | `TESTED` |
| `ADR-006` | `2026-12-12` | **Procedural Zero-Asset PCM Audio Engine** (`SfxManager`) | Synthesize both music loops and all 20 SFX clips mathematically at runtime. | Zero audio binary bloat (`0 MB` on disk) and zero licensing risk; adds ~`4–5 MB` runtime PCM RAM and brief startup CPU cost on `Awake()`. | `TESTED` |
| `ADR-007` | `2026-12-12` | **Fail-Open `liveops_enabled` Kill Switch** | Default `LiveOps.IsEnabledAsync()` to `true` when offline or when Remote Config is unreachable. | Ensures UGS outages never break core app features; emergency shutdown requires active connectivity on client boot/focus to take effect. | `TESTED` |
| `ADR-008` | `2026-12-12` | **Offline Virtual Wallet vs. Future Server Wallet Boundary** | Keep v1 coins strictly offline virtual progression with local escrow/idempotency; defer server ledger to paid/competitive milestone. | Keeps v1 lightweight and 100% playable offline; explicitly not tamper-proof and must not be reused for real-money competitive wagering. | `IMPLEMENTED` |

---

### 18.3 Phase History & Git Changelog

| Date (`+05:30`) | Commit | Phase / Milestone Summary |
| :---: | :---: | :--- |
| `2026-12-12` | `8bbf7ea` | Initial Unity 6 URP 2D baseline + TextMeshPro Essentials. |
| `2026-12-12` | `142b835` – `043c61c` | Core implementation of Ludo, Snake & Ladder, Lobby/Inventory/Shop/LiveOps, and domain-reload null hardening. |
| `2026-12-12` | `2aa9613` – `396b3ce` | 1:1 UI polish across 5 screens & 13 modals, Edit Mode baking (`221` PNGs), 60fps dice/hop motion, and glossy 3D upgrades for nav icons, meta icons, mode cards, all 18 token skins (72 sprites), and 5 dice skins (30 sprites). |
| `2026-12-12` | `577d7b6` | **Phases 1–6 Hardening:** Atomic engines, multi-tier Bot AI, match transactions, Cloud Save merge, authoritative multiplayer core (`203` automated tests). |
| `2026-12-12` | `3001ba2` | **Phase 7.1 Offline Beta Hardening:** Fail-closed Release Ad/IAP, verified `GET +500` + 15m cooldown, startup match recovery, LiveOps modal gating, UGS test isolation (`+13` regression tests). |
| `2026-12-12` | `4bb056e` – `0de9fe3` | Free Practice Mode + PlayMode `PlayerPrefs` quit isolation; synthesized Lobby/Gameplay PCM music and 20-cue polyphonic SFX. |
| `2026-12-14` | `d59cdf8` – `01d5cd8` | **Phase 8 Online Multiplayer Complete:** NGO `2.14.0` + UGS Multiplayer `2.4.1` + Relay wiring, `OnlineRoomOverlay`, Android/Windows Release builds, `245/245` EditMode & PlayMode tests + `PHASE_8_ONLINE_MULTIPLAYER_IMPLEMENTATION_REPORT.md`. |
| `2026-12-17` | `fe1b708` – `a3fd59d` | Added `LudoDisplay SDF` font asset & project settings updates; added cross-device QA checklist to Phase 8 report. |
| `2026-12-18` | `d297d8a` | **Phase 9 & 10A Complete:** Resolved all 17 multiplayer defects (`MP-001`–`MP-017`) with two-peer NGO tests, re-linked Unity Cloud to `emperorsmartsolutions` (`8946862a-0fd6-4685-a1f7-f493817af275`) with live Auth + Google IdP + Cloud Save + Relay + Sessions, and implemented real Google OAuth 2.0 + Guest Sign-In + Delete Account (`275/275` tests). |
| `2026-12-18` | *Phase 11 WT* | **Phase 11 Android Store Identity, Native Google Bridge, Performance & Free-Only v1 Complete:** Final package ID `com.emperorsmartsolutions.ludovibe`, external upload keystore, GCP Android Upload + Debug OAuth clients (`Testing`), native Android `GoogleSignInBridge.java` + `mainTemplate.gradle` + `proguard-user.txt`, Target API `36`, `60 FPS` lock, `221` Android ASTC overrides + `2` V2 SpriteAtlases (`220` sprites), R8 + Tapjacking ON, `3` null URP volume slots removed, Free-Only v1 UI gate + in-app Privacy & Terms modal, `PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md`, Windows Dev + Release builds verified (`278/278` tests). |

---

### 18.4 Known Issues & Technical Debt Register

| Issue ID | Severity | Area | Verified Finding | Recommended Resolution & Verification | Status |
| :---: | :---: | :--- | :--- | :--- | :---: |
| `KI-001` | **P0** | UGS / Relay | ~~Legacy `4514b9a4-...` project unverified.~~ **RESOLVED (`2026-12-18`):** Re-linked to `emperorsmartsolutions` / `LudoVibe` (`8946862a-0fd6-4685-a1f7-f493817af275`, `production` env) with Auth, Google IdP, Cloud Save, Relay & Sessions verified active in Unity Dashboard. | Complete live cross-device Relay smoke tests (`KI-002`). | `TESTED` |
| `KI-002` | **P0** | Online & Auth QA | `0` physical Android devices attached; cross-network Android ↔ Windows Relay gameplay (`QA-MP-01`..`QA-MP-15`) and physical Android Credential Manager Google Sign-In unexecuted. | Execute `QA-MP-01`..`QA-MP-15` + Android Google Sign-In QA on real phones and archive logs/screenshots; keep GCP OAuth Audience in `Testing` until verified. | `BLOCKED` |
| `KI-003` | **P0** | Store Config | ~~Default `com.DefaultCompany.2D-URP`, no keystore, Auto Target SDK.~~ **RESOLVED (`2026-12-18`):** Final ID `com.emperorsmartsolutions.ludovibe`, external upload keystore (`ludovibe-upload.keystore`), Target API `36`, R8 & Tapjacking ON. | Host public HTTPS Privacy/Deletion URLs, measure signed `.aab` + installed size, and upload Play Store graphics. | `PENDING QA` |
| `KI-004` | **P2** | URP Rendering | ~~`LudoVibeVolumeProfile.asset` had 3 null component slots.~~ **RESOLVED (`2026-12-18`):** Cleared to `components: []` (`0` warnings). | Closed. | `TESTED` |
| `KI-005` | **P1** | Monetization | **Decision Locked (`2026-12-18`):** Shipping v1.0 as **Free-Only Edition** (all dead ad/IAP buttons and `"BANNER AD SPACE"` hidden in Release; `FreeOnlyV1Mode` test + Release DLL verified). | Integrate AdMob + UMP consent + Unity IAP with server receipt verification in v1.1+. | `TESTED` (v1 Free Play) / `PLANNED` (v1.1 Ads+IAP) |
| `KI-006` | **P1** | Android Performance | ~~`Application.targetFrameRate` unset.~~ **RESOLVED (`2026-12-18`):** `LudoVibeApp.ApplyFrameRatePolicy()` sets `vSyncCount = 0`, `targetFrameRate = 60` (`FrameRatePolicy_Targets60FpsOnStartup` passing). | Verify sustained `60 FPS` and thermal profile on physical Android hardware. | `PENDING QA` |
| `KI-007` | **P1** | Texture Memory | ~~221 PNGs imported uncompressed on Android.~~ **RESOLVED (`2026-12-18`):** Applied Android ASTC overrides (`213 × ASTC_4x4`, `8 × ASTC_6x6`) + `IPreprocessBuildWithReport` SpriteAtlas V2 (`220` sprites across Gameplay & UI atlases, `canBind=True`). | Measure actual PSS RAM reduction on physical Android device. | `PENDING QA` |
| `KI-008` | **P1** | Observability | `GameplayAnalytics` buffers 6 events in RAM only (`200` max); no cloud telemetry or Crashlytics integration; no CI pipeline. | Wire Firebase Crashlytics + cloud analytics sink + GitHub Actions / Unity Build Automation test runner. | `PLANNED` |
| `KI-009` | **P2** | Android Hardening | ~~R8 & tapjacking off.~~ **RESOLVED (`2026-12-18`):** `AndroidMinifyRelease: 1` (with `proguard-user.txt`) and `AndroidFilterTouchesWhenObscured: 1` enabled. | Smoke-test R8-minified Release AAB on physical Android to verify zero reflection stripping. | `PENDING QA` |

---

### 18.5 Maintenance, Backups & Disaster Recovery Operations

#### Backup & Asset Continuity Policy
- **Source Control:** Primary Git repository + tagged release commits (`v1.0.0`, etc.); never commit `Library/`, `Temp/`, `Builds/`, or keystores.
- **Android Upload Keystore:** Stored in at least two independent encrypted locations (enterprise password vault + encrypted offline hardware backup) with verified restore test; losing an upload key requires Google Play Console key-reset intervention (48h+ delay).
- **UGS Configuration Snapshot:** Export Remote Config JSON, Cloud Save schema notes, and Relay/Auth settings per release tag so environments (`development`, `staging`, `production`) remain reproducible.

#### Rollback & Recovery Procedures
- **LiveOps / Event Defect (No Binary Update):** Set `liveops_enabled = false` in Unity Dashboard Remote Config → takes effect on next client startup/focus.
- **Bad Store Release (Play Console):** Halt staged rollout immediately (`<= 5%` or `20%` stage) in Play Console; ship hotfix with incremented `AndroidBundleVersionCode` and fixed patch version.
- **Corrupted Local Save or Match Recovery:**
  - `GameStateManager.LoadLocal()` catches corrupt JSON exceptions and falls back safely to sanitized defaults before merging with UGS Cloud Save.
  - `MatchRecoveryManager.ValidateRecord()` + `EvaluateMatchRecovery()` automatically abandons corrupt active snapshots cleanly without duplicating coins or trapping players on a broken board.

#### Operational Incident Severity & Response SLAs (`PLANNED` Production Operations)

| Severity | Examples | Target Ack | Target Mitigation | Escalation Action |
| :---: | :--- | :---: | :---: | :--- |
| **SEV-1 (Critical)** | Crash-on-launch `> 2%`, broken IAP delivery/double-charge, active exploit/account compromise | `15 min` | `< 2 hours` | Halt Play rollout, trigger `liveops_enabled = false`, notify engineering lead & store ops |
| **SEV-2 (High)** | UGS Relay outage preventing online rooms, Cloud Save sync failure, ANR spike `> 0.47%` | `1 hour` | `< 8 hours` | Verify Unity Status page, post in-app/store notice, prepare hotfix if client-side |
| **SEV-3 (Medium)** | Non-blocking UI overlap on specific aspect ratio, minor audio glitch, single-skin visual defect | `1 business day` | Next scheduled patch | Log in Known Issues with reproduction steps & device model |
| **SEV-4 (Low)** | Copy polish, minor cosmetic tweaks, non-critical tech debt | Backlog triage | Planned milestone | Track in milestone roadmap |
