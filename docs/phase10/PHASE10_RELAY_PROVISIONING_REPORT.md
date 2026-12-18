# Ludo Vibe — Phase 10 Gate 2: Unity Dashboard & Relay Provisioning Report (`BLK-01`)

**Verification Date:** `2026-12-18 14:56 +05:30`  
**Linked Cloud Project ID:** `8946862a-0fd6-4685-a1f7-f493817af275` (`LudoVibe`)  
**Linked Organization:** `emperorsmartsolutions` (`7f70cf3b-259b-45f0-0000-0c403af84a92` / Genesis ID `13470006790802`)  
**Active Environment:** `production` (`35ee706b-4957-4249-adf3-9757e928370a`)  
**Google Cloud Project:** `Ludo Vibe` (`ludo-vibe-518109`, Project Number `589358446174`, External/Testing)  
**Gate 2 Verdict:** **`PASSED — BLK-01 PROVISIONING VERIFIED LIVE ON UNITY CLOUD DASHBOARD`**

---

## 1. Live Unity Cloud Dashboard Verification Matrix (`production`)

Verified directly inside Unity Cloud Dashboard (`emperorsmartsolutions@gmail.com`, org `13470006790802`, project `8946862a-0fd6-4685-a1f7-f493817af275`):

| Dashboard Service | Verified Live Configuration | Status |
| :--- | :--- | :---: |
| **Organization & Cloud Project** | `emperorsmartsolutions` (`13470006790802`) → `LudoVibe` (`8946862a-0fd6-4685-a1f7-f493817af275`), `coppa: not_compliant` | **VERIFIED** |
| **Environment** | `production` (`35ee706b-4957-4249-adf3-9757e928370a`, `IsDefault: true`), matched in `ProjectSettings/Packages/com.unity.services.core/Settings.json` | **VERIFIED** |
| **Authentication (Anonymous)** | Enabled by default on `production` | **ENABLED** |
| **Authentication (Google ID Provider)** | Both `Desktop` (`589358446174-1eu4lgugag4oo4pntpto5l4f0ljm19nc.apps.googleusercontent.com`) and `Web` (`589358446174-seg9cq12im8hqpjkkfcu9smhtl9njiud.apps.googleusercontent.com`) Google client IDs added & enabled sharing player accounts | **ENABLED** |
| **Relay** | Setup completed; `"Relay has been successfully set up and automatically enabled."` Monthly free tier active (`0%` bandwidth / `0` CCU), global & regional monitoring live | **ENABLED** |
| **Lobby / Multiplayer Sessions** | Setup completed; `"Lobby has been successfully set up and automatically enabled."` Monthly free tier active (APAC / US / EU) | **ENABLED** |
| **Cloud Save** | Active on monthly free tier (`Player Data` accessible directly with `0` reads/writes/storage used) | **ENABLED** |

---

## 2. Google Cloud OAuth 2.0 Configuration Summary (Secret-Free)

- **Google Cloud Account:** `emperorsmartsolutions@gmail.com`
- **OAuth Consent Screen:** App Name `Ludo Vibe`, External, Status **Testing** (Test Users: `emperorsmartsolutions@gmail.com`, `karanmack5356@gmail.com`). *Note: Publish OAuth Consent Screen from Testing → Production in Google Cloud Console before public Play Store launch so any Google user outside the test-user list can sign in.*
- **Local Runtime Config:** `Assets/Resources/LudoVibe/google_auth_config.json` populated locally and excluded from Git via `.gitignore` (secret-free template tracked at `Assets/Resources/LudoVibe/google_auth_config.example.json`).

---

## 3. Remaining Gates Before Public Launch
- **Gate 3:** Build Android Development APK and Windows x64 Development player (with `OnlineDiagnosticsOverlay` active).
- **Gate 4–5 (`QA-MP-01`..`QA-MP-15`):** Execute physical Android ↔ Android and Android ↔ Windows Relay verification once physical Android devices are attached.
- **Google OAuth Production Publishing:** Flip Google Auth Platform Audience from **Testing** → **In Production** (and add Android OAuth Client ID with Play Store release SHA-1) before public store rollout.
