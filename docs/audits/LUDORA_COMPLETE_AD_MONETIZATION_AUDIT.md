# LUDORA — Complete Advertisement Monetization Audit (Phase A — Read-Only)

**Audit Date:** `2026-12-22`  
**Audit Mode:** **READ-ONLY** (zero source code, scene, asset, Gradle, manifest, or dashboard modifications performed)  
**Unity Project:** `D:\LudoVibe` (Unity `6000.6.11f1`, Application ID `com.emperorsmartsolutions.ludora`)  
**Current Version in `ProjectSettings.asset`:** `1.0.5` (`AndroidBundleVersionCode: 6`)  
**Current Binaries on Disk:**
- `Builds/Android/LUDORA-Release.aab` — `57,082,346` B (`54.44 MB`, `2026-12-21 18:01:59`, `jarsigner -verify` = **`jar verified.`**)
- `Builds/Android/LUDORA-Dev.apk` — `97,239,945` B (`92.74 MB`, `2026-12-21 15:01:44`)

---

## 1. Executive Summary & Resolution of Configuration Conflict

### 1.1 Resolving the Free-Only vs. Live-Ads Configuration Conflict
An explicit conflict existed between earlier `2026-12-21 13:36` compliance reports and the current codebase/documentation. Forensic inspection confirms the exact chronology:

| Timestamp | State | Evidence Verified on Disk |
| :--- | :--- | :--- |
| `2026-12-21 13:36` | **Free-Only Release (`v1.0.3 vc4`)** | `LUDORA_RELEASE_AAB_MANIFEST_VERIFICATION.md` recorded a `51.03 MB` Free-Only AAB with `debugImplementation` ad SDKs and `tools:node="remove"` for `AD_ID`. |
| `2026-12-21 15:12` | **Switched to Live Ads Release (`v1.0.3 vc4` → `v1.0.5 vc6`)** | Owner supplied live AdMob (`ca-app-pub-9661048212416719~9957609312`) + Unity Ads fallback (`800546376`) IDs. `LudoraMonetizationConfig.asset` flipped `EnableAdsInRelease: 1`, `mainTemplate.gradle` moved all 4 ad SDKs to `implementation`, `proguard-user.txt` added R8 keep rules, and `LUDORA-Release.aab` was rebuilt (`57.08 MB`, `v1.0.5 vc6`). |
| `2026-12-22 14:27` | **Current Target Product Policy** | **Live Ad-Based Android Release (`EnableAdsInRelease = true`, `IsIapEnabled = false`)** with owner directive **"make all ad based get"** (all store/offer `GET` actions powered by verified Rewarded Ads, zero fake real-money IAP, dual-layer AdMob primary + Unity Ads fallback, iOS ads fail-closed until iOS IDs are supplied). |

> **Current Ground Truth in Repo & Binary:**
> - `Assets/Resources/LudoraMonetizationConfig.asset`: `EnableAdsInRelease = 1`, `UseTestAdsInDevelopmentBuilds = 1`, `EnableGoogleAnalytics = 1`, `IosEnableAdsInRelease = 0`, `InterstitialCooldownSeconds = 45`, `DisableInterstitialCooldownInDevelopment = 1`.
> - `Library/Bee/Android/Prj/IL2CPP/Gradle/launcher/build/intermediates/bundle_manifest/release/processApplicationManifestReleaseForBundle/AndroidManifest.xml` (`v1.0.5 vc6`, `565` lines): contains `com.google.android.gms.ads.APPLICATION_ID = "ca-app-pub-9661048212416719~9957609312"`, `AD_ID`, `ACCESS_ADSERVICES_*`, `MobileAdsInitProvider`, `AdsSdkInitializer`, `firebase_analytics_collection_enabled = "false"`, and `ESSFirebaseMessagingService`.
> - `unityLibrary/src/main/java/com/ludovibe/ads/LudoraAdsBridge.java` = **PRESENT** (`BRIDGE_MAIN=True`, `BRIDGE_DEBUG=False`).

