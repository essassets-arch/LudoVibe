# LUDORA — Centralized Advertisement Network & Management Architecture

**Audit Date:** `2026-12-22`  
**Scope:** Audit of current AdMob + Unity Ads Android/iOS implementation and exact Phase B target architecture for centralized management.

---

## 1. Current Architecture Audit (Observed Gaps)

### 1.1 Current Call Graph (Fragmented)
```text
LobbyScreenView / ShopScreenView / InventoryScreenView / ModalManager
        │
        ├── Direct calls to _app.Ads.IsRewardedReady(...) & ShowRewardedVerified(...)   [ModalManager: 3 sites]
        ├── Direct #if UNITY_ANDROID casts to (Ads is AdMobMediatedAdService)           [LudoVibeApp: 6 sites]
        ├── Duplicate progress/idempotency logic across 8 methods                       [LudoVibeApp + ModalManager]
        └── AdMobMediatedAdService (MonoBehaviour)
                ├── Android JNI -> LudoraAdsBridge.java  (AdMob 25.5.0 + UMP 4.0.0 + Unity Ads 4.22.0)
                └── iOS P/Invoke -> LudoraIosAdsBridge.mm (AdMob + UMP + ATT + Unity Ads)
```

### 1.2 Concrete Network Integration Findings

| Finding ID | Platform / File | Class / Method | Observed Defect | Severity | Recommended Fix |
| :--- | :--- | :--- | :--- | :---: | :--- |
| **`NET-001`** | Android (`LudoraAdsBridge.java.txt:216, 226, 265, 332, 475`) & iOS (`LudoraIosAdsBridge.mm:165, 224`) | `onConsentResolved`, `preloadInterstitial`, `preloadRewarded` | **Simultaneous dual-network loading:** Every init and every post-show calls BOTH AdMob `.load(...)` AND `UnityAds.load(...)` simultaneously. Loaded-but-unshown Unity Ads placements depress Unity Ads show-rate and eCPM. | **HIGH** | Load **AdMob primary first**. Trigger `UnityAds.load(...)` on-demand ONLY when AdMob fails to load (`onAdFailedToLoad`), fails to show (`onAdFailedToShowFullScreenContent`), or AdMob unit ID is empty. |
| **`NET-002`** | Android (`LudoraAdsBridge.java.txt:707, 811`) | `setBannerVisible`, `showUnityFallbackBanner` | **Static View / Activity Context Leak:** `sBannerView` and `sUnityBannerView` are `static` references bound to the first `Activity`. If Android recreates the Activity, banners remain attached to the old Activity and vanish. | **HIGH** | Track `WeakReference<Activity> sBannerActivityRef`; if `sBannerView != null && sBannerActivityRef.get() != activity`, destroy/detach old views before creating fresh views on the live `Activity`. |
| **`NET-003`** | Android (`LudoraAdsBridge.java.txt:139, 159`) | `initializeWithConsent` | **Offline UMP Lockout:** If `requestConsentInfoUpdate` fails due to no network on launch, `sConsentFlowStarted` stays `true` forever; reconnecting never retries UMP. | **HIGH** | Set `sConsentFlowStarted = false` inside `requestError` when `!canRequestAds`, and expose `retryConsentIfNeeded(Activity)` called on `OnApplicationFocus(true)`. |
| **`NET-004`** | Android (`LudoraAdsBridge.java.txt:606, 650`) & iOS (`LudoraIosAdsBridge.mm:289`) | `showRewarded`, `tryShowUnityRewardedOnUiThread` | **Client-Generated Token & Missing SSV Metadata:** Uses local `UUID.randomUUID()` with no `ServerSideVerificationOptions` (`userId` / `customData`) and no native callback for `ad_request` / `ad_loaded` / `ad_load_failed` / `ad_network_fallback`. | **MEDIUM** | Pass `requestNonce` from C# into `showRewarded(activity, placement, requestNonce, ssvUserId)`, set `ServerSideVerificationOptions` on AdMob `RewardedAd`, and emit structured JSON lifecycle events back to C#. |
| **`NET-005`** | iOS (`LudoraIosAdsBridge.mm:196-247, 375-384`) | `preloadInterstitial`, `preloadRewarded`, `didFailToPresent...`, `setBannerVisible:` | **iOS Fallback & Retry Parity Gap:** Missing exponential backoff retries (`5s→15s→30s→60s`), missing Unity fallback on AdMob present failure, missing `fullScreenShowing` banner guard, and missing `UnityAds.setUserConsent`. | **MEDIUM** | Bring `LudoraIosAdsBridge.mm` to full parity with Android `LudoraAdsBridge.java.txt`. |
| **`NET-006`** | Shared (`AdMobMediatedAdService.cs:339-388`) | `TryShowPostMatchInterstitial` | **No Rewarded Show Watchdog:** Interstitial has a 4s watchdog if native never calls back, whereas `_pendingRewardCallback` has **no timeout watchdog** (if native SDK drops a callback, all future rewarded ads stay permanently locked by `_pendingRewardCallback != null`!). | **HIGH** | Add a 10s show-start watchdog for Rewarded ads (canceled immediately when `OnRewardedStarted` fires) so `_pendingRewardCallback` can never deadlock. |
| **`NET-007`** | Shared (`LudoVibeApp.cs:718-747`) | `SyncBannerForCurrentScreen`, `TryShowModalExitInterstitial`, `WarmupPostMatchInterstitial` | **Platform `#if` Concrete-Type Casts:** `LudoVibeApp` casts `Ads is AdMobMediatedAdService` directly, bypassing `IAdService` and preventing automated testing of Banner/Interstitial policy in Editor/PlayMode. | **HIGH** | Route all Banner/Interstitial/Rewarded calls through `AdManager` + `IAdNetworkAdapter` (zero concrete SDK casts in `LudoVibeApp` or UI). |

