# LUDORA — Development vs. Release Advertisement Configuration Matrix

**Audit Date:** `2026-12-22`  
**Application / Bundle ID:** `com.emperorsmartsolutions.ludora`  
**Current Repo Version:** `1.0.5` (`AndroidBundleVersionCode: 6`)  
**Current Product Policy:** **Live Ads Android Release (`EnableAdsInRelease = true`, `IsIapEnabled = false`)** + **Fail-Closed iOS Free-Only (`IosEnableAdsInRelease = false`)** until real iOS ad IDs are added.

---

## 1. Environment Configuration Matrix (All 5 Targets)

| Dimension | Unity Editor (Play Mode) | Android Development APK (`LUDORA-Dev.apk`) | Android Release AAB (`LUDORA-Release.aab`) | iOS Development (Future) | iOS Release (Current: Free-Only) |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Active `IAdService`** | `SandboxAdService` (instant verified token) | `AdMobMediatedAdService` (Google Sample Test IDs + Unity `testMode=true`) | `AdMobMediatedAdService` (Real AdMob Prod IDs + Unity `testMode=false`) | Currently `UnavailableAdService` *(gap: `CanRunRealIosAds` ignores `UseTestAdsInDevelopmentBuilds`)* | `UnavailableAdService` (`IosEnableAdsInRelease = false`, fail-closed) |
| **Active `IIapService`** | `SandboxIapService` (sandbox receipt) | `SandboxIapService` *(compiled under `DEBUG`)* | `UnavailableIapService` *(fail-closed, sandbox compiled out)* | `SandboxIapService` (under `DEBUG`) | `UnavailableIapService` (fail-closed) |
| **AdMob App ID** | None (no SDK calls) | `ca-app-pub-3940256099942544~3347511713` *(Sample Test)* | `ca-app-pub-9661048212416719~9957609312` *(Production)* | Blank *(not yet set)* | Blank (`IosEnableAdsInRelease = false`) |
| **AdMob Banner Unit** | Sandbox | `ca-app-pub-3940256099942544/9214589741` | `ca-app-pub-9661048212416719/9229659030` | Blank | Blank |
| **AdMob Interstitial Unit** | Sandbox | `ca-app-pub-3940256099942544/1033173712` | `ca-app-pub-9661048212416719/1295328691` | Blank | Blank |
| **AdMob Rewarded Unit** | Sandbox | `ca-app-pub-3940256099942544/5224354917` | `ca-app-pub-9661048212416719/2041434150` | Blank | Blank |
| **Unity Ads Game ID & Mode** | Sandbox | `800546376` (`testMode = true`) | `800546376` (`testMode = false`) | Blank (`testMode = true`) | Blank (`IosEnableAdsInRelease = false`) |
| **Unity Fallback Placements** | Sandbox | `BP_Banner_Android`, `BP_Interstitial_Android`, `BP_Rewarded_Android` | `BP_Banner_Android`, `BP_Interstitial_Android`, `BP_Rewarded_Android` | `BP_*_iOS` (placeholder defaults) | Disabled |
| **Interstitial Cooldown** | N/A (Editor uses `SandboxAdService`) | **`0s`** (`DisableInterstitialCooldownInDevelopment = true`) | **`45s`** currently *(recommended `60s`–`90s`, hard floor `30s`)* | N/A until enabled | Disabled |
| **Native Bridge Location** | Not compiled | `unityLibrary/src/main/java/com/ludovibe/ads/LudoraAdsBridge.java` | `unityLibrary/src/main/java/com/ludovibe/ads/LudoraAdsBridge.java` | `Assets/Plugins/iOS/LudoraIosAdsBridge.mm` (stub when pods absent) | `LudoraIosAdsBridge.mm` (no-op stub when pods absent) |
| **Variant Manifest Source** | N/A | `launcher/src/debug/AndroidManifest.xml` (Sample Test App ID + `AD_ID`) | `launcher/src/release/AndroidManifest.xml` (Prod App ID + `AD_ID`) | `Info.plist` (via `LudoraIosBuildPipeline`) | `Info.plist` (Free-Only, no SKAdNetwork/ATT ads) |
| **Google Analytics (GA4)** | No-op bridge (`PrivacyConsentManager` active) | Active after explicit `PrivacyConsentManager` grant | Active after explicit `PrivacyConsentManager` grant | Future | Future |
| **ESS Push & Google Sign-In** | Local mock / PKCE | Packaged & intact | Packaged & intact | Sign in with Apple (`LudoraIosAuthBridge.mm`) | Sign in with Apple intact |

---

## 2. Verified Android Gradle Dependencies (`Assets/Plugins/Android/mainTemplate.gradle`)