---

## 2. Master Audit Findings Table (Every Finding With Required Evidence)

### `AUD-001` — First-Launch Privacy Overlay Falsely Claims "Zero Third-Party Ads" in Live-Ads Release
- **File path:** `Assets/Scripts/LudoVibe/UI/PrivacyConsentOverlay.cs`
- **Actual class / method:** `PrivacyConsentOverlay.Build(RectTransform portraitViewport)` (line 66)
- **Observed behavior:** Hardcodes user-facing disclosure: `"• Free Play Edition has zero third-party ads or ad tracking."` unconditionally, even when `LudoraMonetizationConfig.EnableAdsInRelease == true` and AdMob + Unity Ads are active in Release.
- **Expected behavior:** First-launch privacy copy must dynamically reflect the active runtime ad mode (accurate plain-language disclosure when ads are active; Free-Play copy only when `!IsAdsEnabled`), and avoid referencing internal build terms.
- **Severity:** **CRITICAL** (Google Play Store User Data & Misrepresentation Policy risk)
- **Evidence:** `PrivacyConsentOverlay.cs:64-68` literal string `bodyCopy` vs `LudoraMonetizationConfig.asset:13` (`EnableAdsInRelease: 1`) and merged Release manifest (`APPLICATION_ID` + `AD_ID` present).
- **Recommended correction:** Dynamically build the bullet text in `PrivacyConsentOverlay.Open()` / `BindRuntime()` based on `_app.IsAdsEnabled`, accurately explaining that gameplay analytics are optional and separate from advertising privacy choices (managed via UMP / Ad Privacy Options).
- **Regression test:** `PrivacyConsentOverlay_CopyMatchesActiveAdMode_NeverClaimsZeroAdsWhenAdsEnabled()` (PlayMode).

---

### `AUD-002` — Reward Verification Relies Solely on Client-Generated UUID (No Server-Side Proof)
- **File path:** `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt`, `Assets/Plugins/iOS/LudoraIosAdsBridge.mm`, `Assets/Scripts/LudoVibe/Core/GameStateManager.cs`
- **Actual class / method:** `LudoraAdsBridge.showRewarded` (line 606), `tryShowUnityRewardedOnUiThread` (line 650), `LudoraIosAdsController.showRewarded:` (line 289), `GameStateManager.RecordTransactionId` (line 425)
- **Observed behavior:** Native bridges generate `UUID.randomUUID()` locally inside the client process and return it as `VerificationToken`. `GameStateManager` checks uniqueness inside a bounded 96-entry local `PlayerPrefs` list (`CompletedTransactionIds`). Neither AdMob Server-Side Verification (`ServerSideVerificationOptions`) nor Unity Ads S2S callback validation is configured.
- **Expected behavior:** All rewards must flow through a centralized `RewardVerificationService` that enforces placement binding, non-empty provider signature/token format, single-use replay protection, monotonic nonce validation, and optional server-side SSV hook (`userId` + `customData` = `nonce|placement`). Where no backend wallet server exists for offline virtual coins, the exact client-only security boundary must be explicitly documented and fail closed on missing/malformed tokens.
- **Severity:** **CRITICAL** (Security architecture transparency & anti-replay hardening — see `LUDORA_REWARD_VERIFICATION_AUDIT.md`)
- **Evidence:** `LudoraAdsBridge.java.txt:606`: `sActiveRewardToken = UUID.randomUUID().toString().replace("-", "");`; zero occurrences of `ServerSideVerificationOptions` in repo.
- **Recommended correction:** Introduce `RewardVerificationService` binding `(placementId, requestNonce, network, providerToken)` with strict one-time consumption, replay rejection, and SSV `customData` metadata passthrough ready for future server-authoritative wallet upgrades.
- **Regression test:** `RewardVerificationService_RejectsMissingMismatchedOrReplayedTokensAcrossAll12Placements()` (EditMode).