---

## 2. Target Centralized Architecture (Phase B Design)

```text
UI Screens & Modals (Lobby / Shop / Inventory / ModalManager / Victory)
        │  (ONLY calls LudoVibeApp.AdsManager — zero direct SDK or concrete-type access)
        ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                            AdManager (Single Facade)                    │
│  • RequestBannerSync(screen, runState, forceUpdate)                     │
│  • RequestInterstitial(placementId, onCompleted)                        │
│  • RequestRewarded(placementId, onResult)                               │
│  • WarmupForGameplay() / OnAppFocus() / Tick(utcNow)                    │
└──────┬──────────────┬─────────────────┬──────────────────┬──────────────┘
       │              │                 │                  │
       ▼              ▼                 ▼                  ▼
┌──────────────┐ ┌──────────────┐ ┌───────────────┐ ┌────────────────────┐
│AdPlacement   │ │AdPolicyEngine│ │AdNetworkRouter│ │Monetization        │
│Registry      │ │              │ │               │ │Analytics           │
│• All 14 Rew  │ │• Build mode  │ │• Primary:     │ │• All 14 required   │
│• 1 Banner    │ │• Global flag │ │  AdMob        │ │  events            │
│• 8 Inter     │ │• No-Ads UTC  │ │• Fallback:    │ │• PII-stripped      │
│• Immutable   │ │• Screen/State│ │  Unity Ads    │ │• Real operational  │
│  definitions │ │• Cooldown +  │ │• Fail-closed  │ │  counters (no fake │
│              │ │  post-reward │ │  Unavailable  │ │  eCPM / revenue)   │
│              │ │  grace window│ │• Editor/Dev   │ │                    │
│              │ │• Consent gate│ │  Sandbox      │ │                    │
└──────────────┘ └──────────────┘ └───────┬───────┘ └────────────────────┘
                                          │
                                          ▼
                               ┌─────────────────────┐
                               │RewardVerification   │
                               │Service              │
                               │• Nonce binding      │
                               │• Placement binding  │
                               │• Single-use ledger  │
                               │• Replay/dup block   │
                               │• SSV payload hook   │
                               └─────────────────────┘
                                          │
                                          ▼
                        ┌────────────────────────────────────┐
                        │  NoAdsEntitlementService (UTC)     │
                        │  • Additive stacking               │
                        │  • Corrupt-tick clamping           │
                        │  • Cloud Save safe merge           │
                        │  • Live mid-session expiry watcher │
                        └────────────────────────────────────┘
```

