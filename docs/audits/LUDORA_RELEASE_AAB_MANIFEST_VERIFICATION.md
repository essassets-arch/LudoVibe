# LUDORA v1.0 — Phase C Release AAB & Merged Manifest Verification Report

**Verification Date:** `2026-12-21`  
**Verified Release Binary:** `D:\LudoVibe\Builds\Android\LUDORA-Release.aab` (`51,029,230` bytes / `48.67 MB`, `2026-12-21 13:34:36 +05:30`)  
**Verified Development Binary:** `D:\LudoVibe\Builds\Android\LUDORA-Dev.apk` (`72,714,134` bytes / `69.35 MB`, `2026-12-21 13:25:48 +05:30`)  
**Verified Merged Release Manifest:** `Library/Bee/Android/Prj/IL2CPP/Gradle/launcher/build/intermediates/bundle_manifest/release/processApplicationManifestReleaseForBundle/AndroidManifest.xml` (`342` lines)  
**Signature Verification (`jarsigner -verify`):** **`jar verified.`** (existing `ludovibe-upload.keystore` / alias `ludovibe_upload`)

---

## 1. Phase C Acceptance Criteria Verification Matrix

| Verification Criterion | Required Result | Observed Binary / Manifest Evidence | Verdict |
| :--- | :--- | :--- | :---: |
| **Development APK** | Builds successfully | `LUDORA-Dev.apk` (`72,714,134` B), `Errors=0`, `Result=Succeeded`. | **PASS** |
| **Development Test Ads** | Functional (dependencies, bridge & manifest wired) | `aapt2 dump xmltree` confirms `com.google.android.gms.ads.APPLICATION_ID = "ca-app-pub-3940256099942544~3347511713"`, `AD_ID`, `MobileAdsInitProvider`, `AdsSdkInitializer`, `AdActivity`, `FullScreenWebViewDisplay`. `dexdump` confirms `com.ludovibe.ads.*` (`19`), `com.google.android.gms.ads.*` (`658`), `com.google.android.ump.*` (`19`), `com.google.ads.mediation.*` (`36`), `com.unity3d.ads.*` (`1,498`), `com.unity3d.services.*` (`568`). *(Note: Live rendering of sample ads on a physical phone remains part of physical device QA.)* | **PASS (Build Verified)** |
| **Release AAB** | Builds and signs successfully | `LUDORA-Release.aab` (`51,029,230` B, `-5.92 MB` vs pre-fix), `Errors=0`, `jarsigner -verify` → `jar verified.`. | **PASS** |
| **Release `dependencies.pb`** | No advertising SDK dependencies | `play-services-ads`, `play-services-ads-api`, `user-messaging-platform`, `com.google.ads.mediation`, `unity-ads`, `coherencelib`, `work-runtime`, `room-runtime`, `browser`, `webkit`, `hsdp`, `play-services-appset`, `play-services-cronet` are **ALL ABSENT**. *(See Section 4 note on `firebase-analytics` transitive helper jars with `0` DEX classes.)* | **PASS** |
| **Release DEX (`base/dex/classes.dex`)** | No advertising SDK classes | `dexdump` across all `3,272` classes (`2.76 MB`, down from `9,581` classes / `8.14 MB`): **`0`** `com.google.android.gms.ads.*`, **`0`** `com.google.android.gms.internal.ads.*`, **`0`** `com.google.android.ump.*`, **`0`** `com.google.ads.mediation.*`, **`0`** `com.unity3d.ads.*`, **`0`** `com.unity3d.services.*`, **`0`** `com.ludovibe.ads.*`, **`0`** `com.unity3d.coherence.*`, **`0`** `androidx.privacysandbox.ads.*`, **`0`** `androidx.work.*`. | **PASS** |
| **Release Merged Manifest** | No advertising components or permissions | **ABSENT:** `AD_ID`, `ACCESS_ADSERVICES_AD_ID`, `ACCESS_ADSERVICES_ATTRIBUTION`, `ACCESS_ADSERVICES_TOPICS`, `FOREGROUND_SERVICE`, `android.ext.adservices`, `MobileAdsInitProvider`, `AdsSdkInitializer`, `WorkManagerInitializer`, `AdActivity`, `AdService`, `OutOfContextTestingActivity`, `NotificationHandlerActivity`, `FullScreenWebViewDisplay`, `AdTaskRemovalDetectionService`, all `<queries>`. **PRESENT:** `google_analytics_adid_collection_enabled = false`. | **PASS** |
| **Firebase Analytics** | Consent-controlled analytics remains functional | `firebase-analytics` present in `dependencies.pb`, `com.ludovibe.analytics.*` (`1` DEX class), `com.google.firebase.analytics.*` (`35` DEX classes), `com.google.android.gms.measurement.*` (`7` DEX classes), `AppMeasurement*` components intact, `firebase_analytics_collection_enabled = false` + `google_analytics_default_allow_* = false` + `google_analytics_adid_collection_enabled = false`. | **PASS** |
| **Google Sign-In & ESS Push** | Remain intact | `androidx.credentials.*` (`495` DEX classes), `com.ludovibe.auth.*` (`4`), `com.ess.notifications.*` (`2`), `firebase.messaging` (`3`), `firebase.appcheck` (`6`), `ESSFirebaseMessagingService`, `FirebaseInitProvider`, `POST_NOTIFICATIONS` all verified present. | **PASS** |
| **Automated Tests** | All applicable tests pass | `303 / 303` passed (`258` EditMode + `45` PlayMode, `0` failed). | **PASS** |
| **Application ID & Version** | `com.emperorsmartsolutions.ludora` / `1.0.3 (4)` | Verified in merged Release manifest (`package="com.emperorsmartsolutions.ludora"`, `android:versionCode="4"`, `android:versionName="1.0.3"`). | **PASS** |

