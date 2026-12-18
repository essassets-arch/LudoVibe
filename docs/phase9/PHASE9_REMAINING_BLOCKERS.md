# Ludo Vibe — Phase 9 Remaining Blockers & Release Gates

**Assessment Date:** `2026-12-18`  
**Current Engineering Milestone Achieved:** **`LOCAL TWO-PEER NGO VERIFIED`** (`265 / 265` automated tests passed; all `17 / 17` audited code defects resolved).  
**Production Release Verdict:** **CONDITIONAL / BLOCKED** until the non-code external gates below are independently executed and archived with evidence.

---

## 1. P0 External & Physical QA Blockers (Mandatory Before Public Online Rooms)

| Blocker ID | Category | Current Status | Exact Blocker Description | Required Evidence to Clear |
| :---: | :--- | :---: | :--- | :--- |
| **`BLK-01`** | **UGS / Relay Provisioning** | `UNVERIFIED` | Unity Dashboard project `4514b9a4-4332-42e9-aa89-a49cca43449c` has not been externally verified for enabled **Authentication**, **Multiplayer Services (Sessions)**, and **Relay** quotas, nor has the local `[ServicesCore]` link warning been cleared on a live build. | Unity Dashboard screenshot/config check + live room create/join allocation log from real Relay endpoints. |
| **`BLK-02`** | **Physical Cross-Device QA (`0 / 15`)** | `NOT EXECUTED` | All 15 canonical real-device scenarios (`QA-MP-01` through `QA-MP-15`) in [MULTIPLAYER_QA_EXECUTION_MATRIX.md](file:///d:/LudoVibe/docs/multiplayer-audit/MULTIPLAYER_QA_EXECUTION_MATRIX.md) remain `BLOCKED` / `0 / 15` executed (0 physical Android devices attached to this workstation). | Executed evidence packets (build hash, device models, ISP/networks, match/Relay IDs, timestamps, adb logcat / Player.log) passing all 15 scenarios in recommended order: `QA-MP-01`/`02` → `05`–`09` → `03`/`04`/`10`–`12` → `13`–`15`. |
| **`BLK-03`** | **Release Build Diagnostics Strip Check** | `PENDING` | Development/Editor builds verified with `OnlineDiagnosticsOverlay` active (`MP-016`), but a fresh non-Development Release Android `.aab` and Windows x64 build has not yet been compiled post-Phase 9 to verify clean release compilation and stripped dev overlay. | Clean Release Android `.aab` + Windows `.exe` build logs (`0` errors) post-Phase 9 commit. |

---

## 2. P1 Google Play Store & Production Operations Blockers (Pre-Store Submission)

| Blocker ID | Category | Current Status | Required Action |
| :---: | :--- | :---: | :--- |
| **`BLK-04`** | **Android Store Identity & Signing** | `BLOCKED` | Replace default `com.DefaultCompany.2D-URP` application ID with final reverse-DNS bundle ID, configure Play App Signing upload keystore (with encrypted dual backup), pin explicit Android Target SDK (not `Auto`), and define `AndroidBundleVersionCode` increment policy. |
| **`BLK-05`** | **Android Performance & Hardening** | `PLANNED` | Explicitly set `Application.targetFrameRate = 60`, enable Android R8 minification (`AndroidMinifyRelease`) + tapjacking filter (`AndroidFilterTouchesWhenObscured`), migrate `221` uncompressed PNGs (`39.28 MB` VRAM) to Android ASTC / Sprite Atlases, and profile 60 FPS + PSS RAM + thermal behavior on low-end Android hardware. |
| **`BLK-06`** | **Monetization & Compliance** | `PLANNED` | AdMob/LevelPlay + UMP consent + Unity IAP with server receipt verification remain intentionally fail-closed (`UnavailableAdService` / `UnavailableIapService`) in Release builds. Decide between shipping v1 free-only (hiding unavailable paid tiles) or integrating live SDKs + Privacy Policy + Play Data Safety declaration before store launch. |
| **`BLK-07`** | **Crash Reporting & URP Cleanup** | `PLANNED` | Integrate Crashlytics / cloud analytics sink, set up automated CI test execution, and remove the 3 null volume references in `Assets/Settings/LudoVibeVolumeProfile.asset`. |

---

## 3. Recommended Immediate Execution Sequence

1. **Commit Phase 9 code & reports** cleanly after reviewing `git diff`.
2. **Verify Unity Dashboard** Authentication + Multiplayer Services + Relay provisioning (`BLK-01`).
3. **Build Development APK + Windows x64 build** (keeping `OnlineDiagnosticsOverlay` enabled for QA telemetry and `"SIM DROP (QA-12)"` trigger).
4. **Execute Physical QA Matrix (`QA-MP-01`..`QA-MP-15`)** across real Android phones and Windows PC on separate Wi-Fi and cellular networks (`BLK-02`).
5. **Build & verify clean Release `.aab` / `.exe`** (`BLK-03`) and complete Play Console items (`BLK-04`–`BLK-07`) prior to Closed/Production rollout.
