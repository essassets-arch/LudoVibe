# LUDORA — Privacy & Consent Compliance Audit (Phase A)

**Audit Date:** `2026-12-22`  
**Primary Audited Files:**
- `Assets/Scripts/LudoVibe/Core/PrivacyConsentManager.cs`
- `Assets/Scripts/LudoVibe/Core/FirebaseAnalyticsService.cs`
- `Assets/Scripts/LudoVibe/UI/PrivacyConsentOverlay.cs`
- `Assets/Scripts/LudoVibe/UI/ModalManager.cs` (`OpenPrivacyLegal`)
- `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs` (`Awake`, `Start`, `TryOpenFirstLaunchPrivacyPrompt`)
- `Assets/Plugins/Android/AndroidManifest.xml`
- `Assets/Plugins/Android/LudoraAnalyticsBridge.java`
- `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt`
- `Assets/Plugins/iOS/LudoraIosAdsBridge.mm`
- `Assets/Plugins/iOS/PrivacyInfo.xcprivacy`

---

## 1. Current Privacy & Consent Architecture Verification

| Control | Current Implementation | Audit Result | File Evidence |
| :--- | :--- | :---: | :--- |
| **Analytics Consent Independence from UMP/AdMob** | `PrivacyConsentManager` (`ludora_privacy_consent_v1`) owns `AnalyticsConsentState` (`Unknown`, `Granted`, `Denied`) completely independently from UMP. `AdMobMediatedAdService` calls `CloudAnalytics.ApplyAdConsent(...)` ONLY, never mutating `ANALYTICS_STORAGE`. | **PASS** | `LudoVibeApp.cs:168-169`, `FirebaseAnalyticsService.cs:204-212`, `PrivacyConsentTests.cs:256-297` |
| **Fail-Closed Default Collection (Manifest + Native)** | `AndroidManifest.xml` sets `firebase_analytics_collection_enabled = false` and all 4 `google_analytics_default_allow_* = false`. `LudoraAnalyticsBridge.sAnalyticsConsentGranted` defaults `false`. | **PASS** | `AndroidManifest.xml:37-51`, `LudoraAnalyticsBridge.java:29` |
| **Corrupt / Missing Consent Persistence** | Missing, empty, invalid JSON, schema-version mismatch, or unrecognized tokens fail closed to `Unknown` (collection disabled). | **PASS** | `PrivacyConsentManager.cs:105-156`, `PrivacyConsentTests.cs:218-253` |
| **Consent Withdrawal & Data Reset** | Switching `Granted → Denied` in `Settings → Privacy & Terms` disables collection AND calls native `FirebaseAnalytics.resetAnalyticsData()`. | **PASS** | `PrivacyConsentManager.cs:182`, `FirebaseAnalyticsService.cs:192-197`, `LudoraAnalyticsBridge.java:63-71` |
| **UMP Before Ad Requests (Android & iOS)** | `LudoraAdsBridge.initializeWithConsent` and `LudoraIosAdsBridge.mm` call `UserMessagingPlatform` before `MobileAds.initialize` / `UnityAds.initialize` and forward `gdpr.consent` + `privacy.consent` to Unity Ads. | **PASS** | `LudoraAdsBridge.java.txt:145-184`, `LudoraIosAdsBridge.mm:120-169` |
| **iOS ATT After UMP Before Ad SDK Start** | `LudoraIosAdsBridge.mm` resolves UMP first, then requests `ATTrackingManager` if `NotDetermined`, then starts AdMob & Unity Ads. | **PASS** | `LudoraIosAdsBridge.mm:145-154` |
| **Ad Privacy Options Re-Entry (EEA/UK)** | `ModalManager.OpenPrivacyLegal` exposes `AD PRIVACY OPTIONS` button whenever UMP reports `privacyOptionsRequired == true`. | **PASS** | `ModalManager.cs:1563-1575` |
| **PII Stripping in Analytics** | `FirebaseAnalyticsService.BlockedParamKeys` strips `email`, `token`, `id_token`, `access_token`, `password`, `phone`, `mobile`, `name`, `player_name`, `fcm_token`, `fid`. | **PASS** | `FirebaseAnalyticsService.cs:126-130` |