---

### `AUD-003` — Fragmented Ad Orchestration Across UI & App Entry Points (No Central `AdManager` / `AdPolicyEngine`)
- **File path:** `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`, `Assets/Scripts/LudoVibe/UI/ModalManager.cs`, `Assets/Scripts/LudoVibe/UI/ShopScreenView.cs`, `Assets/Scripts/LudoVibe/UI/InventoryScreenView.cs`, `Assets/Scripts/LudoVibe/UI/LobbyScreenView.cs`
- **Actual class / method:** `LudoVibeApp.Awake` (lines 160–194), `SyncBannerForCurrentScreen` (722), `TryShowModalExitInterstitial` (730), `WarmupPostMatchInterstitial` (742), `RunWithButtonClickInterstitial` (842), `ClaimFreeShopCoins` / `WatchCoinPackTierProgress` / `WatchNoAdsProgress` / `WatchNoAdsTierProgress` / `WatchChristmasSaleProgress` (1462–1675); `ModalManager.OpenRewardRush` (577), `OpenItemPreview` (1046), `OpenVictory` (1770)
- **Observed behavior:** Ad policy checks, platform `#if` casts (`Ads is AdMobMediatedAdService`), ad progress keys, idempotency prefix formatting, and reward grants are duplicated across 12+ methods in `LudoVibeApp` and `ModalManager`. Direct concrete-type casts prevent unit/PlayMode testing of Interstitial and Banner policy rules.
- **Expected behavior:** Single centralized pipeline: `IAdService` → `AdManager` → `AdPolicyEngine` → `AdNetworkRouter` → `RewardVerificationService` → `AdPlacementRegistry` → `MonetizationAnalytics`. Zero UI screens cast to concrete SDK classes or construct ad idempotency keys directly.
- **Severity:** **HIGH** (Maintainability, testability, and policy-drift risk)
- **Evidence:** `LudoVibeApp.cs` has 6 separate `#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR` blocks casting `Ads is AdMobMediatedAdService`; `ModalManager.cs` directly calls `_app.Ads.IsRewardedReady(...)` and `_app.Ads.ShowRewardedVerified(...)` in 3 separate places.
- **Recommended correction:** Implement the 6-component centralized ad layer in `Assets/Scripts/LudoVibe/Monetization/` and route all screens/modals exclusively through `LudoVibeApp.AdManager`.
- **Regression test:** Full `AdManager` + `AdPolicyEngine` + `AdPlacementRegistry` EditMode & PlayMode suites covering all placements and policy gates.

---