---

## 2. Final Release AAB Permission Inventory (100% Complete)

Verified directly inside BOTH the merged bundle manifest (`processApplicationManifestReleaseForBundle/AndroidManifest.xml`) AND the binary protobuf `base/manifest/AndroidManifest.xml` extracted from `LUDORA-Release.aab`:

| Permission in `LUDORA-Release.aab` | Purpose / Source | Advertising-Related? |
| :--- | :--- | :---: |
| `android.permission.POST_NOTIFICATIONS` | Android 13+ runtime push prompt (ESS Push Notifications) | No |
| `android.permission.INTERNET` | UGS Auth, Cloud Save, Relay multiplayer, ESS Push, Remote Config | No |
| `android.permission.ACCESS_NETWORK_STATE` | Connectivity checks (Unity / UGS / Firebase) | No |
| `android.permission.WAKE_LOCK` | Firebase Cloud Messaging (`firebase-messaging:26.0.3`) / `play-services-measurement` | No |
| `com.google.android.c2dm.permission.RECEIVE` | Firebase Cloud Messaging push reception | No |
| `android.permission.USE_BIOMETRIC` | AndroidX Credentials / Google Sign-In (`androidx.biometric:1.1.0`) | No |
| `android.permission.USE_FINGERPRINT` | AndroidX Credentials legacy biometric compat (`androidx.biometric:1.1.0`) | No |
| `com.google.android.finsky.permission.BIND_GET_INSTALL_REFERRER_SERVICE` | Play Install Referrer (`play-services-measurement:24.0.0`, standard Firebase Analytics) | No |
| `com.emperorsmartsolutions.ludora.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION` | AndroidX Core `1.15.0` internal receiver isolation signature permission | No |

