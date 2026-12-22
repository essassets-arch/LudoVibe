# LUDORA v1.0 — P0 Independent Privacy & Consent Manager Audit (Phase A — Read-Only)

**Audit Date:** `2026-12-21`  
**Mode:** Strictly Read-Only Audit (Zero source, manifest, Gradle, config, or scene edits performed)  
**Project:** `D:\LudoVibe` (`LUDORA`, Application ID: `com.emperorsmartsolutions.ludora`, Version `1.0.3` / `versionCode 4`)  
**Baseline:** Free-Only Android Release AAB (`LUDORA-Release.aab`, `51,029,230` B, zero compiled AdMob/UMP/Unity Ads SDKs, `303/303` automated tests passing)

---

## 1. Executive Summary

Following the Free-Only Release compliance cleanup, all advertising SDKs (AdMob, Google UMP, Unity Ads Mediation) are strictly scoped to `debugImplementation` and excluded from `LUDORA-Release.aab`. Firebase Analytics (`com.google.firebase:firebase-analytics` via BoM `35.3.0`) remains cleanly packaged in both Development and Release with consent-first defaults in the manifest.

However, this read-only audit confirms **five structural defects** in the current consent architecture:

1. **Release Dead Consent Path (P0 Blocker):** In `LudoVibeApp.Awake()`, `CloudAnalytics.ApplyConsent(...)` is invoked **only** inside the `#if UNITY_ANDROID && !UNITY_EDITOR && DEVELOPMENT_BUILD` UMP callback. In Release builds (`#else` branch), `ApplyConsent(...)` is **never called anywhere in the codebase**, leaving `_analyticsConsentGranted = false` permanently and silently dropping 100% of GA4 events forever.
2. **Development UMP Coupling & Silent Auto-Consent (Parity Violation):** In Development builds, `AdMobMediatedAdService` calls `CloudAnalytics?.ApplyConsent(canRequestAds, canRequestAds, canRequestAds)`. Outside EEA/UK (e.g., India/US), UMP resolves `canRequestAds = true` immediately without showing a consent form — silently enabling Firebase Analytics without explicit user consent and coupling `ANALYTICS_STORAGE` to advertising consent.
3. **Single Coupled `ApplyConsent(a, b, c)` Method & Missing Release Ad-Flag Lock:** `FirebaseAnalyticsService` has no separation between analytics consent and advertising consent, no Release-only hard lock keeping `AD_STORAGE`/`AD_USER_DATA`/`AD_PERSONALIZATION` permanently `DENIED`, and no injectable bridge interface for deterministic automated testing.
4. **Incomplete Withdrawal & Native Defense-in-Depth in `LudoraAnalyticsBridge.java`:** Calling `setConsent(false, ...)` + `setAnalyticsCollectionEnabled(false)` halts future collection, but does not invoke `FirebaseAnalytics.resetAnalyticsData()` on consent withdrawal (`Granted → Denied`), and `logEvent()`/`setUserProperty()` lack a native Java-side consent guard.
5. **No Player-Facing Consent Prompt or Withdrawal Control:** First launch shows no independent analytics consent choice, and `Settings → Privacy & Terms` (`ModalManager.OpenPrivacyLegal()`) displays static policy text and an external web link with no interactive ON/OFF analytics control to grant, deny, or withdraw consent.

**Good news:** Existing analytics infrastructure (`GameplayAnalytics` → `FirebaseAnalyticsService` → `LudoraAnalyticsBridge.java`, manifest Consent Mode v2 defaults, R8 keep rules, `ModalManager.OpenPrivacyLegal()`, and the runtime overlay architecture used by `AuthLoginOverlay`/`ForceUpdateOverlay`) is clean and directly reusable. **No second analytics manager is needed, and `Assets/Scenes/Main.unity` requires zero edits.**

---

## 2. Current Implementation & Boot-Order Audit

### 2.1 Files Inspected (Read-Only)