---

## 2. Concrete Privacy & Consent Findings Discovered

### `PRIV-001` — Stale "Zero Third-Party Ads" Disclosure in `PrivacyConsentOverlay` (`CRITICAL`)
- **File path:** `Assets/Scripts/LudoVibe/UI/PrivacyConsentOverlay.cs`
- **Actual class / method:** `PrivacyConsentOverlay.Build` (line 66)
- **Observed behavior:** Displays `"• Free Play Edition has zero third-party ads or ad tracking."` on first launch even in Live-Ads Release builds (`EnableAdsInRelease = true`), directly contradicting the active AdMob + Unity Ads SDKs and `AD_ID` permission in `LUDORA-Release.aab`.
- **Expected behavior:** Dynamically display accurate disclosure copy based on `_app.IsAdsEnabled`:
  - When ads enabled: `"• Optional gameplay stats are completely separate from ad privacy settings."` + `"• Change your choices anytime in Settings → Privacy & Terms."`
  - When Free-Only (`!IsAdsEnabled`): `"• Free Play mode runs without third-party ads or ad tracking."`
- **Severity:** **CRITICAL**
- **Evidence:** `PrivacyConsentOverlay.cs:64-68` vs `LudoraMonetizationConfig.asset:13` (`EnableAdsInRelease: 1`).
- **Recommended correction:** Make `PrivacyBodyText` dynamically updated inside `PrivacyConsentOverlay.Open()` from `_app.IsAdsEnabled`.
- **Regression test:** `PrivacyConsentOverlay_DisplaysAccurateAdDisclosure_InBothLiveAdsAndFreeOnlyModes()`.

---

### `PRIV-002` — UMP Offline Launch Permanently Locks Ads Unavailable Until Restart (`HIGH`)
- **File path:** `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt`
- **Actual class / method:** `LudoraAdsBridge.initializeWithConsent` (lines 139–162)
- **Observed behavior:** `sConsentFlowStarted` is set to `true` before `requestConsentInfoUpdate`. If the device is offline on launch, `requestError` runs `onConsentResolved` with `canRequestAds = false`, and `sConsentFlowStarted` is NEVER reset to `false`. Reconnecting to Wi-Fi later in the same session cannot retry UMP consent.
- **Expected behavior:** On `requestError` when `!canRequestAds`, reset `sConsentFlowStarted = false` and expose `retryConsentIfNeeded(Activity)` invoked by `AdManager` when the app regains focus/connectivity while consent is unresolved.
- **Severity:** **HIGH**
- **Evidence:** `LudoraAdsBridge.java.txt:139-140, 159-162` (only `catch (Throwable)` resets `sConsentFlowStarted = false`; `requestError` callback does not).
- **Recommended correction:** Reset `sConsentFlowStarted = false` inside `requestError` when `!sConsentInfo.canRequestAds()`, and allow safe re-entry on `OnApplicationFocus(true)`.
- **Regression test:** `AdNetworkRouter_RetriesConsentAfterOfflineError_NeverTreatsSdkInitAsConsent()`.

---

