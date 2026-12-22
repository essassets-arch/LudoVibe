# LUDORA — Advertisement Monetization Test Report (Phase E Verified)

**Verification Date:** `2026-12-22`  
**Unity Version:** `6000.6.11f1`  
**Application ID:** `com.emperorsmartsolutions.ludora`  
**Version:** `1.0.5` (`versionCode 6`)

---

## 1. Automated Test Execution Summary (Exact Observed Results)

| Suite | Command Executed | Total | Passed | Failed | Skipped | Console Errors |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: |
| **Unity Compilation** | `unity command --project-path d:\LudoVibe compile` | — | **PASS** | `0` | — | `0` |
| **EditMode Unit & Compliance Tests** | `unity command --project-path d:\LudoVibe test run --mode editor` | `319` | **`319`** | `0` | `0` | `0` |
| **PlayMode End-to-End UI & Flow Tests** | `unity command --project-path d:\LudoVibe test run --mode playmode --async-tests true` (`144.83s`) | `54` | **`54`** | `0` | `0` | `0` |
| **Combined Automated Total** | — | **`373`** | **`373`** | **`0`** | **`0`** | **`0`** |

> **Zero Network Calls:** Every EditMode and PlayMode test ran strictly against deterministic in-memory test doubles (`MockAdNetworkAdapter`, `SandboxAdService`, `UnavailableAdService`, `InMemoryPrivacyConsentStore`, injected UTC clocks). Zero real AdMob or Unity Ads production requests were made.

---

## 2. New & Expanded Monetization Coverage Added

### 2.1 `Assets/Tests/EditMode/AdMonetizationArchitectureTests.cs` (`20` New EditMode Test Cases)
- **`AdPlacementRegistry_ContainsAll14Rewarded1BannerAnd8InterstitialPlacements`:** Validates all `14` Rewarded placements (`unlock_skin`, `christmas_sale`, `remove_ads_16h`, `remove_ads_5d`, `remove_ads_15d`, `shop_free_coins`, `shop_pack_6k`, `shop_pack_15k`, `shop_pack_50k`, `reward_rush`, `match_setup_500`, `victory_double`, `shop_starter_pack`, `shop_coin_chest_50k`), `1` Banner (`menu_bottom_banner`), and `8` Interstitial placements have unique IDs, valid formats, screen allowlists, and analytics metadata.
- **`RewardedPlacement_IndependentMatrix_GrantsOnceAndRejectsDuplicatesCancelsAndFailures` (`14` `[TestCase]` entries — every Rewarded placement tested independently):** Verifies verified completion grants once, user cancel grants `0`, failed/unavailable ad grants `0`, duplicate callback token is rejected, replayed transaction ID is rejected, placement mismatch is rejected, and Interstitial is NEVER substituted.
- **`AdNetworkRouter_PrimaryFirst_NeverDualLoads_AndFallsBackToUnityOnFailure`:** Proves primary AdMob runs alone when healthy, falls back cleanly to Unity Ads on sync/async failure (exact once, emitting `ad_network_fallback`), and fails closed cleanly when both networks fail.
- **`AdPolicyEngine_EnforcesCooldownPostRewardedGraceNoAdsGameplayAndForceUpdate`:** Validates central `60s` Release cooldown, `45s` Post-Rewarded Grace Window, `0s` Dev cooldown, zero cooldown consumption on failed show, gameplay interruption block (`Playing`/`Paused`), `ForceUpdate` block, `NoAdsActive` Banner/Interstitial suppression, and UMP consent gating.
- **`NoAdsEntitlementService_StacksAdditivelyClampsCorruptTicksAndFiresExpiry`:** Verifies UTC additive stacking (`16h + 72h + 120h`), safe clamping of negative/`long.MaxValue`/far-future corrupt ticks, Cloud Save monotonicity, restart persistence, and mid-session `no_ads_expired` emission.
- **`MonetizationAnalytics_EmitsAll14PiiFreeEventsAndAccurateSummary`:** Verifies all 14 required analytics events (`ad_request`, `ad_loaded`, `ad_load_failed`, `ad_impression`, `ad_opened`, `ad_closed`, `rewarded_started`, `rewarded_completed`, `reward_verified`, `reward_granted`, `reward_rejected`, `ad_network_fallback`, `no_ads_activated`, `no_ads_expired`), PII stripping, and accurate `MonetizationOperationalSummary` with zero fake revenue/eCPM.
- **`DailyRewardsWeek2Reset_AndRewardRushExactChipProgression_WorkDeterministically`:** Verifies recurring Week 2 reset `20h` after Day 7, Reward Rush exact `2`-ad Tier 2 and `3`-ad Tier 3 progression, and real `12h` UTC reset.

