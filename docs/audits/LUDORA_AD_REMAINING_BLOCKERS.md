# LUDORA — Advertisement Monetization Remaining Blockers (Post Phase E Update)

**Updated:** `2026-12-22` (`v1.0.5`, `versionCode 6`)  
**Code & Build Status:** **PHASES A–E COMPLETE (`372/372` Automated Tests Passed · `LUDORA-Dev.apk` & Signed `LUDORA-Release.aab` Built & Verified)**

---

## 1. Code & UI Blockers — RESOLVED (`v1.0.5`, `versionCode 6`)

| Blocker ID | Priority | Issue | Resolution Verified in Phase D–E |
| :---: | :---: | :--- | :--- |
| **`AD-BLK-01`** | **P0** | `PrivacyConsentOverlay` claimed "zero third-party ads" in Live-Ads Release (`PRIV-001`) | **RESOLVED:** Dynamic plain-English ad/privacy copy matching `IsAdsEnabled` + PlayMode verified; UMP sequenced cleanly after first-launch consent. |
| **`AD-BLK-02`** | **P0** | `Starter Pack` & `50K Coin Chest` hidden/dead when `IsIapEnabled == false`; Android Dev used fake IAP instead of Release ad flow | **RESOLVED:** Both items now run 100% via verified Rewarded Ads (`shop_starter_pack`, `shop_coin_chest_50k`, `15` ads each); `UseAdBasedGetInDevelopment = true` forces Android Dev APK to test the exact same 100% Ad-Based `GET` flow. |
| **`AD-BLK-03`** | **P0** | Back-to-back Interstitial after Rewarded `COLLECT`, punitive `RenewNoAds` `X` close ad, `ItemPreview` equip ad, `45s` cooldown risk | **RESOLVED:** Centralized `AdPolicyEngine` sets `60s` Release Interstitial cooldown + `45s` Post-Rewarded Grace Window, disables `inter_renew_noads_close`, `inter_cosmetic_equip`, and post-Rewarded `COLLECT` interstitials. |
| **`AD-BLK-04`** | **P0** | Facebook Group granted `+500` coins without opening a real destination (`BLK-P0-02`) | **RESOLVED:** `FB GROUP` Lobby tile automatically hides when `FacebookGroupUrl` is blank; when a valid HTTPS URL is added to `LudoraMonetizationConfig`, tapping opens the real group URL honestly without unverified fake coin grants. |
| **`AD-BLK-05`** | **P0** | Dual simultaneous ad preloads, Activity-bound Banner leak, UMP offline session lock, missing Rewarded show-start watchdog | **RESOLVED:** `AdNetworkRouter` + upgraded `LudoraAdsBridge.java.txt` & `LudoraIosAdsBridge.mm` load Unity Ads strictly on-demand on AdMob failure, use `WeakReference<Activity>` banner rebind, reset UMP on offline error for retry, parse TCF v2, pass SSV/gamerSid metadata, and add a `10s` Rewarded show-start watchdog. |
| **`AD-BLK-06`** | **P1** | Christmas Sale clipped labels, Inventory vs. Sale cosmetic name mismatch, Reward Rush chip mismatch & fake 12h timer, Daily Rewards Week 2 dead-end, Renew No-Ads static `"1 DAY LEFT!"` copy | **RESOLVED:** All 5 UX/state issues fixed and verified by automated EditMode + PlayMode regression tests (`372/372` green). |

---

## 2. Remaining External / Physical Items Before Public Play Store Rollout

| Blocker ID | Priority | Category | Action Required Outside Code | Verification Status |
| :---: | :---: | :--- | :--- | :---: |
| **`AD-BLK-07`** | **P0 (External Ops)** | **Google Play Console & AdMob Mediation Console** | (1) In Google Play Console: confirm **Ads = Yes**, **Advertising ID = Yes**, align Data Safety form with AdMob + Unity Ads + independent GA4 opt-in, and ensure `app-ads.txt` lists `pub-9661048212416719` + Unity Ads publisher entries. (2) In AdMob Console: map Mediation Groups for Banner (`9229659030`), Interstitial (`1295328691`), and Rewarded (`2041434150`) to Unity Ads Game ID `800546376` (`BP_Banner_Android`, `BP_Interstitial_Android`, `BP_Rewarded_Android`) using Org Core ID & Stats API Key **only inside AdMob Console** (zero secrets in repo). | `UNVERIFIED` (External Console) |
| **`AD-BLK-08`** | **P0 (Physical QA)** | **Physical Android Device Verification** | Install `LUDORA-Dev.apk` on a real phone to verify test Banner, test Interstitial, all 14 ad-based `GET` flows, No-Ads suppression, and offline→online UMP retry; then verify signed `LUDORA-Release.aab` (`v1.0.5 vc6`) via Play Internal Testing for live AdMob + Unity fallback, Credential Manager Google Sign-In, Play-signed ESS Push delivery, GA4 DebugView, and 15-scenario Online Multiplayer QA. | `UNVERIFIED` (Physical Device) |
| **`AD-BLK-09`** | **P1 (v2 Security Boundary)** | **Server-Side Reward Verification (v2 Backlog)** | Client-side `RewardVerificationService` now binds `(requestNonce, placementId, network, token)`, enforces replay protection, and populates AdMob `ServerSideVerificationOptions` (`customData`) & Unity `gamerSid`. Because v1 uses a local + UGS Cloud Save wallet, cryptographic server-side reward verification requires a backend wallet service before introducing real-money IAP or coin wagering in v2. | Documented v1 Security Boundary |
| **`AD-OPT-10`** | **Optional** | **Official Facebook Group URL** | If you want the Lobby `FB GROUP` tile shown again, paste your live `https://www.facebook.com/groups/...` URL into `LudoraMonetizationConfig.asset` → `FacebookGroupUrl`. | Optional Config |
| **`AD-OPT-11`** | **iOS Pre-Release** | **macOS / Codemagic Xcode Compile Check** | `LudoraIosAdsBridge.mm` was upgraded to full parity while `IosEnableAdsInRelease` remains `false` (fail-closed Free-Only). Run an Xcode/Codemagic archive check before submitting any iOS build. | `UNVERIFIED` (Requires macOS) |