### `AUD-004` — Remaining IAP-Only `GET` Products Hidden/Blocked in Ad-Only Release (`Starter Pack`, `50K Coin Chest`)
- **File path:** `Assets/Scripts/LudoVibe/UI/ShopScreenView.cs`, `Assets/Scripts/LudoVibe/UI/ModalManager.cs`, `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`
- **Actual class / method:** `ShopScreenView.BindRuntime` (lines 76, 109), `ShopScreenView.Refresh` (lines 433–450); `ModalManager.OpenCoinOffer` (lines 885–907); `LudoVibeApp.OpenModal` (line 1011)
- **Observed behavior:** `Starter Pack` (`20,000` Coins + `3 Days` No-Ads) and `50,000 Coin Chest` (`ModalId.CoinOffer`) only call `_app.BuyPack(...)` and are completely hidden when `IsIapEnabled == false` (current Android Release). Meanwhile, `5 DAYS`, `15 DAYS`, `6K`, `15K`, `50K`, `Christmas Sale`, and `Renew No-Ads` already fall back to Rewarded Ads. This leaves 2 Shop `GET` offers unusable in an ad-based Release and creates inconsistent Shop UX against the owner's `"make all ad based get"` requirement.
- **Expected behavior:** Under the owner's `"make all ad based get"` product directive, **every** `GET` button in Shop & Special Offers (including `Starter Pack` and `50,000 Coin Chest`) should operate through verified Rewarded Video Ad progression when `IsIapEnabled == false` and `IsAdsEnabled == true` (with explicit progress tracking and zero fake IAP purchases), while continuing to hide gracefully only if both Ads and IAP are disabled (Free-Only mode).
- **Severity:** **HIGH** (Direct product requirement gap)
- **Evidence:** `ShopScreenView.cs:444` (`SetChildActive(content, "StarterPackBanner", iapEnabled);`), `ShopScreenView.cs:434` (`_offerChestBtn.gameObject.SetActive(iapEnabled);`), `LudoVibeApp.cs:1011` (`if (id == ModalId.CoinOffer && !IsIapEnabled) ...`).
- **Recommended correction:** Register verified Rewarded placements `shop_starter_pack` (e.g., `15` ads for `20K + 3D No-Ads`) and `shop_coin_chest_50k` (e.g., `15` ads for `50,000` Coins) — pending Phase C owner approval of exact ad counts — so 100% of `GET` buttons work on verified Rewarded Ads in Release.
- **Regression test:** `AllShopAndModalGetButtons_WorkViaVerifiedRewardedAdsWhenIapDisabled()` (PlayMode).

---

### `AUD-005` — Over-Aggressive Interstitial Triggers, `45s` Cooldown Policy Risk & Post-Rewarded Back-to-Back Collision
- **File path:** `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`, `Assets/Scripts/LudoVibe/UI/ModalManager.cs`, `Assets/Resources/LudoraMonetizationConfig.asset`
- **Actual class / method:** `LudoVibeApp.GoScreen` (line 954), `OpenSetup` (994), `OpenOnlineLobby` (853), `OpenModal` (1020), `LeaveActiveMatchToLobby` (1303), `RestartActiveMatch` (1240); `ModalManager.OpenCongrats` (1106), `OpenItemPreview` (1044), `OpenRenewNoAds` (780)
- **Observed behavior:**
  1. Interstitials fire on **7 distinct UI actions**, including Bottom Nav tab switches, opening modals, equipping an owned skin, and closing `RenewNoAds`, with only a **`45s`** Release cooldown (`LudoraMonetizationConfig.asset:29`).
  2. After watching a **30-second Rewarded Video** (`Free Coins`, `Coin Packs`, `Reward Rush`, `Unlock Skin`), `OpenCongrats(..., showInterstitialOnCollect: true)` immediately triggers a **second fullscreen Interstitial** when the player taps `COLLECT`!
  3. Opening a modal AND then tapping `COLLECT` inside it can chain interstitial attempts without any post-rewarded grace period.
- **Expected behavior:** Centralized `AdPolicyEngine` enforcing:
  - Google AdMob-safe Release interstitial cooldown (`60s–90s` recommended; minimum `45s` if explicitly approved, with **zero** interstitials on micro-actions like `EQUIP NOW` or modal close `X`).
  - Mandatory **post-rewarded grace period** (e.g., `45s–60s` after any completed Rewarded Ad) so a player is NEVER hit with a fullscreen Interstitial right after voluntarily watching a Rewarded Video!
  - Strict separation between natural gameplay/screen transitions and active gameplay/modal sub-flows.
- **Severity:** **HIGH** (Google AdMob Invalid/Disallowed Interstitial Placement policy & D1 retention risk)
- **Evidence:** `ModalManager.cs:1106` (`if (showInterstitialOnCollect && !isNoAds) _app.TryShowModalExitInterstitial();`) called from `LudoVibeApp.cs:1487, 1528` and `ModalManager.cs:540, 1071` immediately following `ShowRewardedVerified`.
- **Recommended correction:** Move all interstitial gating into `AdPolicyEngine` with per-placement enable flags, central frequency cap, post-rewarded grace window, and `showInterstitialOnCollect: false` on rewarded-ad congrats popups.
- **Regression test:** `AdPolicyEngine_SuppressesInterstitialDuringPostRewardedGraceWindow_AndEnforcesCentralCooldown()` (EditMode).