### 2.2 `Assets/Tests/PlayMode/LudoVibePlayModeTests.cs` (`53 / 53` Passed)
- Expanded **`AllAdBasedGetButtons_StarterPack50kChestChristmasSaleRewardRushAndPrivacyCopy_WorkEndToEnd`** verifying:
  - `Starter Pack` (`15` ads) and `50,000 Coin Chest` (`15` ads) visible and working via Rewarded Ads when `IsIapEnabled == false`.
  - `Christmas Sale` labels (`Holiday Lantern`, `Christmas Dice`, `Festive Flame`) have `enableAutoSizing == true` and match `Inventory` names.
  - `Renew No-Ads` displays real remaining No-Ads duration & live `Watch Ads (X/15)` counter.
  - `PrivacyConsentOverlay` renders accurate Live-Ads disclosure copy when `IsAdsEnabled == true` (fixing `PRIV-001`).
  - `FB GROUP` tile stays hidden when `FacebookGroupUrl` is blank.
  - `Reward Rush` tracks exact `2`-ad / `3`-ad chip counts.

---

## 3. Android Binary Build & Forensic Verification (`v1.0.5`, `versionCode 6`)

| Artifact | Path | Exact Size | Build Timestamp | SHA-256 |
| :--- | :--- | :---: | :---: | :--- |
| **Development APK** | `Builds/Android/LUDORA-Dev.apk` | `99,533,892` B (`94.92 MB`) | `2026-12-22 15:35:30` | `4D037A42189C2FA173BF05F4CD2C5452BF409F7272E6B8A79B2BDE87B0D8F494` |
| **Signed Release AAB** | `Builds/Android/LUDORA-Release.aab` | `58,961,181` B (`56.23 MB`) | `2026-12-22 15:43:45` | `F1396CC73553550A29E8F694EE8739E06411B59893E7443ECDD38DE4DD5C2B9E` |

### Binary & Manifest Forensic Checks
| Check | Development APK | Signed Release AAB | Result |
| :--- | :--- | :--- | :---: |
| **`jarsigner -verify`** | Debug signed | **`jar verified.`** (`ludovibe-upload.keystore` / `ludovibe_upload`) | **PASS** |
| **Package / Version** | `com.emperorsmartsolutions.ludora` / `1.0.5` (`vc6`) | `com.emperorsmartsolutions.ludora` / `1.0.5` (`vc6`) | **PASS** |
| **AdMob `APPLICATION_ID`** | `ca-app-pub-3940256099942544~3347511713` (Test ID) | `ca-app-pub-9661048212416719~9957609312` (Live Prod ID) | **PASS** |
| **Sample Test ID in Release Manifest** | N/A (expected in Dev) | **Absent (`False`)** | **PASS** |
| **`AD_ID` Permission** | Present | Present | **PASS** |
| **`firebase_analytics_collection_enabled`** | `false` (opt-in fail-closed) | `false` (opt-in fail-closed) | **PASS** |
| **Native Bridges in DEX** | `LudoraAdsBridge`, `LudoraAnalyticsBridge`, `LudoraPlayUpdateBridge`, `ESSFirebaseMessagingService` | `LudoraAdsBridge` (w/ `ServerSideVerificationOptions`, `OnAdFallback`, `IABTCF_PurposeConsents`), `LudoraAnalyticsBridge`, `GoogleSignInBridge` + `androidx.credentials` + `googleid`, `LudoraPlayUpdateBridge`, `ESSFirebaseMessagingService` | **PASS** |
| **Ad & Firebase SDKs in DEX** | `MobileAds`, `UserMessagingPlatform`, `UnityAds`, `FirebaseAnalytics`, `FirebaseMessaging` | `MobileAds`, `RewardedAd`, `InterstitialAd`, `UserMessagingPlatform`, `UnityAds`, `FirebaseAnalytics`, `FirebaseMessaging`, `firebase/appcheck/playintegrity` | **PASS** |
| **Secret Leak Scan (Unity Stats API Key)** | Clean | **`False` (0 leaks)** | **PASS** |
| **Scene Diff (`Assets/Scenes/Main.unity`)** | — | **`0` diff (untouched)** | **PASS** |

---

## 4. Items Explicitly Marked `UNVERIFIED` (Requires Physical Device / External Console)

1. **Physical Android Device Runtime QA (`UNVERIFIED`):** Real live/test ad rendering, UMP EEA consent form UI, Unity Ads fill fallback under AdMob no-fill, Play-signed FCM push delivery, and Credential Manager Google Sign-In on a physical phone.
2. **External Console Configuration (`UNVERIFIED`):** AdMob Mediation Waterfall mapping to Unity Ads placements (`BP_Banner_Android`, `BP_Interstitial_Android`, `BP_Rewarded_Android`), Google Play Console Ads / `AD_ID` / Data Safety declaration sync, and optional `FacebookGroupUrl` entry.
3. **iOS Xcode Archive (`UNVERIFIED`):** `LudoraIosAdsBridge.mm` updated on Windows for parity (`IosEnableAdsInRelease = false` fail-closed); requires macOS/Codemagic Xcode compile check before iOS release.