### `PRIV-003` — First-Launch UMP Form vs. `PrivacyConsentOverlay` Collision Risk (`HIGH`)
- **File path:** `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`
- **Actual class / method:** `LudoVibeApp.Awake` (line 164) & `LudoVibeApp.Start` (line 232)
- **Observed behavior:** `Awake()` immediately starts the native Google UMP dialog while `Start()` opens the Unity `PrivacyConsentOverlay` on the very first frame. On EEA/UK devices, UMP's native form and Unity's `PrivacyConsentOverlay` can open on top of each other simultaneously.
- **Expected behavior:** Sequence first-launch consent deterministically: wait for `PrivacyConsentOverlay` decision (or skip if already decided) before triggering native UMP consent form (or defer `PrivacyConsentOverlay` until UMP form dismisses), ensuring only ONE privacy dialog is ever on screen at a time while keeping both consents 100% logically independent.
- **Severity:** **HIGH**
- **Evidence:** `LudoVibeApp.cs:164` (`AdMobMediatedAdService.CreateAndInitialize`) + `LudoVibeApp.cs:232` (`TryOpenFirstLaunchPrivacyPrompt`).
- **Recommended correction:** Defer UMP startup until after `TryOpenFirstLaunchPrivacyPrompt()` completes when `PrivacyConsent.NeedsUserDecision == true`, OR immediately start UMP in `Start()` when analytics consent is already decided (`!NeedsUserDecision`), preserving full independence between the two choices.
- **Regression test:** `FirstLaunchConsentSequence_NeverStacksAnalyticsPromptAndUmpFormSimultaneously()`.

---

### `PRIV-004` — `AD_PERSONALIZATION` Flag Assumed True Whenever `canRequestAds == true` (`MEDIUM`)
- **File path:** `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`, `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt`
- **Actual class / method:** `LudoVibeApp.Awake` (line 169)
- **Observed behavior:** `CloudAnalytics?.ApplyAdConsent(canRequestAds, canRequestAds)` passes `canRequestAds` for BOTH `AD_STORAGE` and `AD_PERSONALIZATION`. Under GDPR/UMP, a user who declines personalized ads (non-personalized ads only) still has `canRequestAds == true`!
- **Expected behavior:** In Android `LudoraAdsBridge`, inspect IAB TCF `IABTCF_PurposeConsents` (specifically Purpose 1 = storage, Purposes 3+4 = ad personalization) when `IABTCF_gdprApplies == 1` to report separate `canRequestAds`, `adStorageGranted`, and `adPersonalizationGranted` booleans — failing closed (`false`) for `adPersonalizationGranted` when GDPR applies and Purposes 3/4 are not explicitly granted.
- **Severity:** **MEDIUM** (GDPR / Consent Mode v2 precision)
- **Evidence:** `LudoVibeApp.cs:169` (`CloudAnalytics?.ApplyAdConsent(canRequestAds, canRequestAds);`).
- **Recommended correction:** Parse `IABTCF_gdprApplies` + `IABTCF_PurposeConsents` from `PreferenceManager.getDefaultSharedPreferences` in `LudoraAdsBridge` and emit distinct `adStorageGranted` and `adPersonalizationGranted` flags in `OnConsentResolved`.
- **Regression test:** `ConsentModeV2_NonPersonalizedUmpChoice_KeepsAdPersonalizationDeniedWhileAllowingNonPersonalizedAds()`.

---

### `PRIV-005` — iOS `PrivacyInfo.xcprivacy` Must Be Updated Before Turning On `IosEnableAdsInRelease` (`MEDIUM` — Future iOS Gate)
- **File path:** `Assets/Plugins/iOS/PrivacyInfo.xcprivacy`
- **Actual class / method:** Apple Privacy Manifest XML (`NSPrivacyTracking = false`)
- **Observed behavior:** Correctly declares `NSPrivacyTracking = false` right now because `IosEnableAdsInRelease = false` (Free-Only on iOS today).
- **Expected behavior:** Keep `IosEnableAdsInRelease = false` until real iOS AdMob/Unity IDs are provisioned AND `PrivacyInfo.xcprivacy` + App Store Connect Privacy Nutrition Labels are updated for IDFA/advertising data.
- **Severity:** **MEDIUM** (Pre-requisite before enabling iOS ads)
- **Evidence:** `IosComplianceTests.cs:16-22` confirms current iOS Free-Only privacy manifest.
- **Recommended correction:** Enforce a pre-build guard in `LudoraIosBuildPipeline` blocking `IosEnableAdsInRelease = true` if `PrivacyInfo.xcprivacy` still declares `NSPrivacyTracking = false` without verified iOS ad declarations.
- **Regression test:** `IosBuildGuard_BlocksLiveIosAdsUntilPrivacyManifestAndRealIosIdsAreConfigured()`.
