# LUDORA — Phase 10 / Phase 11 Build & Binary Verification Report

**Report Date:** `2026-12-19 12:08 +05:30` (v1.0.1 / versionCode 2 — Full-Screen Edge-to-Edge Portrait + 4-Corner Side Dice Docks)  
**Public Brand & App Name:** **`LUDORA`**  
**Application Identifier:** **`com.emperorsmartsolutions.ludora`** (Android & Standalone)  
**Version:** **`1.0.1` (`versionCode = 2`)**  
**Unity Editor Version:** `6000.6.11f1` (`34837772f4f8`)  
**Git Base Commit:** `d297d8aeb235bc50bff2d78592c24d11f8f08239` (+ Phase 11, LUDORA Rebrand, Full-Screen & 4-Corner Dice working tree)  
**Unity Cloud Project ID:** `8946862a-0fd6-4685-a1f7-f493817af275` (`emperorsmartsolutions`, env `production`)  
**Automated Test Verification:** **`285 / 285` PASSED** (`240` EditMode + `45` PlayMode, `0` failed) + 6 GPU visual QA captures (`16:9` & tall `20:9` full screen, Ludo Red BL / Green TL / Yellow TR, Snake Seat 0 BL / Seat 1 TL)  
**Primary Scene Integrity:** `Assets/Scenes/Main.unity` = **`0` lines modified** (`git diff --stat` empty)

---

## 1. Verified LUDORA Build Matrix (All 4 Builds Executed & Verified)

| # | Build Target | Mode | Output Path | Exact Size | SHA-256 Hash | Errors | Key Verification Proof |
| :-: | :--- | :---: | :--- | :---: | :--- | :-: | :--- |
| 1 | **Android Development APK (`v1.0.1`, code `2`)** | Development (`IL2CPP`, `ARM64`, debug-signed) | `D:\LudoVibe\Builds\Android\LUDORA-Dev.apk` | `64,191,637` B (`61.22 MB`) | `175C8F4BF3EB041BEDB33D3E04A027360E255F3A71FF7D1177D0FF1537242A57` | `0` | `aapt2`: `com.emperorsmartsolutions.ludora`, `versionCode='2'`, `versionName='1.0.1'`, `application-label:'LUDORA'`, `targetSdk=36`, `arm64-v8a`; includes Edge-to-Edge Full Screen & 4-Corner Player Dice Docks |
| 2 | **Android Signed Release AAB (`v1.0.1`, code `2`)** | Release (`IL2CPP`, `ARM64`, **R8 ON**, upload-signed, **Free-Only v1**) | `D:\LudoVibe\Builds\Android\LUDORA-Release.aab` | `49,191,480` B (`46.91 MB`) | `5CC84F0B8045737588AB944BF6AEEDBED6A7249BFEBCCF5EC7EE0B2D5C160925` | `0` | `jarsigner -verify`: **`jar verified.`** (`CN=Ludo Vibe, O=Emperor Smart Solutions`, upload keystore); R8 DEX verified `Bridge=True CredentialManager=True GoogleId=True ManifestHas101=True`; Concept 3 icon + Edge-to-Edge Full Screen + 4-Corner Side Dice Docks; `46.91 MB < 150 MB` Play limit |
| 3 | **Windows x64 Development** | Development (`Mono`, x64) | `D:\LudoVibe\Builds\Windows\LUDORA-Dev\LUDORA.exe` | `.exe` `667,136` B | `EC48C8E9841C3CC969456B726947979EC4C2401E52B9E3EF717C4AF8F286293F` | `0` | `OnlineDiagnosticsOverlay` (top-centered) + `SafeAreaViewportFitter` + `LUDORA` Hero Brand + all 13 QA fixes |
| 4 | **Windows x64 Release** | Release (`Mono`, x64, **Free-Only v1**) | `D:\LudoVibe\Builds\Windows\LUDORA-Release\LUDORA.exe` | `.exe` `667,136` B | `DFA50A14185C61E8D30062AAEB6A8C33DCF6F992D43B1C000877C8F387C1E1D8` | `0` | `LudoVibe.Runtime.dll` verified `Diag=False SandboxAd=False SandboxIap=False UnavailAd=True` |

---

## 2. Automatic Prebuild & `aapt2` Evidence

### 2.1 `IPreprocessBuildWithReport` SpriteAtlas V2
- `PackerMode=SpriteAtlasV2`
- `GameplayAtlas(sprites=112, input=112, canBind=True)` (`Assets/Atlases/LudoVibe_Gameplay.spriteatlasv2`, Android `ASTC_4x4`)
- `UiAtlas(sprites=108, input=108, canBind=True)` (`Assets/Atlases/LudoVibe_UI.spriteatlasv2`, Android `ASTC_6x6`, including re-baked `LUDORA` crest `hero_logo_v2.png`)

### 2.2 `LUDORA-Dev.apk` (`aapt2 dump badging`)
```text
package: name='com.emperorsmartsolutions.ludora' versionCode='1' versionName='1.0' platformBuildVersionName='16' platformBuildVersionCode='36' compileSdkVersion='36' compileSdkVersionCodename='16'
minSdkVersion:'26'
targetSdkVersion:'36'
application-label:'LUDORA'
application-icon-480:'res/mipmap-anydpi-v26/app_icon.xml'
native-code: 'arm64-v8a'
```

### 2.3 R8-Minified Signed Release AAB (`LUDORA-Release.aab`)
- `jarsigner -verify`: **`jar verified.`**
- `base/dex/classes.dex`: `Bridge=True` (`Lcom/ludovibe/auth/GoogleSignInBridge;`), `CredentialManager=True`, `GoogleId=True`
- **Reminder:** Clean compilation, signing, and DEX verification do not substitute for physical cross-device Relay (`QA-MP-01`..`QA-MP-15`) and physical Android Google Sign-In QA.