| Component | File Path | Audited Role & Current Status |
| :--- | :--- | :--- |
| Native Android Analytics Bridge | `Assets/Plugins/Android/LudoraAnalyticsBridge.java` | Calls `FirebaseAnalytics.setConsent(EnumMap)` + `setAnalyticsCollectionEnabled(boolean)`, `logEvent`, `setUserProperty`. Missing native `sAnalyticsConsentGranted` gate and `resetAnalyticsData()` withdrawal helper. |
| Unity Analytics Service | `Assets/Scripts/LudoVibe/Core/FirebaseAnalyticsService.cs` | Subscribes to `GameplayAnalytics.OnTracked`; sanitizes GA4 names/params and strips 13 PII keys; guards `LogEvent` & `SetUserProperty` on `_analyticsConsentGranted` (starts `false`). Direct `#if UNITY_ANDROID` JNI calls with no testable bridge seam; single coupled `ApplyConsent(bool, bool, bool)` method. |
| Gameplay Event Bus | `Assets/Scripts/LudoVibe/Gameplay/MatchCoreSystems.cs` | `GameplayAnalytics` maintains an in-memory 200-item ring buffer (`Log`) and fires `OnTracked`. Emits `match_started`, `match_completed`, `match_abandoned`, `match_recovered`, `online_match_completed`, `iap_completed`, `ad_impression`. |
| App Boot & Overlay Orchestrator | `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs` | Instantiates `CloudAnalytics` in `Awake()` (`L133–134`). Calls `CloudAnalytics.ApplyConsent(...)` ONLY inside `#if DEVELOPMENT_BUILD` UMP callback (`L143–145`). Runs `Start()` startup gates (`TryRecoverInterruptedActiveMatch` → `ForceUpdate` → `AuthLoginOverlay`). |
| Development UMP / Ad Bridge | `Assets/Scripts/LudoVibe/Core/AdMobMediatedAdService.cs` & `Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt` | Debug/Dev-only. Resolves UMP `canRequestAds` and fires `_onConsentChanged(canRequestAds, privacyOptionsRequired)`. |
| Android Manifests | `Assets/Plugins/Android/AndroidManifest.xml` & merged Release `AndroidManifest.xml` (`342` lines) | Already locks `firebase_analytics_collection_enabled = false` and all four `google_analytics_default_allow_*` flags to `false`; Release variant adds `google_analytics_adid_collection_enabled = false` and strips `AD_ID` / `ACCESS_ADSERVICES_*` / `android.ext.adservices`. Comment on `AndroidManifest.xml:36` still references UMP. |
| R8 / ProGuard Rules | `Assets/Plugins/Android/proguard-user.txt` | Preserves `-keep class com.ludovibe.analytics.** { *; }` and `-keep class com.google.firebase.analytics.** { *; }`. Already protects any new static helper on `LudoraAnalyticsBridge` and `FirebaseAnalytics.resetAnalyticsData()`. |
| Monetization Config | `Assets/Resources/LudoraMonetizationConfig.asset` & `Assets/Scripts/LudoVibe/Core/LudoraMonetizationConfig.cs` | `EnableAdsInRelease = 0`, `UseTestAdsInDevelopmentBuilds = 1`, `EnableGoogleAnalytics = 1`. |
| Settings & Privacy UI | `Assets/Scripts/LudoVibe/UI/ModalManager.cs` | `OpenSettings(bool inMatch)` (`L1265–1344`) exposes `PrivacyTermsBtn` (outside matches) → `OpenPrivacyLegal()` (`L1349–1390`) displaying plain-English privacy summary + `VIEW FULL PRIVACY POLICY` (`https://emperorsmartsolutions.com/ludora/privacy-policy.html`) + `BACK TO SETTINGS`. No analytics consent toggle exists yet. |
| Runtime Overlays | `Assets/Scripts/LudoVibe/UI/ForceUpdateOverlay.cs` & `Assets/Scripts/LudoVibe/UI/AuthLoginOverlay.cs` | Dynamically instantiated under `portraitViewport` via `LudoVibeApp.Ensure*Overlay()` so `Assets/Scenes/Main.unity` stays untouched. Back-key precedence handled in `LudoVibeApp.HandleBackPress()` (`L1343–1374`). |
| Persistence & Auth | `Assets/Scripts/LudoVibe/Core/GameStateManager.cs`, `Assets/PlayerAuthentication/PlayerAuthentication.cs`, `Assets/Scripts/LudoVibe/Multiplayer/UgsAuthenticationService.cs` | `GameStateManager` syncs `PlayerSaveData` to UGS Cloud Save (`ludo_vibe_unity_save_v1`); `PlayerAuthentication` stores auth choice in `ludo_vibe_auth_choice_v1`; `ForceUpdateService` caches update policy in `ludora_force_update_required_v1`. |
| Push & Crash Diagnostics | `Assets/Scripts/Push/ESSGamePushBootstrap.cs` & `Assets/Scripts/LudoVibe/Core/CrashDiagnosticsService.cs` | ESS Push runs at `AfterSceneLoad` (FCM FID + Play Integrity App Check + `POST_NOTIFICATIONS`); Crash Diagnostics uses Unity `CrashReportHandler` + local exception file. Both are completely independent of `FirebaseAnalyticsService`. |
| Automated Tests | `Assets/Tests/EditMode/MonetizationAndAnalyticsTests.cs` & `Assets/Tests/PlayMode/LudoVibePlayModeTests.cs` | EditMode tests cover GA4 sanitizer & Release Free-Only checks. PlayMode tests set `LudoVibeApp.SuppressLiveServicesForTests = true`, preserve/restore `PlayerPrefs` keys, and assert exact hierarchy paths and jargon-free text inside `Modal_PrivacyLegal`. |