| Dependency Coordinate | Scope | Purpose | Required in Live-Ads Release? | Required in Free-Only Release? |
| :--- | :--- | :--- | :---: | :---: |
| `com.google.android.gms:play-services-ads:25.5.0` | `implementation` | Google AdMob SDK (Banner, Interstitial, Rewarded) | **Yes** | No (`debugImplementation` only) |
| `com.google.android.ump:user-messaging-platform:4.0.0` | `implementation` | Google UMP Consent SDK (GDPR/CCPA) | **Yes** | No (`debugImplementation` only) |
| `com.google.ads.mediation:unity:4.22.0.0` | `implementation` | AdMob → Unity Ads Server Mediation Adapter | **Yes** | No (`debugImplementation` only) |
| `com.unity3d.ads:unity-ads:4.22.0` | `implementation` | Unity Ads Direct Fallback SDK | **Yes** | No (`debugImplementation` only) |
| `com.google.firebase:firebase-bom:35.3.0` | `implementation` | Firebase Android BoM | **Yes** | **Yes** |
| `com.google.firebase:firebase-analytics` | `implementation` | Consent-gated GA4 Analytics | **Yes** | **Yes** |
| `com.google.firebase:firebase-messaging` | `implementation` | ESS Multi-Game Push Notifications | **Yes** | **Yes** |
| `com.google.firebase:firebase-appcheck-playintegrity` | `implementation` | Play Integrity App Check for Push API | **Yes** | **Yes** |
| `com.google.android.play:app-update:2.1.0` | `implementation` | Play Store Mandatory Update Detection | **Yes** | **Yes** |
| `androidx.credentials:credentials:1.5.0` + `credentials-play-services-auth:1.5.0` + `googleid:1.1.1` | `implementation` | Native Android Google Sign-In | **Yes** | **Yes** |

---

## 3. Verified Current Release Binary Evidence (`LUDORA-Release.aab` — `v1.0.5 vc6`)

Inspected directly from `Builds/Android/LUDORA-Release.aab` (`57,082,346` B, `2026-12-21 18:01:59`) and `Library/Bee/Android/Prj/IL2CPP/Gradle/launcher/build/intermediates/bundle_manifest/release/processApplicationManifestReleaseForBundle/AndroidManifest.xml` (`565` lines):

- **Signature (`jarsigner -verify`):** **`jar verified.`** (signed with existing `ludovibe-upload.keystore`, untouched)
- **Package & Version:** `package="com.emperorsmartsolutions.ludora"`, `android:versionCode="6"`, `android:versionName="1.0.5"`
- **AdMob App ID in Merged Release Manifest (L116-117):** `ca-app-pub-9661048212416719~9957609312` (zero Google test ID `3940256099942544` leak!)
- **AdMob App ID in Debug Variant Manifest (`launcher/src/debug/AndroidManifest.xml`):** `ca-app-pub-3940256099942544~3347511713` (Google Sample Test ID!)
- **Merged Release Permissions (`14` total):**
  1. `com.google.android.gms.permission.AD_ID`
  2. `android.permission.POST_NOTIFICATIONS`
  3. `android.permission.INTERNET`
  4. `android.permission.ACCESS_NETWORK_STATE`
  5. `android.permission.WAKE_LOCK`
  6. `com.google.android.c2dm.permission.RECEIVE`
  7. `android.permission.ACCESS_ADSERVICES_AD_ID`
  8. `android.permission.ACCESS_ADSERVICES_ATTRIBUTION`
  9. `android.permission.ACCESS_ADSERVICES_TOPICS`
  10. `android.permission.USE_BIOMETRIC`
  11. `android.permission.USE_FINGERPRINT`
  12. `com.google.android.finsky.permission.BIND_GET_INSTALL_REFERRER_SERVICE`
  13. `android.permission.FOREGROUND_SERVICE`
  14. `com.emperorsmartsolutions.ludora.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION`
- **Key Providers/Services Present in Merged Release Manifest:**
  - `com.google.android.gms.ads.MobileAdsInitProvider` (L300)
  - `com.unity3d.services.core.configuration.AdsSdkInitializer` (L353)
  - `com.ess.notifications.ESSFirebaseMessagingService` (L120)
  - `firebase_analytics_collection_enabled = false` + all 4 `google_analytics_default_allow_* = false` (L134–147)
- **Secret Hygiene:** Zero Unity Stats API Key, Organization Core ID, or keystore credentials anywhere in `Assets/`, `LudoraMonetizationConfig.asset`, `codemagic.yaml`, or compiled binaries.

---

## 4. Build Configuration Findings to Fix in Phase B

1. **Empty Legacy Doc (`docs/audits/LUDORA_RELEASE_DEPENDENCY_MATRIX.md`):** Currently `3` bytes; superseded by this verified matrix.
2. **Android Dev Build IAP Sandbox Mismatch (`EconomyAndServices.cs:206`):** In Android Development builds (`Debug.isDebugBuild == true`), `ServiceProviderFactory.CreateDefaultIapService()` returns `SandboxIapService` (`IsIapEnabled == true`), which causes Shop buttons to look like IAP purchases in `LUDORA-Dev.apk` instead of testing the **exact Release Ad-Based `GET` flow** (`Watch (X/Y)` / Rewarded Ads)! **Recommended fix:** Add an explicit `UseAdBasedGetInDevelopment` (default `true`, or return `UnavailableIapService` unless IAP is explicitly enabled in config) so `LUDORA-Dev.apk` tests the **exact same 100% Ad-Based `GET` UX** as `LUDORA-Release.aab`!
3. **Reserved AdMob Unit IDs (`LudoraMonetizationConfig.asset:19-21`):** `RewardedInterstitialAdUnitId`, `NativeAdvancedAdUnitId`, and `AppOpenAdUnitId` are populated in the asset and validated by `LudoraMonetizationConfig`, though none of those 3 formats are invoked at runtime (kept cleanly inactive until explicitly designed & approved).
4. **iOS Test Ads Parity (`LudoraMonetizationConfig.cs:225`):** `CanRunRealIosAds` does not yet support iOS Google test IDs when `isDevelopmentBuild && UseTestAdsInDevelopmentBuilds` (acceptable while iOS stays Free-Only; document cleanly).
