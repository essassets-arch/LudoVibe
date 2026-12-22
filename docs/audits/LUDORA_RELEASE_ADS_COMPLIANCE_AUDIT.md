# LUDORA v1.0 — Phase A Read-Only Release Advertising SDK & Manifest Compliance Audit

**Audit Date:** `2026-12-21`  
**Audit Mode:** **READ-ONLY** (Zero source, config, manifest, Gradle, keystore, or build files modified)  
**Project Root:** `D:\LudoVibe`  
**Product Name / Application ID:** **`LUDORA`** / **`com.emperorsmartsolutions.ludora`**  
**Current Version:** `1.0.3` (`AndroidBundleVersionCode: 4`)  
**Unity Editor / Build Toolchain:** Unity `6000.6.11f1`, AGP `9.1.1`, Gradle `9.3.1`, Google Services Plugin `4.6.0`, Compile/Target SDK `36`, Min SDK `26`, IL2CPP ARM64, R8 Release Minification ON  
**Audited Release Binary:** `D:\LudoVibe\Builds\Android\LUDORA-Release.aab` (`56,951,085` bytes / `54.31 MB`, built `2026-12-19 19:40:21 +05:30`)

---

## Executive Verdict: **FAIL (NON-COMPLIANT FOR "NO ADS" FREE-ONLY v1.0 RELEASE)**