---

### `AUD-006` — Simultaneous Dual-Network Preloading, Static Banner Activity Leak & iOS Bridge Parity Gaps
- **File path:** `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt`, `Assets/Plugins/iOS/LudoraIosAdsBridge.mm`
- **Actual class / method:** `LudoraAdsBridge.onConsentResolved` (lines 204–227), `preloadInterstitial` (332), `preloadRewarded` (475), `setBannerVisible` (694); `LudoraIosAdsController` (`preloadInterstitial`, `preloadRewarded`, `ad:didFailToPresentFullScreenContentWithError:`, `setBannerVisible:`)
- **Observed behavior:**
  1. **Simultaneous Preloads:** Android & iOS both call `UnityAds.load(...)` for Interstitial and Rewarded **at the exact same time** as `InterstitialAd.load` / `RewardedAd.load` on startup and after every ad — even when AdMob fills 95%+ of requests. This creates wasted unshown Unity Ads loads (degrading Unity Ads show-rate and fill/eCPM quality) and violates single-network-first routing.
  2. **Static Activity View Leak (Android):** `LudoraAdsBridge.sBannerView` and `sUnityBannerView` are `static` views attached to the initial `Activity`. If Android recreates `UnityPlayerGameActivity`, `sBannerView != null` leaves the banner attached to the destroyed Activity (memory leak + invisible banner).
  3. **iOS Parity Gaps:** `LudoraIosAdsBridge.mm` lacks (a) exponential backoff retry on failed loads, (b) Unity Ads fallback when AdMob fails to *present* (`didFailToPresentFullScreenContentWithError`), (c) `fullScreenShowing` guard in `setBannerVisible:`, and (d) `UseTestAdsInDevelopmentBuilds` support in `LudoraMonetizationConfig.CanRunRealIosAds`.
- **Expected behavior:** On-demand fallback preloading (preload Unity Ads fallback only when AdMob fails to load/show or is unconfigured), Activity-identity check/rebind for Android banners, and full Android/iOS bridge parity.
- **Severity:** **HIGH** (Ad network fill-rate degradation + Android lifecycle leak + iOS resilience gap)
- **Evidence:** `LudoraAdsBridge.java.txt:216, 226, 265-266, 332-335, 707`; `LudoraIosAdsBridge.mm:375-384`.
- **Recommended correction:** Switch Unity Ads fallback preload to AdMob-failure-triggered (with immediate warmup if AdMob fails/times out), detach/recreate `sBannerView` whenever `sBannerView.getContext() != activity`, and bring `LudoraIosAdsBridge.mm` to parity.
- **Regression test:** `AdNetworkRouter_OnlyLoadsFallbackAfterPrimaryFails_NeverRequestsBothSimultaneously()` (EditMode).

---

### `AUD-007` — UMP Offline First-Launch Deadlock & First-Launch Overlay Stacking
- **File path:** `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt`, `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`, `Assets/Scripts/LudoVibe/Core/FirebaseAnalyticsService.cs`
- **Actual class / method:** `LudoraAdsBridge.initializeWithConsent` (lines 136–170), `LudoVibeApp.Awake` (164) + `Start` (232)
- **Observed behavior:**
  1. If the device launches offline, UMP `requestConsentInfoUpdate` hits `requestError` → `canRequestAds == false`, yet `sConsentFlowStarted` remains permanently `true` for the entire app session — so reconnecting to Wi-Fi later never retries UMP consent and ads remain dead until full app restart.
  2. `Awake()` triggers Google UMP consent dialog while `Start()` simultaneously opens `PrivacyConsentOverlay`, causing potential dual-dialog collision on first launch in EEA/UK.
  3. `LudoVibeApp.cs:169` passes `(canRequestAds, canRequestAds)` to `CloudAnalytics.ApplyAdConsent`, setting both `AD_STORAGE` and `AD_PERSONALIZATION` true whenever UMP allows *non-personalized* ads too.
