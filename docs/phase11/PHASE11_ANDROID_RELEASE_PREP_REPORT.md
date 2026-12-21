# LUDORA — Phase 11 Store Identity, Native Google Sign-In, Performance, P1 Polish & Rebrand Report

**Report Date:** `2026-12-18 16:22 +05:30`  
**Public Brand & App Name:** **`LUDORA`**  
**Android & Standalone Package ID:** **`com.emperorsmartsolutions.ludora`**  
**Unity Editor Version:** `6000.6.11f1` (`34837772f4f8`)  
**Unity Cloud Project ID (Unified):** `8946862a-0fd6-4685-a1f7-f493817af275` (`emperorsmartsolutions`, env `production`)

---

## 1. Complete Delivered Scope

| Area | Status | Verified Evidence |
| :--- | :---: | :--- |
| **Brand & Package Identity** | **DONE** | Product Name = **`LUDORA`**, Package ID = **`com.emperorsmartsolutions.ludora`** (Android & Standalone), Company = **`Emperor Smart Solutions`**. Re-baked royal-navy/gold crest (`hero_logo_v2.png`) + runtime 3D golden `LUDORA` Lobby & Welcome Sign-In logos (`0` diff in `Main.unity`). All player-facing strings updated to `LUDORA`. |
| **External Upload Keystore** | **DONE** | RSA 2048-bit PKCS12 keystore at `C:\Users\SYSTEM3\.ess-keystores\ludovibe-upload.keystore` (alias `ludovibe_upload`, valid 10,000 days, outside Git, zero passwords in `ProjectSettings.asset`). Upload SHA-1: `1D:A9:4C:96:26:35:D7:20:9D:39:81:6F:1D:DF:AF:15:7B:ED:68:A2`. |
| **GCP Android OAuth Clients** | **DONE** | GCP `ludo-vibe-518109`: Branding App Name = **`LUDORA`**; created `LUDORA Android (Upload)` (`589358446174-h32hm3h38dmrafk7jsovl10bp18kr5r8.apps.googleusercontent.com`) and `LUDORA Android (Debug)` (`589358446174-tnqfabpm9p935fm1f2opu7r2mtgao3mu.apps.googleusercontent.com`) for `com.emperorsmartsolutions.ludora`. Audience kept strictly in **`Testing`**. |
| **Native Android Credential Manager** | **DONE** | [GoogleSignInBridge.java](file:///d:/LudoVibe/Assets/Plugins/Android/GoogleSignInBridge.java), [mainTemplate.gradle](file:///d:/LudoVibe/Assets/Plugins/Android/mainTemplate.gradle), [gradleTemplate.properties](file:///d:/LudoVibe/Assets/Plugins/Android/gradleTemplate.properties), [proguard-user.txt](file:///d:/LudoVibe/Assets/Plugins/Android/proguard-user.txt). Verified compiled inside both `LUDORA-Dev.apk` and R8-minified `LUDORA-Release.aab` DEX. |
| **Android Safe-Area & 60 FPS** | **DONE** | [SafeAreaViewportFitter.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/SafeAreaViewportFitter.cs) (runtime uniform safe-area solver preventing notch/punch-hole/gesture-bar clipping without squashing UI or mutating `Main.unity`) + `LudoVibeApp.ApplyFrameRatePolicy()` (`vSyncCount = 0`, `targetFrameRate = 60`) + 3 null URP volume refs removed. |
| **Unity Cloud Diagnostics** | **DONE** | Enabled `m_EnableCloudDiagnosticsReporting: 1` (`m_LogBufferSize: 30`) in [UnityConnectSettings.asset](file:///d:/LudoVibe/ProjectSettings/UnityConnectSettings.asset) + privacy-safe non-PII breadcrumb wrapper [CrashDiagnosticsService.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/CrashDiagnosticsService.cs) (suppressed cleanly during automated tests). |
| **ASTC, SpriteAtlas V2, R8 & Tapjacking** | **DONE** | `221` Android ASTC texture overrides (`213 × ASTC_4x4`, `8 × ASTC_6x6`); `IPreprocessBuildWithReport` V2 SpriteAtlas pipeline (`LudoVibe_Gameplay.spriteatlasv2` = 112 sprites, `LudoVibe_UI.spriteatlasv2` = 108 sprites, `canBind=True`); `AndroidMinifyRelease: 1` (R8); `AndroidFilterTouchesWhenObscured: 1`; explicit Target API `36`. |
| **Free-Only v1 Release Gate** | **DONE** | Hides all dead Ad/`$0.21`/`$0.99` UI and `"BANNER AD SPACE"` strip when `Unavailable*` providers are active; displays `FREE PLAY EDITION` Shop card and in-app `Settings -> PRIVACY & TERMS` modal. |
| **Play Store Assets & Static Legal Site** | **DONE** | [PlayStore_AppIcon_512x512.png](file:///d:/LudoVibe/StoreAssets/PlayStore_AppIcon_512x512.png) (`512×512`, Concept 3 Crowned Pawn, also bound into Unity Android/Default app icon), [PlayStore_FeatureGraphic_1024x500.png](file:///d:/LudoVibe/StoreAssets/PlayStore_FeatureGraphic_1024x500.png) (`1024×500`, `1105.8 KB`, `LUDORA`), and single-file standalone [docs/legal-site/index.html](file:///d:/LudoVibe/docs/legal-site/index.html) (Overview, Privacy Policy `#privacy`, Terms `#terms`, Delete Account `#delete-account`, all CSS inline) + [PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md](file:///d:/LudoVibe/docs/PLAY_STORE_PRIVACY_AND_DATA_SAFETY.md). |
| **Automated Tests & All 4 Binaries** | **DONE** | **`284 / 284` PASSED** (`240` EditMode + `44` PlayMode, `0` failed). Built and verified `LUDORA-Dev.apk` (`83.61 MB`), signed `LUDORA-Release.aab` (`46.89 MB`, `jar verified.`, R8 DEX verified), Windows `LUDORA-Dev` & `LUDORA-Release` (`Diag=False` strip verified). |
| **Physical 2-Phone QA (`QA-MP-01`–`15`)** | **PENDING** | `0 / 15` executed (requires physical Android devices). |