---

### 2.2 Exact Firebase & App Startup Timeline (As-Is)

```text
1. Android Process Launch (before Unity C# loads)
   ├── FirebaseInitProvider (initOrder=100, directBootAware=true) initializes default FirebaseApp.
   └── FirebaseAnalytics reads merged manifest meta-data:
         • firebase_analytics_collection_enabled = false
         • google_analytics_default_allow_analytics_storage = false
         • google_analytics_default_allow_ad_storage = false
         • google_analytics_default_allow_ad_user_data = false
         • google_analytics_default_allow_ad_personalization_signals = false
         • google_analytics_adid_collection_enabled = false  [Release variant]
       => Native collection is OFF before any C# executes. (VERIFIED SAFE)

2. Unity [BeforeSceneLoad]
   └── PlayerAuthentication.InitializeAtStartup() initializes UGS Core and silently signs in
       returning players only (no analytics interaction).

3. Main.unity Awake -> LudoVibeApp.Awake()
   ├── CrashDiagnosticsService.Initialize(SuppressLiveServicesForTests)
   ├── State, Transactions, Recovery, Events, Analytics, Auth, Online, ForceUpdate created.
   ├── CloudAnalytics = new FirebaseAnalyticsService(EnableGoogleAnalytics=true)
   │     -> _analyticsConsentGranted = false, _adsConsentGranted = false
   │     -> Attached to Analytics.OnTracked
   ├── [DEV BUILD ONLY] AdMobMediatedAdService initializes UMP -> callback calls
   │     CloudAnalytics.ApplyConsent(canRequestAds, canRequestAds, canRequestAds)  <-- DEFECT #2 (coupled + auto-grants outside EEA)
   └── [RELEASE BUILD] UnavailableAdService created; ApplyConsent NEVER called.    <-- DEFECT #1 (permanently dead analytics)

4. Unity [AfterSceneLoad]
   └── ESSGamePushBootstrap.InitializePushNotifications() (async, independent FCM + App Check + POST_NOTIFICATIONS).

5. Main.unity Start -> LudoVibeApp.Start()
   ├── TryRecoverInterruptedActiveMatch() OR ShowScreenImmediate(Lobby)
   ├── If SuppressLiveServicesForTests -> return early (protects existing PlayMode tests).
   ├── ForceUpdate cached check -> if required, locks app with ForceUpdateOverlay.
   ├── await PlayerAuthentication.ServicesReady
   ├── If !Auth.IsSignedIn && Auth.NeedsWelcomeChoice -> OpenAuthLogin(isWelcomeMode: true)
   └── await State.InitializeLiveServicesAsync() -> ForceUpdate remote check -> RefreshAllViews()
```

---

### 2.3 Detailed Findings & Risk Matrix