### Explicitly Confirmed ABSENT from `LUDORA-Release.aab`
- `com.google.android.gms.permission.AD_ID` — **ABSENT** (`manifest-merger-release-report.txt` line 213: `REJECTED` from all 4 `firebase-analytics` transitive sources via `launcher/src/release/AndroidManifest.xml:6`)
- `android.permission.ACCESS_ADSERVICES_AD_ID` — **ABSENT** (`manifest-merger-release-report.txt` line 223: `REJECTED` via `launcher/src/release/AndroidManifest.xml:7`)
- `android.permission.ACCESS_ADSERVICES_ATTRIBUTION` — **ABSENT** (`manifest-merger-release-report.txt` line 231: `REJECTED` via `launcher/src/release/AndroidManifest.xml:8`)
- `android.permission.ACCESS_ADSERVICES_TOPICS` — **ABSENT** (`manifest-merger-release-report.txt` line 239: `tools:node="remove"`, zero sources)
- `android.permission.FOREGROUND_SERVICE` — **ABSENT** (`androidx.work:work-runtime` eliminated)
- `<uses-library android:name="android.ext.adservices">` — **ABSENT** (`manifest-merger-release-report.txt` line 251: `REJECTED` via `launcher/src/release/AndroidManifest.xml:13`)
- `<queries>` block — **COMPLETELY ABSENT** (zero MRAID `sms`/`tel:`/`calendar` queries, zero 8-store probes)

---

## 3. Release Providers & Initializers Verified in `LUDORA-Release.aab`

Only **2** `<provider>` elements remain in `LUDORA-Release.aab`:

1. **`com.google.firebase.provider.FirebaseInitProvider`** — Required for ESS Push (`firebase-messaging`, `appcheck-playintegrity`) and consent-gated Firebase Analytics.
2. **`androidx.startup.InitializationProvider`** — Contains ONLY standard AndroidX initializers:
   - `androidx.emoji2.text.EmojiCompatInitializer`
   - `androidx.lifecycle.ProcessLifecycleInitializer`
   - `androidx.profileinstaller.ProfileInstallerInitializer`
   - **Zero `com.unity3d.services.core.configuration.AdsSdkInitializer`** (eliminated!)
   - **Zero `androidx.work.WorkManagerInitializer`** (eliminated!)
3. **`com.google.android.gms.ads.MobileAdsInitProvider`** — **Completely absent** (AdMob SDK not on Release classpath).

---

## 4. Before vs. After Binary Delta (`LUDORA-Release.aab`)

| Artifact / Metric | Before Phase B (`2026-12-19`) | After Phase B (`2026-12-21`) | Reduction |
| :--- | :---: | :---: | :---: |
| **`LUDORA-Release.aab` total size** | `56,951,085` B (`54.31 MB`) | **`51,029,230` B (`48.67 MB`)** | **`-5,921,855` B (`-5.65 MiB` / `-10.4%`)** |
| **`base/dex/classes.dex` size** | `8,533,896` B (`8.14 MB`) | **`2,897,064` B (`2.76 MB`)** | **`-5,636,832` B (`-66.1%`)** |
| **Total DEX classes in Release** | `9,581` | **`3,272`** | **`-6,309` classes (`-65.8%`)** |
| **Named Ad-SDK DEX classes** | `2,082` | **`0`** | **`-2,082` (`-100%`)** |
| **`LUDORA-Release_mapping.txt` size** | `55,477,759` B (`52.91 MB`) | **`20,238,030` B (`19.30 MB`)** | **`-35,239,729` B (`-63.5%`)** |
| **`base/lib/arm64-v8a/libunitycoherencenative.so`** | `649,800` B | **Removed (`0` B)** | **`-649.8 KB`** |
| **Merged Release manifest lines** | `553` lines | **`342` lines** | **`-211` lines (`-38.2%`)** |

> **Transparency Note on `firebase-analytics` Transitive Metadata:** `BUNDLE-METADATA/.../dependencies.pb` still lists `play-services-ads-identifier` (`18.0.0`) and `ads-adservices` / `ads-adservices-java` (`1.1.0-beta11`) solely as upstream transitive compile dependencies of `com.google.firebase:firebase-analytics:24.0.0` (`play-services-measurement-api` / `play-services-measurement-impl`). They are **not** ad network SDKs, R8 strips **100%** of their classes from `classes.dex` (`0` classes under `com.google.android.gms.ads.*` and `0` under `androidx.privacysandbox.ads.*`), and `launcher/src/release/AndroidManifest.xml` strips **100%** of their manifest permissions (`AD_ID`, `ACCESS_ADSERVICES_*`) and `<uses-library android:name="android.ext.adservices">` while setting `google_analytics_adid_collection_enabled = false`.
