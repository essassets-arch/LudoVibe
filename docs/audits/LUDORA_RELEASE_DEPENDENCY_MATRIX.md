# LUDORA — Release & Development Dependency Matrix (`v1.0.5`, `versionCode 6`)

> **Policy Baseline (Approved `2026-12-22`):** **Android Live Ad-Based Release** (`EnableAdsInRelease = true`, `IsIapEnabled = false`, 100% Ad-Based `GET`, AdMob Primary + Unity Ads On-Demand Fallback) · **iOS Free-Only Fail-Closed** (`IosEnableAdsInRelease = false`).  
> See full build-variant specification in [`LUDORA_DEVELOPMENT_RELEASE_AD_MATRIX.md`](./LUDORA_DEVELOPMENT_RELEASE_AD_MATRIX.md) and Phase E binary test evidence in [`LUDORA_AD_MONETIZATION_TEST_REPORT.md`](./LUDORA_AD_MONETIZATION_TEST_REPORT.md).

## Verified Android Binary Component Matrix (`com.emperorsmartsolutions.ludora` · `1.0.5` `vc6`)

| Component / Artifact | Unity Editor | Android Dev APK (`LUDORA-Dev.apk`) | Android Signed Release AAB (`LUDORA-Release.aab`) | iOS Release (`IosEnableAdsInRelease = false`) |
| :--- | :---: | :---: | :---: | :---: |
| **Central Entry Point (`AdManager`)** | Active (`SandboxAdService`) | Active (`AdMobMediatedAdService`) | Active (`AdMobMediatedAdService`) | Active (`UnavailableAdService` fail-closed) |
| **Google AdMob SDK (`play-services-ads:25.5.0`)** | Excluded | Included (Sample Test App ID `~3347511713`) | Included (Prod App ID `~9957609312`) | Excluded / Not Initialized |
| **Google UMP SDK (`user-messaging-platform:4.0.0`)** | Mocked | Included (Debug Geography / Offline Retry) | Included (Offline Retry + TCF v2 parser) | Not Initialized |
| **Unity Ads SDK + Adapter (`4.22.0` / `4.16.6.0`)** | Excluded | Included (`testMode=true`, on-demand fallback) | Included (`testMode=false`, on-demand fallback) | Excluded |
| **Native Ad Bridge (`LudoraAdsBridge.java` / `.mm`)** | Excluded | Included in DEX (`com.ludovibe.ads.LudoraAdsBridge`) | Included in DEX (`ServerSideVerificationOptions`, `OnAdFallback`, `IABTCF_PurposeConsents`) | Compiled dormant (`IosEnableAdsInRelease = false`) |
| **`com.google.android.gms.permission.AD_ID`** | N/A | Present in merged manifest | Present in merged manifest | N/A (`NSUserTrackingUsageDescription` omitted while Free-Only) |
| **Firebase Analytics (`firebase_analytics_collection_enabled`)** | Mocked | `false` at launch (Independent `PrivacyConsentManager`) | `false` at launch (Independent `PrivacyConsentManager`) | `false` at launch |
| **ESS Push (`firebase-messaging` + `ESSFirebaseMessagingService`)** | Mocked | Included in DEX & Manifest | Included in DEX & Manifest | N/A |
| **Play Integrity App Check (`firebase-appcheck-playintegrity`)** | Excluded | Included in DEX | Included in DEX | N/A |
| **Google Sign-In (`androidx.credentials` + `googleid`)** | Mocked | Included in DEX | Included in DEX | Sign in with Apple / Guest |
| **Google Play In-App Updates (`LudoraPlayUpdateBridge`)** | Excluded | Included in DEX | Included in DEX | App Store URL redirect |
| **In-App Purchases (`IsIapEnabled`)** | `true` (`SandboxIapService`) | `false` (`UseAdBasedGetInDevelopment = true` → tests 100% Ad-Based `GET`) | `false` (`UnavailableIapService` fail-closed → 100% Ad-Based `GET`) | `false` |
| **Interstitial Cooldown / Post-Rewarded Grace** | `0s` / `0s` | `0s` / `0s` | **`60s`** / **`45s`** | Disabled |
| **Unity Stats API Key / Secret Scan** | Clean | Clean (`0` leaks) | Clean (`0` leaks) | Clean |