| ID | Severity | Finding | Concrete Risk |
| :--- | :---: | :--- | :--- |
| **F-01** | **Critical** | `CloudAnalytics.ApplyConsent(...)` is unreachable in Release builds (`LudoVibeApp.cs:135–161`). | Release Firebase Analytics stays permanently disabled; no consented metrics ever flow in v1.0. |
| **F-02** | **High** | Development builds overwrite analytics consent from Google UMP's `canRequestAds` (`LudoVibeApp.cs:141–146`). | Breaks Dev/Release parity; outside EEA/UK UMP returns `canRequestAds=true` without a form, silently granting analytics without user consent. |
| **F-03** | **High** | No persistent, fail-closed consent state machine (`Unknown` / `Granted` / `Denied`). | No way to record explicit user choice, restore it safely on restart, or fail closed on missing/corrupt persisted values. |
| **F-04** | **High** | No consent withdrawal UX (`Settings → Privacy & Terms`) and no native `resetAnalyticsData()` call on revocation (`LudoraAnalyticsBridge.java:26–50`). | Users cannot withdraw or change consent in-app; cached GA4 app-instance data is not purged upon revocation. |
| **F-05** | **Medium** | `FirebaseAnalyticsService` mixes analytics and ad flags in one method and has no bridge abstraction (`FirebaseAnalyticsService.cs:70–137`). | Release builds lack a hard compile/runtime guard forcing `AD_STORAGE`/`AD_USER_DATA`/`AD_PERSONALIZATION` to `DENIED`; EditMode/PlayMode tests cannot assert exact native consent transitions or event blocking. |
| **F-06** | **Medium** | Startup overlay race between First-Launch Privacy Consent, Force Update, Match Recovery, and Auth Welcome (`LudoVibeApp.cs:178–228`). | Uncoordinated overlays could stack on top of each other or collide with `HandleBackPress()` and existing PlayMode tests. |
| **F-07** | **Low** | Stale UMP comment in `Assets/Plugins/Android/AndroidManifest.xml:36` and `docs/PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md` Data Safety analytics wording. | Misleading maintenance documentation and Play Console Data Safety text if left unaligned. |

---

## 3. Proposed Phase B Architecture (Reusing Existing Infrastructure)

The target design strictly follows the required architecture and reuses `GameplayAnalytics`, `FirebaseAnalyticsService` (`CloudAnalytics`), `LudoraAnalyticsBridge.java`, and `ModalManager.OpenPrivacyLegal()` without creating a second analytics manager or touching `Assets/Scenes/Main.unity`:

```text
App Launch (Awake)
  │
  ├── PrivacyConsentManager (loads local PlayerPrefs "ludora_privacy_consent_v1")
  │     ├── Missing / Corrupt / Unknown  ──► AnalyticsConsentState.Unknown (FAIL CLOSED)
  │     ├── Valid "granted"              ──► AnalyticsConsentState.Granted
  │     └── Valid "denied"               ──► AnalyticsConsentState.Denied
  │
  └── Immediately applies state to existing CloudAnalytics (FirebaseAnalyticsService)
        ├── Granted  ──► ANALYTICS_STORAGE=GRANTED, setAnalyticsCollectionEnabled(true)
        │                AD_STORAGE/AD_USER_DATA/AD_PERSONALIZATION = DENIED (always in Release!)
        │                Logs "app_open" once per session
        ├── Denied   ──► ANALYTICS_STORAGE=DENIED, setAnalyticsCollectionEnabled(false)
        │                (On Granted -> Denied withdrawal: also calls resetAnalyticsData())
        └── Unknown  ──► ANALYTICS_STORAGE=DENIED, setAnalyticsCollectionEnabled(false)
                         (No events dispatched; no pre-consent events buffered or replayed)

First Launch (Start — ONLY if !SuppressLiveServicesForTests && !_forceUpdateRequired && !matchRecovered)
  │
  ├── If PrivacyConsent.NeedsUserDecision (State == Unknown)
  │     └── Opens runtime PrivacyConsentOverlay (plain human copy, zero tech jargon)
  │           ├── [ALLOW]     ──► SetConsent(Granted)  -> persists & enables analytics
  │           ├── [NO THANKS] ──► SetConsent(Denied)   -> persists & keeps analytics disabled
  │           └── [Back / X]  ──► Stays Unknown (Not Decided -> keeps analytics disabled, never blocks game)
  │         └── On close -> continues cleanly to AuthLoginOverlay if Auth.NeedsWelcomeChoice
  │
  └── Returning Launch (State == Granted or Denied)
        └── No consent popup; persisted choice already restored and applied in Awake().

Anytime In-App (Settings -> Privacy & Terms -> Modal_PrivacyLegal)
  └── Interactive "Gameplay Analytics" toggle (ON / OFF)
        ├── ON  -> OFF (Withdrawal): SetConsent(Denied) -> stops collection + resetAnalyticsData() + persists
        └── OFF -> ON  (Grant):      SetConsent(Granted) -> enables collection + persists

Development Builds Only (AdMob / UMP)
  └── UMP callback updates ONLY ad consent (CloudAnalytics.ApplyAdConsent(canRequestAds, canRequestAds)).
      ZERO dependency on or mutation of PrivacyConsentManager or AnalyticsConsentGranted.
```