- **Expected behavior:** Reset `sConsentFlowStarted` on UMP network failure (allowing retry on focus/reconnect), sequence `PrivacyConsentOverlay` cleanly with UMP so dialogs never stack, and keep `AD_PERSONALIZATION` conservative unless personalized consent is explicitly confirmed.
- **Severity:** **HIGH** (Revenue loss on offline launch + EEA/GDPR UX & consent accuracy)
- **Evidence:** `LudoraAdsBridge.java.txt:139-140, 159-162`; `LudoVibeApp.cs:164-171, 230-233`.
- **Recommended correction:** See `LUDORA_PRIVACY_AND_CONSENT_AUDIT.md` Section 4.
- **Regression test:** `ConsentOrchestrator_RetriesUmpAfterOfflineFailure_AndNeverCouplesAnalyticsConsent()` (EditMode).

---

### `AUD-008` — No-Ads Entitlement Lacks Corrupt-Tick Clamping & Live Mid-Session Expiry Transition
- **File path:** `Assets/Scripts/LudoVibe/Core/GameStateManager.cs`, `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`
- **Actual class / method:** `GameStateManager.GrantNoAdsHours` (line 454), `RefreshNoAdsDerivedDays` (121), `MergeSaveData` (279), `LudoVibeApp.Update` (1776)
- **Observed behavior:**
  1. `NoAdsExpiryUtcTicks` has no upper-bound sanity guard (`MaxValidUtcTicks`). Corrupted far-future ticks (e.g., `long.MaxValue`) can cause `AddHours` to throw `ArgumentOutOfRangeException`, overflow `Mathf.CeilToInt`, or poison Cloud Save via `Math.Max`.
  2. When a No-Ads pass expires mid-session while the player is on Lobby/Shop/Inventory, no expiry watcher runs: `no_ads_expired` is never logged and Banners do not reactivate until the player manually changes screens.
- **Expected behavior:** Authoritative `NoAdsEntitlementService` with strict UTC sanity bounds (e.g., reject negative / `> now + 3650 days` ticks safely to `0`), additive stacking, `no_ads_activated` and `no_ads_expired` lifecycle events, and automatic mid-session banner/UI refresh on expiry.
- **Severity:** **MEDIUM** (Edge-case crash safety & entitlement lifecycle accuracy)
- **Evidence:** `GameStateManager.cs:126` (`DateTime` arithmetic without bounds check); `LudoVibeApp.Update` has no `IsNoAdsActive` transition check.
- **Recommended correction:** Extract `NoAdsEntitlementService` (see `LUDORA_NO_ADS_ENTITLEMENT_AUDIT.md`).
- **Regression test:** `NoAdsEntitlement_ClampsCorruptTicks_StacksAdditively_AndFiresActivatedAndExpiredEvents()` (EditMode).

---