### 2.1 Component Ownership & File Placement (`Assets/Scripts/LudoVibe/Monetization/`)
1. `AdPlacementRegistry.cs` — Single immutable catalog of every Banner, Interstitial, and Rewarded placement (`14` Rewarded + `1` Banner + `8` Interstitial) with metadata, ad counts, progress keys, and screen allowlists.
2. `AdPolicyEngine.cs` — Pure, stateless, 100% unit-testable policy evaluator (`EvaluateBanner(...)`, `EvaluateInterstitial(...)`, `EvaluateRewarded(...)`) returning explicit `AdPolicyDecision { Allowed, BlockReason }`.
3. `NoAdsEntitlementService.cs` — Authoritative UTC No-Ads manager with additive stacking, max-horizon corruption clamping, Cloud Save safety, and live `Activated` / `Expired` events.
4. `RewardVerificationService.cs` — Single verified reward transaction gateway binding `(requestNonce, placementId, network, token)` to `GameStateManager.RecordTransactionId`, rejecting duplicates/replays/empty tokens, and recording `reward_verified` / `reward_granted` / `reward_rejected`.
5. `AdNetworkRouter.cs` — Wraps `IAdService` + `IAdNetworkAdapter` (`AdMobMediatedAdService`, `UnavailableAdService`, `SandboxAdService`), tracks active network (`admob` vs `unity_fallback`), handles show-start watchdogs, and prevents overlapping fullscreen shows.
6. `MonetizationAnalytics.cs` — Emits all 14 standardized events through `GameplayAnalytics` (which forwards consent-gated to `FirebaseAnalyticsService`) and exposes a real-time `MonetizationOperationalSummary` snapshot.
7. `AdManager.cs` — Single facade owned by `LudoVibeApp` (implementing `IAdService` for full backward compatibility with existing tests while exposing full centralized Banner/Interstitial/Rewarded/Entitlement/Analytics orchestration).

### 2.2 Dual-Layer Fallback Flow (Zero Wasted Parallel Loads)
1. **Startup (after UMP `canRequestAds == true`):**
   - Initialize `MobileAds` (includes Unity Ads Mediation Adapter `4.22.0.0`) AND initialize `UnityAds` SDK (`UnityAds.initialize`) so it is warm without prematurely calling `UnityAds.load(...)`.
   - Load **AdMob Primary** Interstitial, Rewarded, and (if on menu screen) Adaptive Banner.
2. **Primary Success Path:**
   - AdMob fills and displays (either Google demand or server-side AdMob Mediation → Unity Ads). Unity Ads direct fallback does NOT waste a parallel load request.
3. **Automatic Direct Fallback Path:**
   - If AdMob `onAdFailedToLoad` OR `onAdFailedToShowFullScreenContent` fires:
     - Emit `ad_load_failed` / `ad_network_fallback` (`from=admob, to=unity_fallback`).
     - Immediately trigger `UnityAds.load(BP_*_Android)` (or show immediately if already cached from a prior AdMob failure) while AdMob backs off exponentially (`5s → 15s → 30s → 60s`).
4. **Both Networks Unavailable:**
   - Fail closed cleanly: emit `ad_load_failed` (`network=all`), invoke completion callback cleanly (zero UI hang, zero interstitial cooldown consumed, zero reward granted), and retry on backoff / next menu transition.