### 3.1 Planned Component & File Scope (Minimal Blast Radius)

| File | Action | Exact Responsibility |
| :--- | :---: | :--- |
| `Assets/Scripts/LudoVibe/Core/PrivacyConsentManager.cs` | **New** | Defines `AnalyticsConsentState { Unknown = 0, Granted = 1, Denied = 2 }`, `IPrivacyConsentStore` (injectable for pure tests; default `PlayerPrefs` key `ludora_privacy_consent_v1`), versioned JSON schema (`SchemaVersion = 1`) with strict fail-closed parsing (missing, empty, malformed JSON, wrong schema, or unrecognized state token → `Unknown` + `WasCorruptStateDetected = true`), `ApplyTo(FirebaseAnalyticsService)`, `GrantAnalyticsConsent()`, `DenyAnalyticsConsent()`, `OnConsentChanged` event. |
| `Assets/Scripts/LudoVibe/UI/PrivacyConsentOverlay.cs` | **New** | Runtime-built overlay under `portraitViewport` (matching `AuthLoginOverlay` / `ForceUpdateOverlay` → **0 diff on `Main.unity`**). Equal-prominence `ALLOW` and `NO THANKS` buttons + `VIEW PRIVACY POLICY` link (`ModalManager.PrivacyPolicyUrl`). Crisp everyday player copy (zero technical jargon: no `Firebase`, `GA4`, `UMP`, `SDK`, `Consent Mode`, `PlayerPrefs`, `AD_ID`). |
| `Assets/Plugins/Android/LudoraAnalyticsBridge.java` | **Update** | Add `private static volatile boolean sAnalyticsConsentGranted = false;` defense-in-depth gate in `logEvent()` & `setUserProperty()`. Add `resetAnalyticsData(Activity)` static method invoked on withdrawal (`Granted → Denied`). |
| `Assets/Scripts/LudoVibe/Core/FirebaseAnalyticsService.cs` | **Update** | Add `IAnalyticsBridge` seam (default `AndroidFirebaseAnalyticsBridge` on Android, safe no-op in Editor/non-Android). Add `ApplyAnalyticsConsent(bool analyticsGranted, bool resetDataOnRevoke = false)` and `ApplyAdConsent(bool adsGranted, bool adPersonalizationGranted)` (enforcing `adsGranted = false` & `adPersonalizationGranted = false` in non-Development builds). Add `LogAppOpenOnce()` and disposed-state guards. |
| `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs` | **Update** | Expose `PrivacyConsent` & `PrivacyOverlay`. Restore and apply persisted consent in `Awake()`. Decouple Dev UMP callback (`CloudAnalytics?.ApplyAdConsent(canRequestAds, canRequestAds)` only — removing analytics coupling & `app_open` from UMP). Coordinate startup precedence (`ForceUpdate` > `PrivacyConsent` > `AuthLogin`) and `HandleBackPress()`. Add `OpenPrivacyConsentPrompt()` & `SetAnalyticsConsentFromUi(bool granted)`. |
| `Assets/Scripts/LudoVibe/UI/ModalManager.cs` | **Update** | Add `AnalyticsConsentRow` + `AnalyticsConsentToggleBtn` inside existing `OpenPrivacyLegal()` (`Settings → Privacy & Terms`), preserving every existing GameObject path & test assertion (`LegalBodyPanel/LegalSummary`, `OpenPolicyBtn`, `BackToSettingsBtn`) with zero layout clipping and zero jargon. |
| `Assets/Plugins/Android/AndroidManifest.xml` | **Update** | Comment-only update on line 36 (`LudoraAnalyticsBridge activates only after independent PrivacyConsentManager resolves`). Zero permission or `<meta-data>` value changes. |
| `Assets/Tests/EditMode/PrivacyConsentTests.cs` | **New** | Comprehensive unit & regression test suite (see Section 3.3). |
| `Assets/Tests/PlayMode/LudoVibePlayModeTests.cs` | **Update** | Preserve/restore `ludora_privacy_consent_v1` in `SetUp`/`TearDown`; add PlayMode regression tests for `PrivacyConsentOverlay`, `Settings → Privacy & Terms` toggle, overlay precedence, and zero gameplay coupling. |

