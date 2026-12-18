# Ludo Vibe — Google Sign-In OAuth 2.0 & Play as Guest Setup Guide

**Unity Cloud Project:** `LudoVibe` (`8946862a-0fd6-4685-a1f7-f493817af275`)  
**Organization:** `emperorsmartsolutions` (`13470006790802`)  
**Active Environment:** `production` (`35ee706b-4957-4249-adf3-9757e928370a`)

---

## 1. What Is Already Implemented in Code
- **Welcome Login Screen ([AuthLoginOverlay.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/AuthLoginOverlay.cs)):** Shown automatically on first launch for new players with **Continue with Google** + **Play as Guest** (returning players sign back in silently).
- **Guest → Google Upgrade ([ModalManager.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/ModalManager.cs) → Profile):** Guest players can link Google anytime without losing coins, skins, or match stats; if their Google account already has an existing Ludo Vibe profile (`AccountAlreadyLinked`), a clean confirmation card lets them switch safely.
- **Safe Sign Out & Store-Compliant Delete Account ([UgsAuthenticationService.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Multiplayer/UgsAuthenticationService.cs)):** Warns Guest-only players before clearing credentials; Delete Account wipes Cloud Save (`PlayerSave.DeleteAllAsync()`) before calling `AuthenticationService.Instance.DeleteAccountAsync()`.
- **Real OAuth 2.0 PKCE Provider ([GoogleOAuthProvider.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Multiplayer/GoogleOAuthProvider.cs)):**
  - **Windows / macOS / Editor:** Real Google OAuth 2.0 PKCE (`S256`) browser flow with anti-CSRF state verification and ephemeral `127.0.0.1` loopback callback.
  - **Android:** Native bridge hook calling `com.ludovibe.auth.GoogleSignInBridge.signIn(activity, webClientId, receiverName)` and receiving the real Google `idToken` on `LudoVibeGoogleSignInReceiver.OnGoogleSignInSuccess`.

---

## 2. Three Steps to Activate Live Google Sign-In

### Step 1 — Create OAuth 2.0 Client IDs in Google Cloud Console
1. Open [Google Cloud Console → APIs & Services → Credentials](https://console.cloud.google.com/apis/credentials).
2. Create an **OAuth 2.0 Client ID → Web application** (copy its **Client ID** and **Client Secret** — used by Unity Cloud Dashboard AND Android `WebClientId`).
3. Create an **OAuth 2.0 Client ID → Android** with your final Android package name and your release/debug **SHA-1 fingerprint** (required for Android One-Tap / Credential Manager).
4. *(For Windows PC & Unity Editor testing)* Create an **OAuth 2.0 Client ID → Desktop app** (copy its **Client ID** and **Client Secret** — supports `http://127.0.0.1:<port>/callback/` automatically).

### Step 2 — Enable Google Identity Provider in Unity Cloud Dashboard
1. Open Unity Cloud Dashboard → Organization **`emperorsmartsolutions`** → Project **`LudoVibe`** (`8946862a-0fd6-4685-a1f7-f493817af275`).
2. Go to **Products → Authentication → Identity Providers → Add provider → Google**.
3. Paste your Google **Web Client ID** (and Desktop Client ID if testing desktop builds) and save.
4. Also verify **Relay** and **Multiplayer Services (Sessions)** are enabled on `production` (`35ee706b-4957-4249-adf3-9757e928370a`).

### Step 3 — Paste Client IDs into Local Config (Never Commit Secrets!)
1. Edit [google_auth_config.json](file:///d:/LudoVibe/Assets/Resources/LudoVibe/google_auth_config.json):
   ```json
   {
     "WebClientId": "YOUR_WEB_CLIENT_ID.apps.googleusercontent.com",
     "DesktopClientId": "YOUR_DESKTOP_CLIENT_ID.apps.googleusercontent.com",
     "DesktopClientSecret": "YOUR_DESKTOP_CLIENT_SECRET"
   }
   ```
2. For **Android native One-Tap / Credential Manager**, add these dependencies to your custom `Assets/Plugins/Android/mainTemplate.gradle` (when enabling Custom Main Gradle Template):
   ```groovy
   implementation "androidx.credentials:credentials:1.3.0"
   implementation "androidx.credentials:credentials-play-services-auth:1.3.0"
   implementation "com.google.android.libraries.identity.googleid:googleid:1.1.1"
   ```
   and bundle `com.ludovibe.auth.GoogleSignInBridge` calling `UnityPlayer.UnitySendMessage(receiverName, "OnGoogleSignInSuccess", googleIdTokenCredential.getIdToken())`.