Although `LudoraMonetizationConfig.asset` sets `EnableAdsInRelease: 0` (fail-closed at C# runtime) and `LudoraMonetizationBuildHelper.cs` removes `com.google.android.gms.ads.MobileAdsInitProvider` from the manifest, **the currently built `LUDORA-Release.aab` is NOT free of advertising SDKs, advertising permissions, or auto-initializing ad components**.

Direct binary inspection of `LUDORA-Release.aab`, `base/manifest/AndroidManifest.xml`, `BUNDLE-METADATA/com.android.tools.build.libraries/dependencies.pb`, `base/dex/classes.dex`, and `manifest-merger-release-report.txt` proves **6 P0 compliance defects**:

| ID | Severity | Defect Summary (Verified Directly in `LUDORA-Release.aab`) |
| :---: | :---: | :--- |
| **`ADS-P0-01`** | **CRITICAL** | **All 4 Advertising SDKs are packaged in the Release AAB** (`play-services-ads:25.5.0`, `user-messaging-platform:4.0.0`, `com.google.ads.mediation:unity:4.22.0.0`, `com.unity3d.ads:unity-ads:4.22.0`) plus ad-only transitives (`play-services-ads-api`, `coherencelib` + `libunitycoherencenative.so`, `work-runtime`, `room-runtime`, `browser`, `webkit`, `hsdp`, `play-services-appset`, `play-services-cronet`) — recorded inside `dependencies.pb` (scanned by Google Play SDK Index) and adding **`2,082` named ad-SDK DEX classes** + `~7.7 MB` AAB bloat. |
| **`ADS-P0-02`** | **CRITICAL** | **Unity Ads Auto-Initializes on Cold Start in Release (`AdsSdkInitializer` Missed!):** While `MobileAdsInitProvider` was removed, **`com.unity3d.services.core.configuration.AdsSdkInitializer`** remains active inside `androidx.startup.InitializationProvider` in `base/manifest/AndroidManifest.xml` and executes automatically at app process startup before C# loads. |
| **`ADS-P0-03`** | **CRITICAL** | **`com.google.android.gms.permission.AD_ID` is present in `LUDORA-Release.aab`** from **7 merged sources**: hardcoded in `Assets/Plugins/Android/AndroidManifest.xml`, injected by `play-services-ads-api` & `unity-ads`, **AND transitively injected by `firebase-analytics`** (`play-services-measurement-api`, `play-services-measurement-impl`, `play-services-measurement-sdk-api`, `play-services-ads-identifier`). |
| **`ADS-P0-04`** | **HIGH** | **3 Android Privacy Sandbox AdServices permissions + `FOREGROUND_SERVICE` + Ad Activities/Services/Queries are merged into Release:** `ACCESS_ADSERVICES_AD_ID`, `ACCESS_ADSERVICES_ATTRIBUTION`, `ACCESS_ADSERVICES_TOPICS`, `FOREGROUND_SERVICE` (from `work-runtime`), `AdActivity`, `AdService`, `OutOfContextTestingActivity`, `NotificationHandlerActivity`, `FullScreenWebViewDisplay`, `AdTaskRemovalDetectionService`, `<uses-library android:name="android.ext.adservices">`, MRAID `sms`/`tel:`/`calendar` queries, and 8 app-store `<queries>`. |
| **`ADS-P0-05`** | **HIGH** | **`proguard-user.txt` forces R8 to retain all ad SDK classes in Release** (`-keep class com.ludovibe.ads.**`, `com.google.android.gms.ads.**`, `com.google.android.ump.**`, `com.google.ads.mediation.unity.**`, `com.unity3d.ads.**`), inflating `base/dex/classes.dex` to `8.53 MB` (`9,581` classes) and `proguard.map` to `55.48 MB`. |
| **`ADS-P0-06`** | **MEDIUM** | **`LudoraAdsBridge.java` lives in `Assets/Plugins/Android/` (`src/main/java`)**, causing Unity/Gradle to compile it unconditionally into Release (`com.ludovibe.ads.*`: `6` DEX classes) and blocking naive `debugImplementation` scoping unless moved to a debug-only Gradle source set. |

---

## 1. Inspected Files & Artifacts Inventory

| Category | Audited Path | Findings Summary |
| :--- | :--- | :--- |
| **Project Settings** | [ProjectSettings.asset](file:///d:/LudoVibe/ProjectSettings/ProjectSettings.asset) | `productName: LUDORA`, `applicationIdentifier` = `com.emperorsmartsolutions.ludora` (Android & Standalone), `bundleVersion: 1.0.3`, `AndroidBundleVersionCode: 4`, `minSdk: 26`, `targetSdk: 36`, `AndroidMinifyRelease: 1`, `AndroidFilterTouchesWhenObscured: 1`, `androidUseCustomKeystore: 1` (`ludovibe-upload.keystore`, alias `ludovibe_upload`), `cloudProjectId: 8946862a-0fd6-4685-a1f7-f493817af275`. Zero stale `com.emperorsmartsolutions.ludovibe` references in `Assets/` or `ProjectSettings/`. |
| **Custom Manifest** | [AndroidManifest.xml](file:///d:/LudoVibe/Assets/Plugins/Android/AndroidManifest.xml) | Unconditionally declares `<uses-permission android:name="com.google.android.gms.permission.AD_ID" />` (line 16). Sets `firebase_analytics_collection_enabled = false` and Consent Mode defaults to `false`. Does **not** yet set `google_analytics_adid_collection_enabled = false` or `tools:node="remove"` for Release. |
| **Gradle Templates** | [mainTemplate.gradle](file:///d:/LudoVibe/Assets/Plugins/Android/mainTemplate.gradle), [launcherTemplate.gradle](file:///d:/LudoVibe/Assets/Plugins/Android/launcherTemplate.gradle), [baseProjectTemplate.gradle](file:///d:/LudoVibe/Assets/Plugins/Android/baseProjectTemplate.gradle), [gradleTemplate.properties](file:///d:/LudoVibe/Assets/Plugins/Android/gradleTemplate.properties) | `mainTemplate.gradle` lines 19–22 declare all 4 ad SDKs using `implementation` (applied to BOTH `debug` and `release`). `launcherTemplate.gradle` applies `com.google.gms.google-services`. |
| **ProGuard / R8** | [proguard-user.txt](file:///d:/LudoVibe/Assets/Plugins/Android/proguard-user.txt) | Lines 57–65 unconditionally `-keep` `com.ludovibe.ads.**`, `com.google.android.gms.ads.**`, `com.google.android.ump.**`, `com.google.ads.mediation.unity.**`, and `com.unity3d.ads.**` in Release builds. |
| **EDM4U / UPM** | `Assets/**`, [manifest.json](file:///d:/LudoVibe/Packages/manifest.json), `com.ess.multigame-notifications` | **Zero EDM4U `*Dependencies.xml` files exist.** Zero ad packages in `Packages/manifest.json`. `com.ess.multigame-notifications` contains zero ad SDK or `AD_ID` references; its `ESSNotificationValidator` requires only `firebase-messaging` and `firebase-appcheck-playintegrity` in `mainTemplate.gradle` (which remain untouched). |
| **Monetization Config** | [LudoraMonetizationConfig.asset](file:///d:/LudoVibe/Assets/Resources/LudoraMonetizationConfig.asset), [LudoraMonetizationConfig.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/LudoraMonetizationConfig.cs) | `EnableAdsInRelease: 0`, `UseTestAdsInDevelopmentBuilds: 1`, `EnableGoogleAnalytics: 1`; all 5 production ID fields are empty. `CanRunRealAds(false)` returns `false`; `CanRunRealAds(true)` returns `true`. |
| **Build Hooks** | [LudoraMonetizationBuildHelper.cs](file:///d:/LudoVibe/Assets/Editor/LudoraMonetizationBuildHelper.cs), [LudoVibeBuildPipeline.cs](file:///d:/LudoVibe/Assets/Editor/LudoVibeBuildPipeline.cs), [LudoVibeReleaseConfigTool.cs](file:///d:/LudoVibe/Assets/Editor/LudoVibeReleaseConfigTool.cs) | `LudoraMonetizationBuildHelper` (callbackOrder `30`) removes ONLY `MobileAdsInitProvider` when `appId` is blank; it never removes ad dependencies, `AD_ID`, `ACCESS_ADSERVICES_*`, `AdsSdkInitializer`, or `LudoraAdsBridge.java` from Release. `BuildAndroidDevelopmentApk()` invokes Gradle `assembleDebug`; `BuildAndroidReleaseAab()` invokes Gradle `bundleRelease`. |
| **Runtime Ad & App Code** | [LudoVibeApp.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs), [AdMobMediatedAdService.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/AdMobMediatedAdService.cs), [EconomyAndServices.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/EconomyAndServices.cs), [LudoraAdsBridge.java](file:///d:/LudoVibe/Assets/Plugins/Android/LudoraAdsBridge.java) | In Release (`Debug.isDebugBuild == false` & `EnableAdsInRelease == false`), `LudoVibeApp.Awake()` falls back to `UnavailableAdService` and `UnavailableIapService` (fail-closed; `Sandbox*` compiled out). However, `AdMobMediatedAdService.CreateAndInitialize(...)` is not compile-guarded out of Release C# IL, and `LudoraAdsBridge.java` is unconditionally compiled into `unityLibrary/src/main/java`. |
| **Generated Manifests & Reports** | `Library/Bee/Android/Prj/IL2CPP/Gradle/launcher/build/intermediates/bundle_manifest/release/.../AndroidManifest.xml`, `manifest-merger-release-report.txt`, `manifest-merger-debug-report.txt` | Full merger decision tree verified line-by-line (1,579 lines in Release report). |
| **Built Binaries** | `Builds/Android/LUDORA-Release.aab` (`2026-12-19`), `Builds/Android/LUDORA-Dev.apk` (`2026-12-18`) | Direct inspection of AAB `base/manifest/AndroidManifest.xml`, `dependencies.pb`, `base/dex/classes.dex`, and `base/lib/arm64-v8a/`. *(Note: `LUDORA-Dev.apk` on disk is stale — built `2026-12-18` before Push/Ads were added on `2026-12-19`.)* |

---

## 2. Complete Advertising SDK & Transitive Dependency Inventory

### 2.1 Direct Advertising Dependencies (Currently `implementation` in `mainTemplate.gradle`)

| Maven Coordinate | Version | Purpose | Currently in Release AAB? | Required in Free-Only v1.0 Release? |
| :--- | :---: | :--- | :---: | :---: |
| `com.google.android.gms:play-services-ads` | `25.5.0` | Google AdMob SDK | **YES** (`dependencies.pb` + `658` DEX classes) | **NO — Exclude** |
| `com.google.android.ump:user-messaging-platform` | `4.0.0` | Google UMP Ad Consent SDK | **YES** (`dependencies.pb` + `19` DEX classes) | **NO — Exclude** |
| `com.google.ads.mediation:unity` | `4.22.0.0` | AdMob ↔ Unity Ads Mediation Adapter | **YES** (`dependencies.pb` + `32` DEX classes) | **NO — Exclude** |
| `com.unity3d.ads:unity-ads` | `4.22.0` | Unity Ads SDK | **YES** (`dependencies.pb` + `1,366` DEX classes) | **NO — Exclude** |

### 2.2 Transitive Dependencies Pulled ONLY by Advertising SDKs (Eliminated Automatically Once Direct Ad SDKs Move to `debugImplementation`)

Verified from Gradle Maven POM files in `C:\Users\SYSTEM3\.gradle\caches\modules-2\files-2.1` and `LUDORA-Release.aab`:

| Transitive Coordinate | Version | Pulled By | Unwanted Artifacts Injected Into Release Today |
| :--- | :---: | :--- | :--- |
| `com.google.android.gms:play-services-ads-api` | `25.5.0` | `play-services-ads` | `AdActivity`, `AdService`, `OutOfContextTestingActivity`, `NotificationHandlerActivity`, `OPTIMIZE_AD_LOADING`, `OPTIMIZE_INITIALIZATION`, `AD_ID`, `ACCESS_ADSERVICES_*`, MRAID `<queries>` (`sms`, `tel:`, `calendar`, `CustomTabsService`, `https`) |
| `com.unity3d.coherence:coherencelib` | `0.3.0` | `unity-ads:4.22.0` | Native `base/lib/arm64-v8a/libunitycoherencenative.so` (`649,800` B) + `12` DEX classes |
| `androidx.work:work-runtime` & `work-runtime-ktx` | `2.7.0` | `play-services-ads-api`, `unity-ads` | `FOREGROUND_SERVICE` permission, `WorkManagerInitializer`, `SystemAlarmService`, `SystemJobService`, `SystemForegroundService`, 6 broadcast receivers (`BOOT_COMPLETED`, `CONNECTIVITY_CHANGE`, etc.) |
| `androidx.room:room-runtime` & `androidx.sqlite:*` | `2.2.5` / `2.1.0` | `work-runtime` | `MultiInstanceInvalidationService` |
| `com.google.android.play:hsdp` | `2.0.1` | `play-services-ads-api` | `HsdpShimActivity`, `com.android.vending` query |
| `com.google.android.gms:play-services-appset` | `16.0.1` | `play-services-ads` | `play-services-appset.properties` |
| `com.google.android.gms:play-services-cronet` & `org.chromium.net:cronet-api` | `18.0.1` / `72.3626.96` | `unity-ads` | `play-services-cronet.properties` |
| `androidx.browser:browser` | `1.8.0` | `play-services-ads` | Custom Tabs browser library |
| `androidx.webkit:webkit` | `1.12.1` | `play-services-ads`, `unity-ads` | WebView ad rendering helpers |
| `androidx.datastore:datastore*` | `1.1.7` | `play-services-ads`, `unity-ads` | `libdatastore_shared_counter.so` (`7,112` B) |
| `com.squareup.okhttp3:okhttp` & `protobuf-kotlin-lite` | `3.12.13` / `3.25.6` | `unity-ads` | `okhttp3/internal/publicsuffix/publicsuffixes.gz`, `.proto` files |

### 2.3 Transitive Ad-Related Dependencies ALSO Pulled by `com.google.firebase:firebase-analytics:24.0.0` (Critical Nuance!)

Verified directly from `play-services-measurement-api:24.0.0` and `play-services-measurement-impl:24.0.0` POMs + `manifest-merger-release-report.txt`:

| Transitive Coordinate | Version | Pulled By (Non-Ad SDK) | Manifest Impact Even After Removing All 4 Ad SDKs |
| :--- | :---: | :--- | :--- |
| `com.google.android.gms:play-services-ads-identifier` | `18.0.0` | `firebase-analytics` (`play-services-measurement-api` & `measurement-impl`) | **Merges `com.google.android.gms.permission.AD_ID`!** |
| `com.google.android.gms:play-services-measurement-api` / `measurement-impl` / `measurement-sdk-api` | `24.0.0` | `firebase-analytics:24.0.0` | **Merges `com.google.android.gms.permission.AD_ID`, `ACCESS_ADSERVICES_AD_ID`, and `ACCESS_ADSERVICES_ATTRIBUTION`!** |
| `androidx.privacysandbox.ads:ads-adservices` & `ads-adservices-java` | `1.1.0-beta11` | `play-services-measurement-impl:24.0.0` | **Merges `<uses-library android:name="android.ext.adservices" android:required="false" />`** (`0` DEX classes kept under R8). |

> **Key Architectural Consequence:** Simply removing the 4 advertising SDKs and deleting `AD_ID` from `Assets/Plugins/Android/AndroidManifest.xml` **will NOT remove `AD_ID`, `ACCESS_ADSERVICES_AD_ID`, or `ACCESS_ADSERVICES_ATTRIBUTION` from the Release AAB**, because `firebase-analytics` re-injects them during manifest merging. The Release variant manifest **MUST** apply explicit `tools:node="remove"` directives AND set `<meta-data android:name="google_analytics_adid_collection_enabled" android:value="false" />` (Google's official Firebase Analytics pattern for zero-AD_ID apps).

### 2.4 Non-Advertising Dependencies (Must Remain Intact in Release)

| Feature | Direct Dependencies in `mainTemplate.gradle` | Verified Required? |
| :--- | :--- | :---: |
| **Google Sign-In (Android Credential Manager)** | `androidx.credentials:credentials:1.5.0`, `androidx.credentials:credentials-play-services-auth:1.5.0`, `com.google.android.libraries.identity.googleid:googleid:1.1.1` *(transitively uses `play-services-auth`, `play-services-base`, `play-services-basement`, `play-services-tasks`, `androidx.biometric`)* | **YES — Preserve** |
| **ESS Push Notifications & Play Integrity App Check** | `com.google.firebase:firebase-bom:35.3.0`, `com.google.firebase:firebase-messaging` (`26.0.3`), `com.google.firebase:firebase-appcheck-playintegrity` (`20.1.1`) *(transitively uses `play-services-cloud-messaging`, `com.google.android.play:integrity:1.4.0`)* | **YES — Preserve** |
| **Firebase Analytics (GA4)** | `com.google.firebase:firebase-analytics` (`24.0.0` via BoM) | **YES — Preserve** (with `AD_ID` / `ACCESS_ADSERVICES_*` removed & `google_analytics_adid_collection_enabled=false`) |
| **Unity Engine & Runtime** | `com.unity3d.insights` (AAR), `androidx.appcompat:1.6.1`, `androidx.core:1.9.0`, `androidx.constraintlayout:2.1.4`, `androidx.games:games-activity:4.4.0`, `androidx.games:games-frame-pacing:2.1.2` | **YES — Preserve** |

---

## 3. Complete `AD_ID` & AdServices Permission Provenance (`manifest-merger-release-report.txt`)

Every single source contributing advertising permissions into `LUDORA-Release.aab`:

| Permission in `LUDORA-Release.aab` | Exact Sources from `manifest-merger-release-report.txt` | Removal Strategy in Release |
| :--- | :--- | :--- |
| **`com.google.android.gms.permission.AD_ID`** | 1. `Assets/Plugins/Android/AndroidManifest.xml:16` (`[:unityLibrary]`)<br>2. `play-services-ads-api:25.5.0`<br>3. `unity-ads:4.22.0`<br>4. `play-services-measurement-impl:24.0.0` *(Firebase Analytics)*<br>5. `play-services-measurement-api:24.0.0` *(Firebase Analytics)*<br>6. `play-services-ads-identifier:18.0.0` *(Firebase Analytics + AdMob)*<br>7. `play-services-measurement-sdk-api:24.0.0` *(Firebase Analytics)* | Remove from `src/main/AndroidManifest.xml`, exclude Ad SDKs from Release, AND add `tools:node="remove"` in Release manifest + `google_analytics_adid_collection_enabled = false`. |
| **`android.permission.ACCESS_ADSERVICES_AD_ID`** | 1. `play-services-ads-api:25.5.0`<br>2. `play-services-measurement-api:24.0.0` *(Firebase Analytics)*<br>3. `play-services-measurement-sdk-api:24.0.0` *(Firebase Analytics)* | Exclude Ad SDKs from Release + add `tools:node="remove"` in Release manifest. |
| **`android.permission.ACCESS_ADSERVICES_ATTRIBUTION`** | 1. `play-services-ads-api:25.5.0`<br>2. `unity-ads:4.22.0`<br>3. `play-services-measurement-api:24.0.0` *(Firebase Analytics)*<br>4. `play-services-measurement-sdk-api:24.0.0` *(Firebase Analytics)* | Exclude Ad SDKs from Release + add `tools:node="remove"` in Release manifest. |
| **`android.permission.ACCESS_ADSERVICES_TOPICS`** | 1. `play-services-ads-api:25.5.0`<br>2. `unity-ads:4.22.0` | Eliminated automatically once Ad SDKs move to `debugImplementation` (+ explicit `tools:node="remove"` defense-in-depth in Release manifest). |
| **`android.permission.FOREGROUND_SERVICE`** | 1. `androidx.work:work-runtime:2.7.0` *(pulled only by `play-services-ads-api` & `unity-ads`)* | Eliminated automatically once Ad SDKs move to `debugImplementation`. |

---

## 4. Advertising Providers, Components & Initialization Entry Points

### 4.1 Manifest Providers & Auto-Initializers in `LUDORA-Release.aab`

| Component | Source Artifact | Status in Current `LUDORA-Release.aab` | Risk |
| :--- | :--- | :---: | :--- |
| `com.google.android.gms.ads.MobileAdsInitProvider` | `play-services-ads-api:25.5.0` | **REMOVED** (`tools:node="remove"` injected by `LudoraMonetizationBuildHelper.cs`) | Only masked the symptom; SDK still bundled. |
| **`com.unity3d.services.core.configuration.AdsSdkInitializer`** | **`com.unity3d.ads:unity-ads:4.22.0`** | **ACTIVE inside `androidx.startup.InitializationProvider`!** | **P0: Auto-executes on process cold start in Release!** |
| `androidx.work.WorkManagerInitializer` | `androidx.work:work-runtime:2.7.0` (pulled by AdMob/Unity Ads) | **ACTIVE inside `androidx.startup.InitializationProvider`** | Unnecessary background job scheduler + `FOREGROUND_SERVICE` + 6 receivers. |
| `com.google.firebase.provider.FirebaseInitProvider` | `firebase-common:23.0.0` | **ACTIVE** | Required for ESS Push (`firebase-messaging`, `appcheck`) and Analytics. Keep. |

### 4.2 Other Ad Components Currently Merged into `LUDORA-Release.aab`
- **Activities:** `com.google.android.gms.ads.AdActivity`, `com.google.android.gms.ads.OutOfContextTestingActivity`, `com.google.android.gms.ads.NotificationHandlerActivity`, `com.unity3d.ads.adplayer.FullScreenWebViewDisplay`, `com.google.android.play.core.hsdp.service.HsdpShimActivity`.
- **Services:** `com.google.android.gms.ads.AdService`, `com.unity3d.ads.adplayer.AdTaskRemovalDetectionService`, `androidx.work.impl.*` (3 services), `androidx.room.MultiInstanceInvalidationService`.
- **Meta-Data:** `com.google.android.gms.ads.flag.OPTIMIZE_AD_LOADING = true`, `com.google.android.gms.ads.flag.OPTIMIZE_INITIALIZATION = true`.
- **Queries:** MRAID (`sms`, `tel:`, `vnd.android.cursor.dir/event`, `CustomTabsService`, `https`), `com.attribution.REFERRAL_PROVIDER`, and 8 store packages (`com.android.vending`, `com.google.market`, `com.amazon.venezia`, `com.sec.android.app.samsungapps`, `com.xiaomi.market`, `com.huawei.appmarket`, `com.oppo.market`, `com.bbk.appstore`).
- **DEX Package Counts (`base/dex/classes.dex`, `9,581` total classes):**
  - `com.google.android.gms.ads.*`: `658`
  - `com.google.android.gms.internal.ads.*`: `1` *(plus obfuscated internal classes)*
  - `com.google.android.ump.*`: `19`
  - `com.google.ads.mediation.*`: `32`
  - `com.unity3d.ads.*`: `1,336`
  - `com.unity3d.services.*`: `30`
  - `com.ludovibe.ads.*`: `6`

### 4.3 Code-Level Advertising Entry Points

| Layer | File & Location | Behavior Today |
| :--- | :--- | :--- |
| **C# Bootstrap** | [LudoVibeApp.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs#L134-L157) | On Android (`!UNITY_EDITOR`), checks `monetizationCfg.CanRunRealAds(Debug.isDebugBuild)`. In Release (`EnableAdsInRelease == false`), skips `AdMobMediatedAdService` and binds `UnavailableAdService`. In Development (`Debug.isDebugBuild == true`), initializes `AdMobMediatedAdService` with Google sample test IDs. |
| **C# Ad Service** | [AdMobMediatedAdService.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/AdMobMediatedAdService.cs#L99-L273) | Calls `com.ludovibe.ads.LudoraAdsBridge` via `AndroidJavaClass` JNI reflection (`initializeWithConsent`, `isRewardedReady`, `showRewarded`, `isInterstitialReady`, `showInterstitial`, `setBannerVisible`, `showPrivacyOptionsForm`). Never instantiated in Release, but still compiled into IL. |
| **Java Native Bridge** | [LudoraAdsBridge.java](file:///d:/LudoVibe/Assets/Plugins/Android/LudoraAdsBridge.java) | Imports `com.google.android.gms.ads.*` and `com.google.android.ump.*`; calls `UserMessagingPlatform.getConsentInformation(...)` and `MobileAds.initialize(...)`. **Currently placed in `src/main/java` and compiled into Release.** |
| **Fail-Closed UI Gates** | [LobbyScreenView.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/LobbyScreenView.cs), [ShopScreenView.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/ShopScreenView.cs), [InventoryScreenView.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/InventoryScreenView.cs), [ModalManager.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/ModalManager.cs) | Properly gated on `_app.IsAdsEnabled` / `_app.IsIapEnabled` (`UnavailableAdService` → `false`). Zero dead ad buttons appear in Release; Shop shows `FREE PLAY EDITION`. |

---

## 5. Development vs. Release Build Behavior Analysis

| Dimension | Current Development APK (`BuildOptions.Development`) | Current Release AAB (`BuildOptions.None`) | Target After Phase B |
| :--- | :--- | :--- | :--- |
| **Unity Gradle Task** | `:launcher:assembleDebug` (`debug` buildType) | `:launcher:bundleRelease` (`release` buildType) | Same (native Gradle variants) |
| **`Debug.isDebugBuild`** | `true` | `false` | Same |
| **Signing Config** | Unity Debug Keystore (`useCustomKeystore = false`) | External Upload Keystore (`ludovibe-upload.keystore`) | Unchanged |
| **AdMob / Unity Ads / UMP JARs/AARs** | Included (`implementation`) | **Included (`implementation`) — DEFECT** | **`debugImplementation` ONLY (excluded from Release)** |
| **`LudoraAdsBridge.java`** | Compiled (`src/main/java`) | **Compiled (`src/main/java`) — DEFECT** | **`src/debug/java` ONLY (absent from Release)** |
| **`AD_ID` & `ACCESS_ADSERVICES_*`** | Present (needed for test ads) | **Present (7 sources) — DEFECT** | **Debug: Present; Release: `tools:node="remove"` + `google_analytics_adid_collection_enabled=false`** |
| **`APPLICATION_ID` meta-data** | Sample test App ID injected by postprocessor | Omitted (`MobileAdsInitProvider` removed) | **Debug: Sample test App ID in `src/debug/AndroidManifest.xml`; Release: Zero AdMob meta-data/providers** |
| **Unity Ads `AdsSdkInitializer`** | Present | **Present & active — DEFECT** | **Debug: Present; Release: Absent (SDK excluded)** |
| **R8 Ad Keep Rules** | N/A (`minifyDebug = false`) | **Retains 2,082 ad classes — DEFECT** | **Removed from Release `proguard-user.txt`** |
| **Runtime `IAdService`** | `AdMobMediatedAdService` (Google sample test ads) | `UnavailableAdService` (fail-closed) | Same (+ compile-time `#if DEVELOPMENT_BUILD` guard in Release) |

---

## 6. Is UMP Required by Any Remaining Release Functionality?

**NO.** Verified across the entire repository:
1. Only [LudoraAdsBridge.java](file:///d:/LudoVibe/Assets/Plugins/Android/LudoraAdsBridge.java) imports `com.google.android.ump.*`.
2. Zero Release features (Google Sign-In, UGS Auth/Cloud Save/Relay/Remote Config, ESS Push Notifications, Crash Diagnostics, Force Update, Gameplay) depend on UMP.
3. **Important Dependency Note for the Next Task (Independent Firebase Analytics Consent):**
   - Today, [LudoVibeApp.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs#L143) only calls `CloudAnalytics?.ApplyConsent(...)` inside the `AdMobMediatedAdService` UMP callback.
   - Because UMP is excluded from Free-Only v1.0 Release, `FirebaseAnalyticsService` safely remains consent-disabled (`firebase_analytics_collection_enabled = false`) during this P0 task and will be wired to an **independent, non-UMP Privacy/Consent Manager** in the immediate follow-up task (strictly keeping `Analytics Consent` decoupled from `Advertising Consent`).

---

## 7. Proposed Phase B Controlled Implementation Plan (Awaiting Your Approval)

No files have been modified during Phase A. Upon your approval, Phase B will apply the cleanest, officially supported **Unity + Android Gradle build-variant architecture** (zero reliance on runtime-only flags):

1. **Move `LudoraAdsBridge.java` to Debug-Only Template Source:**
   - Remove `Assets/Plugins/Android/LudoraAdsBridge.java` from Unity's unconditional `src/main/java` plugin path and relocate it to `Assets/Editor/AndroidTemplates/debug/java/com/ludovibe/ads/LudoraAdsBridge.java.txt` (or `.java` under an excluded folder).
   - In `LudoraMonetizationBuildHelper.OnPostGenerateGradleAndroidProject`, copy it **only into `unityLibrary/src/debug/java/com/ludovibe/ads/LudoraAdsBridge.java`** (and explicitly delete any stale copy in `src/main/java` or `src/release/java`).
2. **Scope All 4 Ad SDKs to `debugImplementation` in `Assets/Plugins/Android/mainTemplate.gradle`:**
   - Change `implementation` → `debugImplementation` for `play-services-ads:25.5.0`, `user-messaging-platform:4.0.0`, `com.google.ads.mediation:unity:4.22.0.0`, and `com.unity3d.ads:unity-ads:4.22.0`.
   - Keep `androidx.credentials:*`, `googleid:1.1.1`, `firebase-bom:35.3.0`, `firebase-messaging`, `firebase-appcheck-playintegrity`, and `firebase-analytics` on `implementation` untouched.
3. **Variant-Specific Manifests & `AD_ID` / AdServices Stripping:**
   - Remove `<uses-permission android:name="com.google.android.gms.permission.AD_ID" />` from `Assets/Plugins/Android/AndroidManifest.xml` (`src/main`).
   - Add `<meta-data android:name="google_analytics_adid_collection_enabled" android:value="false" />` to Release manifest.
   - Have `LudoraMonetizationBuildHelper.OnPostGenerateGradleAndroidProject` generate:
     - **`unityLibrary/src/debug/AndroidManifest.xml`**: Declares `com.google.android.gms.permission.AD_ID` + Google sample test `com.google.android.gms.ads.APPLICATION_ID` (`ca-app-pub-3940256099942544~3347511713`, when `UseTestAdsInDevelopmentBuilds` is true).
     - **`unityLibrary/src/release/AndroidManifest.xml`**: Declares `tools:node="remove"` for `com.google.android.gms.permission.AD_ID`, `android.permission.ACCESS_ADSERVICES_AD_ID`, `android.permission.ACCESS_ADSERVICES_ATTRIBUTION`, and `android.permission.ACCESS_ADSERVICES_TOPICS`, plus `<meta-data android:name="google_analytics_adid_collection_enabled" android:value="false" />`.
4. **Remove Ad-SDK R8 Keep Rules from `Assets/Plugins/Android/proguard-user.txt`:**
   - Remove `-keep` rules for `com.ludovibe.ads.**`, `com.google.android.gms.ads.**`, `com.google.android.ump.**`, `com.google.ads.mediation.unity.**`, and `com.unity3d.ads.**` so Release R8 never retains any ad-related classes (Debug does not run R8). Keep all Auth, Push, App Check, and Firebase Analytics rules intact.
5. **C# Defense-in-Depth & Pre-Build Compliance Gate:**
   - Guard `AdMobMediatedAdService.CreateAndInitialize(...)` in `LudoVibeApp.cs` with `#if UNITY_ANDROID && !UNITY_EDITOR && DEVELOPMENT_BUILD` for Free-Only v1.0 so Release builds unconditionally bind `UnavailableAdService` at compile time.
   - Strengthen `LudoraMonetizationBuildHelper.OnPreprocessBuild` to **fail any Android Release build** if `EnableAdsInRelease == true` (in v1.0 Free-Only mode), if `Assets/Plugins/Android/AndroidManifest.xml` contains `AD_ID`, if `LudoraAdsBridge.java` is present in `Assets/Plugins/Android/`, or if `mainTemplate.gradle` declares any ad SDK with `implementation` instead of `debugImplementation`.
6. **Phase C Real-Binary Verification & Remaining 4 Deliverables:**
   - Rebuild BOTH `LUDORA-Dev.apk` (Development) and `LUDORA-Release.aab` (Release) via Unity CLI (`LudoVibeBuildPipeline`), run all EditMode & PlayMode automated tests, inspect the actual rebuilt merged manifests + `LUDORA-Release.aab` protobuf manifest + `dependencies.pb` + `classes.dex` + `LUDORA-Dev.apk` manifest/DEX, and generate:
     - `LUDORA_RELEASE_ADS_IMPLEMENTATION_REPORT.md`
     - `LUDORA_RELEASE_AAB_MANIFEST_VERIFICATION.md`
     - `LUDORA_RELEASE_DEPENDENCY_MATRIX.md`
     - `LUDORA_RELEASE_REMAINING_BLOCKERS.md`

### Safety Boundaries Confirmed (Unchanged Throughout Phases A–C)
- Application ID stays **`com.emperorsmartsolutions.ludora`**, version stays `1.0.3` (`vc4`).
- Keystore (`ludovibe-upload.keystore`, alias `ludovibe_upload`) is untouched.
- Zero Play Store uploads, zero OAuth changes, zero Unity/Firebase Dashboard changes, zero gameplay edits.