### 3.2 Explicit Design Safeguards & Non-Touch List

- **Untouched Assets & Infrastructure:** `Assets/Scenes/Main.unity`, `ProjectSettings/ProjectSettings.asset`, `Assets/Plugins/Android/mainTemplate.gradle`, `Assets/Plugins/Android/proguard-user.txt`, `Assets/Editor/LudoraMonetizationBuildHelper.cs`, `Assets/Scripts/Push/ESSGamePushBootstrap.cs`, `Assets/Scripts/LudoVibe/Core/GameStateManager.cs`, `ludovibe-upload.keystore`, Firebase/Google/Unity Dashboards.
- **No Gameplay or Live-Service Coupling:** Consent is stored strictly in local `PlayerPrefs` (`ludora_privacy_consent_v1`) — never inside `PlayerSaveData` or UGS Cloud Save. Ludo, Snake & Ladder, Practice Mode, coins, skins, online rooms, Google/Guest auth, ESS Push, and Force Update operate identically in `Unknown`, `Granted`, and `Denied`.
- **Android 13+ First-Launch Push Interaction:** `ESSGamePushBootstrap` runs at `AfterSceneLoad` and triggers Android's native `POST_NOTIFICATIONS` system sheet once on first launch. Because the OS dialog floats above the Unity Activity without destroying `PrivacyConsentOverlay`, both flows coexist cleanly without modifying ESS Push.
- **No Pre-Consent Buffering / Replay:** Events fired while state is `Unknown` or `Denied` are dropped by `FirebaseAnalyticsService` and never queued for retroactive upload if the player later opts in.
- **Release Ad-Consent Lock:** Even when a Release player taps `ALLOW`, `LudoraAnalyticsBridge.setConsent(...)` ALWAYS sends `ANALYTICS_STORAGE = GRANTED`, `AD_STORAGE = DENIED`, `AD_USER_DATA = DENIED`, `AD_PERSONALIZATION = DENIED`.
- **Existing Working-Tree Note:** `Assets/Resources/Fonts/LudoDisplay SDF.asset` currently shows a PlayMode dynamic font-cache modification in `git status`; it should be kept documented and reverted cleanly before any commit so no unintended font-atlas churn enters source control.

### 3.3 Planned Automated Test Coverage (Phase B/C)

**EditMode (`PrivacyConsentTests.cs`):**
1. First launch (missing key) → `AnalyticsConsentState.Unknown`, `NeedsUserDecision == true`, native `setConsent(false, false, false)` applied, `LogEvent` & `SetUserProperty` strictly blocked (0 bridge dispatches).
2. Explicit `Grant` → state becomes `Granted`, persisted, `setConsent(true, false, false)` dispatched, `app_open` logged once (not duplicated), gameplay events (`Analytics.Track`) forwarded with PII stripped.
3. Explicit `Deny` → state becomes `Denied`, `NeedsUserDecision == false`, persisted, `setConsent(false, false, false)` dispatched, `LogEvent` blocked (0 dispatches), `resetAnalyticsData` NOT unnecessarily triggered when transitioning `Unknown → Denied`.
4. Consent Withdrawal (`Granted → Denied`) → state becomes `Denied`, persisted, `setConsent(false, false, false)` dispatched, **`resetAnalyticsData()` invoked**, subsequent `Analytics.Track` / `LogEvent` / `SetUserProperty` strictly dropped.
5. Re-Grant (`Denied → Granted`) → state becomes `Granted`, persisted, `setConsent(true, false, false)` dispatched, subsequent events flow again.
6. App Restart Persistence → new `PrivacyConsentManager` + new `FirebaseAnalyticsService` reading same persisted store accurately restores `Granted` (enables collection without prompting), `Denied` (keeps disabled without prompting), and `Unknown` (keeps disabled and flags `NeedsUserDecision == true`).
7. Missing / Corrupt / Tampered Persisted State → empty string, whitespace, truncated JSON, invalid JSON, wrong `SchemaVersion`, unknown state strings (`"yes"`, `"true"`, `"1"`, `"admin"`), or null payload ALL fail closed to `Unknown` with `AnalyticsConsentGranted == false` and zero events sent.
8. Development & Release Parity / Zero UMP Coupling → calling `ApplyAdConsent(true, true)` while analytics is `Unknown` or `Denied` NEVER grants analytics; calling `ApplyAdConsent(false, false)` while analytics is `Granted` NEVER revokes analytics; in Release mode (`allowAdConsentFlags = false`), `ApplyAdConsent(true, true)` keeps `adsGranted == false` and `adPersonalizationGranted == false`.
9. Kill-Switch Respect → when `EnableGoogleAnalytics == false`, even `Granted` never dispatches native consent-enable or events.

