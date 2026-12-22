# LUDORA v1.0 — Remaining Launch Blockers After P0 Release Ads Compliance

**Report Date:** `2026-12-21`  
**Product / Application ID:** **`LUDORA`** (`com.emperorsmartsolutions.ludora`)  
**Current Version:** `1.0.3` (`AndroidBundleVersionCode: 4`)  
**Monetization Mode (Updated `2026-12-21`):** **`LIVE ADMOB + DUAL-LAYER UNITY ADS FALLBACK (BINARY-VERIFIED)`** (`LUDORA-Release.aab` `54.40 MB`, real AdMob App ID `ca-app-pub-9661048212416719~9957609312` + Banner/Interstitial/Rewarded + Unity Ads `800546376` fallback `BP_*_Android`, `0` test ID leaks in Release, `0` Stats API Key leaks, `330 / 330` tests passing — see [LUDORA_LIVE_ADMOB_UNITY_FALLBACK_REPORT.md](file:///d:/LudoVibe/docs/audits/LUDORA_LIVE_ADMOB_UNITY_FALLBACK_REPORT.md))  
**P0 Independent Privacy & Consent Manager Gate (`BLK-P0-01`):** **`RESOLVED & BINARY-VERIFIED`** (see [LUDORA_PRIVACY_CONSENT_VERIFICATION.md](file:///d:/LudoVibe/docs/audits/LUDORA_PRIVACY_CONSENT_VERIFICATION.md))

---

## 1. Remaining P0 Blockers Before Public Play Store Launch

| Blocker ID | Priority | Area | Exact Gap / Required Action | Owner |
| :---: | :---: | :--- | :--- | :---: |
| **`BLK-P0-01`** | **RESOLVED** | **Independent Firebase Analytics Consent Manager** | **RESOLVED & BINARY-VERIFIED (`2026-12-21`):** `PrivacyConsentManager`, `PrivacyConsentOverlay`, `Settings → Privacy & Terms` ON/OFF toggle, native `LudoraAnalyticsBridge` gate + `resetAnalyticsData()` withdrawal purge, and Release `AD_*` lock implemented and verified (`330 / 330` tests, DEX + manifest verified). Physical-device GA4 DebugView check remains part of Internal Testing QA. | Engineering |
| **`BLK-P0-02`** | **P0 (Code)** | **Facebook Group Button Integrity** | In [ModalManager.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/ModalManager.cs#L853-L882), `"JOIN ON Facebook"` does not open an actual Facebook destination and grants `+500` coins locally without verification. Wire to the real official LUDORA community URL (with honest non-verified UX or remove coin reward) or hide the button for v1.0. | Product + Engineering |
| **`BLK-P0-03`** | **P0 (Physical QA)** | **Native Android Google Sign-In Verification** | Verify Android Credential Manager (`GoogleSignInBridge.java`), Guest → Google link, Cloud Save merge, Sign Out, and Delete Account on physical Android hardware using the Play-signed / Internal Testing build. | QA / Owner |
| **`BLK-P0-04`** | **P0 (Physical QA)** | **Online Multiplayer Cross-Network QA (`0 / 15`)** | Execute canonical scenarios `QA-MP-01`..`QA-MP-15` across 2–4 real physical devices on separate Wi-Fi & 4G/5G networks (`LUDORA-Dev.apk` / Internal Testing + Windows). | QA / Owner |
| **`BLK-P0-05`** | **P0 (Physical QA)** | **Play-Signed ESS Push Notifications Verification** | Install via Play Console Internal Testing (Play App Signing) and verify Android 13+ notification prompt, Play Integrity App Check registration against `https://push-api.emperorsmartsolutions.com`, and live FCM foreground/background delivery. | QA / Owner |
| **`BLK-P0-06`** | **P0 (Ops / Console)** | **Play Console Ads/AD_ID Declarations, AdMob Mediation Console & Keystore Backup** | (1) Upload the new signed `LUDORA-Release.aab` (`54.40 MB`, `v1.0.3` — bump `versionCode` to `5` if `vc4` was already uploaded to Play Console) and set Play Console **Ads** = **Yes, my app contains ads** and **Advertising ID** = **Yes (Advertising or marketing)**; align Data Safety answers with AdMob + Unity Ads + independent Firebase Analytics consent, and publish `app-ads.txt`. (2) Add Unity Ads (`800546376` + `BP_*_Android`) to AdMob Mediation Groups in AdMob Console (using Org Core ID + Stats API Key strictly inside AdMob Console). (3) Confirm `C:\Users\SYSTEM3\.ess-keystores\ludovibe-upload.keystore` + credentials file are backed up to 2 independent encrypted off-machine locations. | Owner |

---

## 2. Recommended P1 Player-Experience Polish (Post-P0 / Pre-Public Launch)

1. **Bot Difficulty Selector (`Easy` / `Medium` / `Hard`):** Expose existing `LudoBotAi` strategies in Match Setup / Settings.
2. **Ludo RuleSet Selector (`Classic` / `Quick` / `BlockadePro`):** Expose existing `LudoRuleSet` presets in Match Setup.
3. **Snake & Ladder Local Pass & Play:** Expose `vsAi = false` toggle in Match Setup (already supported in `SnakeLadderEngine`).
4. **Bottom Navigation `"COMING SOON"` Tabs:** Replace misleading padlock `"COMING SOON"` labels in [UiKit.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/UiKit.cs#L494-L498) (left tab currently opens Daily Rewards; right tab shows a toast in Free-Only mode) with clean, accurate navigation.
5. **Reward Rush & Event Timers:** Replace cosmetic looping countdowns in [LudoVibeApp.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs#L101-L103) with real UTC reset windows or remove unused timers in Free-Only mode.
6. **Locked Cosmetics UX:** Clearly explain how locked tokens/dice will unlock in future updates (or make select skins coin-unlockable) rather than showing disabled `"COMING SOON"` buttons across 15 tokens and 4 dice.
7. **Sync Documentation:** Reconcile legacy `com.emperorsmartsolutions.ludovibe` mentions in [PROJECT_DOCUMENTATION.md](file:///d:/LudoVibe/PROJECT_DOCUMENTATION.md) to `com.emperorsmartsolutions.ludora`.

---

## 3. Non-Blocking Physical QA Observations

* **Development Test Ads Runtime Smoke Check:** `LUDORA-Dev.apk` (`2026-12-21`) has been binary-verified to package `LudoraAdsBridge`, `AD_ID`, Google sample `APPLICATION_ID` (`ca-app-pub-3940256099942544~3347511713`), AdMob, UMP, and Unity Ads mediation. Installing `LUDORA-Dev.apk` on a physical Android phone to confirm sample test ads render on-screen is recommended alongside `BLK-P0-03`–`BLK-P0-05`.
* **Runtime Font Asset Diff:** Unity's dynamic TMP atlas updated `Assets/Resources/Fonts/LudoDisplay SDF.asset` during PlayMode test execution (non-functional cache touch; revert or leave untouched when committing).