### `AUD-009` — Missing 13 of 14 Required Monetization Analytics Events & Operational Summary
- **File path:** `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`, `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt`, `Assets/Plugins/iOS/LudoraIosAdsBridge.mm`
- **Actual class / method:** `LudoVibeApp.Awake` (line 174), `LudoraAdsBridge.sendAdImpression` (908)
- **Observed behavior:** Only `ad_impression` (with `ad_format` and `ad_adapter`) is tracked. The other 13 required monetization events (`ad_request`, `ad_loaded`, `ad_load_failed`, `ad_opened`, `ad_closed`, `rewarded_started`, `rewarded_completed`, `reward_verified`, `reward_granted`, `reward_rejected`, `ad_network_fallback`, `no_ads_activated`, `no_ads_expired`) are not emitted, and no operational metrics summary exists.
- **Expected behavior:** Dedicated `MonetizationAnalytics` component emitting all 14 consent-gated, PII-free events (with `placement_id`, `format`, `network`, `environment`, `failure_reason`) and maintaining an accurate live operational summary (zero invented eCPM or fake revenue).
- **Severity:** **MEDIUM** (Operational visibility & debugging)
- **Evidence:** Repo-wide search for `ad_request`, `ad_load_failed`, `ad_network_fallback`, `reward_granted`, `no_ads_activated` returns `0` matches.
- **Recommended correction:** Implement `MonetizationAnalytics` wired into `AdManager`, `AdNetworkRouter`, `RewardVerificationService`, and `NoAdsEntitlementService`, and add native bridge callbacks for load/fail/open/fallback.
- **Regression test:** `MonetizationAnalytics_EmitsAll14EventsWithSanitizedParams_AndComputesAccurateSummary()` (EditMode).

---

### `AUD-010` — All 7 Pre-Documented UI/Reward Defects Confirmed in Source Code
Every one of the 7 issues listed in Section 13 was verified directly in code:

| # | Defect | Exact File & Method | Severity | Confirmed Code Evidence |
| :-: | :--- | :--- | :---: | :--- |
| 1 | **Christmas Sale label clipping** (`Holiday Lan`, `Christmas D`, `Festive Fla`) | `ModalManager.cs:711` (`OpenDiwaliSpecial` → `AddDiwaliItem`) | **MEDIUM** | `UiKit.CreateText("Lb", it, name, 22f, ...)` lacks `enableAutoSizing = true`, `fontSizeMin = 14f`, and `NoWrap`. |
| 2 | **Cosmetic naming mismatch** (`Holiday Lantern` / `Festive Flame` vs `Lamp Pawn` / `Dia Pawn`) | `ModalManager.cs:720-724` vs `GameModels.cs:247-248` (`GameCatalog.TokenSkins`) | **LOW** | `lantern` named `"Holiday Lantern"` in modal vs `"Lamp Pawn"` in catalog; `diya` named `"Festive Flame"` in modal vs `"Dia Pawn"` in catalog. |
| 3 | **Reward Rush ad-chip count vs. unlock logic & fake reset timer** | `ModalManager.cs:544-563, 577-611` (`OpenRewardRush`); `LudoVibeApp.cs:109, 1781` | **HIGH** | Tier 2 shows `2` play chips (`AdsNeeded=2`) & Tier 3 shows `3` play chips (`AdsNeeded=3`), yet `WatchRRBtn` increments `RewardRushUnlocked++` on **1** ad per tier! `_timerLong` (`12h`) loops visually without resetting claims. |
| 4 | **Daily Rewards missing Week 2 recurring reset** | `GameStateManager.cs:492-510` (`GetNextClaimableDailyDay`) | **MEDIUM** | Once `DailyClaimed` contains `1..7`, returns `0` forever — players can never claim Daily Rewards again after completing Week 1. |
| 5 | **Facebook reward granted without opening destination URL** | `ModalManager.cs:866-872` (`OpenFacebookGroup`) | **HIGH** (`BLK-P0-02`) | Sets `FbClaimed = true` and grants `+500` coins immediately without calling `Application.OpenURL(...)`. |
| 6 | **Renew No-Ads static duration copy** | `ModalManager.cs:784-804` (`OpenRenewNoAds`) | **MEDIUM** | Hardcodes `"1 DAY LEFT!"` and `"5 DAYS / ENDING IN 1 DAY"` instead of computing from `State.RemainingNoAdsDays` / `State.IsNoAdsActive`. |
| 7 | **IAP-only products unavailable in Ads-Only Release** | `ShopScreenView.cs:76, 109, 434, 444`; `ModalManager.cs:885-907` | **HIGH** | `Starter Pack` and `50K Coin Chest` hidden when `!IsIapEnabled` (fixed directly by owner's `"make all ad based get"` scope). |

---

### `AUD-011` — Stale Empty Audit File (`LUDORA_RELEASE_DEPENDENCY_MATRIX.md`) & Incomplete Placement Test Matrix
- **File path:** `docs/audits/LUDORA_RELEASE_DEPENDENCY_MATRIX.md`, `Assets/Tests/EditMode/MonetizationAndAnalyticsTests.cs`
- **Actual class / method:** `MonetizationAndAnalyticsTests` (`9` EditMode tests) + `LudoVibePlayModeTests` (`3` ad PlayMode tests)
- **Observed behavior:** `LUDORA_RELEASE_DEPENDENCY_MATRIX.md` is `3` bytes (empty), and the test suite tests only `3` of the `12` Rewarded placements end-to-end (`remove_ads_*`, `match_setup_500`, and generic mock).
- **Expected behavior:** Complete up-to-date build matrix (`LUDORA_DEVELOPMENT_RELEASE_AD_MATRIX.md`) and automated regression tests exercising **all 12+ Rewarded placements**, AdMob→Unity fallback, cooldown/No-Ads/consent rules, duplicate callbacks, and corrupted save recovery.
- **Severity:** **MEDIUM**
- **Evidence:** `Get-ChildItem LUDORA_RELEASE_DEPENDENCY_MATRIX.md` → `Length: 3`; `MonetizationAndAnalyticsTests.cs` contains `0` tests for `unlock_skin`, `christmas_sale`, `shop_free_coins`, `shop_pack_*`, `reward_rush`, `victory_double`.
- **Recommended correction:** Add dedicated EditMode + PlayMode test suites in Phase D (see `LUDORA_AD_MONETIZATION_TEST_REPORT.md`).
- **Regression test:** `AllRegisteredRewardedPlacements_GrantExactlyOnceOnVerifiedCompletion_AndRejectOnFailureOrReplay()`.

---

## 3. Companion Audit Deliverables Index (All 10 Phase A Documents)

1. `LUDORA_COMPLETE_AD_MONETIZATION_AUDIT.md` *(this document)*
2. `LUDORA_AD_PLACEMENT_REGISTRY.md` — Complete inventory of all 12 Rewarded + 2 proposed ad-based `GET` + Banner + 7 Interstitial placements.
3. `LUDORA_AD_NETWORK_ARCHITECTURE.md` — Centralized 6-component architecture, AdMob + Unity Ads routing, and Android/iOS bridge audit.
4. `LUDORA_REWARD_VERIFICATION_AUDIT.md` — End-to-end reward transaction, anti-replay, SSV gap analysis, and all 17 reward systems audit.
5. `LUDORA_AD_POLICY_AND_COOLDOWN_MATRIX.md` — Centralized `AdPolicyEngine` matrix, `45s` vs `60s–90s` interstitial audit, and post-rewarded grace rule.
6. `LUDORA_NO_ADS_ENTITLEMENT_AUDIT.md` — Authoritative UTC stacking, corrupt-tick clamping, Cloud Save merge, and live expiry refresh.
7. `LUDORA_PRIVACY_AND_CONSENT_AUDIT.md` — UMP vs. `PrivacyConsentManager` decoupling, stale overlay copy fix, offline retry, and Consent Mode v2 audit.
8. `LUDORA_DEVELOPMENT_RELEASE_AD_MATRIX.md` — Editor / Android Dev / Android Release / iOS Dev / iOS Release dependency, manifest, DEX, and ID matrix.
9. `LUDORA_AD_MONETIZATION_TEST_REPORT.md` — Current test coverage baseline (`299` EditMode + `52` PlayMode) and complete required test matrix for Phase D.
10. `LUDORA_AD_REMAINING_BLOCKERS.md` — Prioritized launch blockers, external console steps, and Phase B→C approval checklist.