**PlayMode (`LudoVibePlayModeTests.cs`):**
1. `PrivacyConsentOverlay` Allow / Decline / Back (`Not Decided`) transitions update `PrivacyConsent`, `CloudAnalytics.AnalyticsConsentGranted`, and persisted state cleanly; Back leaves state `Unknown` (disabled) without trapping the user.
2. `Settings → Privacy & Terms` (`Modal_PrivacyLegal`) displays the jargon-free `Gameplay Analytics` toggle, supports live withdrawal (`ON → OFF`) and re-grant (`OFF → ON`), and keeps all existing `PrivacyLegal` assertions green.
3. Overlay Precedence → `ForceUpdateOverlay` stays above and blocks `PrivacyConsentOverlay`; `PrivacyConsentOverlay` closes cleanly before `AuthLoginOverlay` opens.
4. Zero Gameplay Coupling → Ludo and Snake & Ladder matches start, roll, move, and finish identically when analytics consent is `Unknown` or `Denied`.

**Phase C Binary & Integration Verification Plan:**
- Run full EditMode + PlayMode suites (`0` failures).
- Run `ESSGamePushEditorHelper.ValidatePushSetupOrThrow()` and `LudoraMonetizationBuildHelper.ValidateProjectForAndroidBuild(...)`.
- Rebuild `LUDORA-Dev.apk` and signed `LUDORA-Release.aab`.
- Re-verify `LUDORA-Release.aab` via `jarsigner`, `aapt2`, `dexdump`, and merged Release manifest:
  - Still `0` advertising SDK dependencies/DEX classes/permissions/providers.
  - `com.ludovibe.analytics.LudoraAnalyticsBridge` present in Release DEX with `setConsent` and `resetAnalyticsData` preserved under R8.
  - Merged Release manifest keeps `firebase_analytics_collection_enabled = false`, all `google_analytics_default_allow_* = false`, and `google_analytics_adid_collection_enabled = false`.
  - Google Sign-In, ESS Push, Play Integrity App Check, and `com.emperorsmartsolutions.ludora` (`1.0.3` / `4`) remain intact.
- Document build-verified checks vs. physical-device QA checks transparently (never claiming live Firebase DebugView delivery without a physical device run).

---

## 4. Two Minor Policy Details for Confirmation Before Phase B

1. **First-launch Back-key behavior on `PrivacyConsentOverlay`:**
   - **Recommended:** Allow Back / dismiss to close the prompt while keeping state = `Unknown` (**Not Decided** → analytics stays strictly disabled, nothing persisted as granted, prompts again on next launch, and never traps or blocks the user from playing).
   - **Alternative:** Require tapping either `ALLOW` or `NO THANKS` on first launch (non-dismissible on Back, matching `AuthLoginOverlay` welcome mode).
2. **Account Deletion (`Profile → Delete`) interaction with local analytics state:**
   - **Recommended:** Keep consent state independent of UGS account deletion, OR additionally invoke `CloudAnalytics.ResetAnalyticsData()` on account deletion so the device's GA4 app-instance ID is freshly rotated when a player requests full deletion.

---

## 5. Readiness Verdict

**Phase A Read-Only Audit: COMPLETE.**  
Zero files in `Assets/`, `ProjectSettings/`, or build outputs were modified during this audit. Ready to proceed to **Phase B Implementation & Phase C Verification** upon approval.
