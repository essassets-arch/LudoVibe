# LUDORA — Live AdMob + Dual-Layer Unity Ads Fallback Implementation & Binary Verification Report

**Date:** `2026-12-21`  
**Product / Application ID:** **`LUDORA`** (`com.emperorsmartsolutions.ludora`, `v1.0.3` / `versionCode 4`)  
**Release Monetization Mode:** **Live AdMob + Dual-Layer Unity Ads Fallback** (`EnableAdsInRelease = true`, `UseTestAdsInDevelopmentBuilds = true`, Independent Privacy Consent & ESS Push preserved)  
**Protected Files:** `Assets/Scenes/Main.unity` = **`0` diff**, `ProjectSettings/ProjectSettings.asset` = **`0` diff**, `ludovibe-upload.keystore` = **untouched**

---

## 1. Configured Production IDs (Non-Secret Client IDs Only)

| Provider | Format / Role | Active in LUDORA Now? | Configured Client ID |
| :--- | :--- | :---: | :--- |
| **AdMob** | Android App ID | **Active (Release)** | `ca-app-pub-9661048212416719~9957609312` |
| **AdMob** | Banner (Lobby / Shop / Inventory only) | **Active** | `ca-app-pub-9661048212416719/9229659030` |
| **AdMob** | Interstitial (Post-match Home & Rematch) | **Active** | `ca-app-pub-9661048212416719/1295328691` |
| **AdMob** | Rewarded (Opt-in video rewards) | **Active** | `ca-app-pub-9661048212416719/2041434150` |
| **AdMob** | Rewarded Interstitial | Stored for future | `ca-app-pub-9661048212416719/9919924170` |
| **AdMob** | Native Advanced | Stored for future | `ca-app-pub-9661048212416719/8846515652` |
| **AdMob** | App Open | Stored for future | `ca-app-pub-9661048212416719/9912185317` |
| **Unity Ads** | Android Game ID (Mediation + Direct Fallback) | **Active** | `800546376` |
| **Unity Ads** | Banner Fallback Placement | **Active** | `BP_Banner_Android` |
| **Unity Ads** | Interstitial Fallback Placement | **Active** | `BP_Interstitial_Android` |
| **Unity Ads** | Rewarded Fallback Placement | **Active** | `BP_Rewarded_Android` |

> [!IMPORTANT]
> **Secret Hygiene:** The Unity Ads **Stats API Key** and Organization Core ID are **NOT** stored anywhere in the Unity project, `LudoraMonetizationConfig.asset`, DEX, or AAB (`statsKeyLeak = False`). Those belong exclusively inside the **AdMob Mediation Console UI** (Mediation → Ad Sources → Unity Ads).

---

## 2. Interstitial & Dual-Layer Fallback Architecture

1. **Dev vs. Release Invalid-Traffic Guard:**
   - `LUDORA-Dev.apk` ALWAYS resolves to Google's official sample test AdMob App ID (`ca-app-pub-3940256099942544~3347511713`), Google sample test unit IDs, and Unity Ads `testMode = true` — even with production IDs populated in `LudoraMonetizationConfig.asset` — preventing invalid ad traffic on the live AdMob account during QA.
   - `LUDORA-Release.aab` strictly rejects Google test IDs at pre-build and stages the production AdMob App ID (`ca-app-pub-9661048212416719~9957609312`) into `launcher/src/release/AndroidManifest.xml` with Unity Ads `testMode = false`.
2. **Reliable Interstitial Engine ([LudoraAdsBridge.java.txt](file:///d:/LudoVibe/Assets/Editor/AndroidTemplates/DebugOnly/LudoraAdsBridge.java.txt) + [AdMobMediatedAdService.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/Core/AdMobMediatedAdService.cs)):**
   - **Proactive Match-Start Warmup:** `WarmupPostMatchInterstitial()` preloads both AdMob and Unity Ads `BP_Interstitial_Android` when entering `Ludo` or `SnakeLadder` matches.
   - **Exponential Backoff Retry (`5s → 15s → 30s → 60s`):** Fixes the previous bug where a single load failure permanently disabled interstitials for the session.
   - **Automatic Failover to Unity Ads:** If AdMob fails to fill OR fails to show (`onAdFailedToShowFullScreenContent`), `tryShowUnityInterstitialOnUiThread()` immediately serves `BP_Interstitial_Android` cleanly.
   - **Accurate Cooldown (`120s`):** Cooldown is consumed ONLY when `OnInterstitialShown` confirms the ad rendered on screen (never on failed/unready attempts), and always respects `NoAdsActive`.
   - **Policy-Safe Post-Match Triggers:** Fires ONLY on natural match-exit transitions (`LeaveActiveMatchToLobby` and post-match `PLAY AGAIN` when `RunState == GameRunState.Ended`), never mid-turn or mid-match.
3. **Dual-Layer Rewarded & Banner Fallback:**
   - **Rewarded:** AdMob `2041434150` → Unity Ads `BP_Rewarded_Android`, verifying completion strictly on `onUserEarnedReward` or `UnityAdsShowCompletionState.COMPLETED`.
   - **Adaptive Banner:** AdMob `9229659030` (`getCurrentOrientationAnchoredAdaptiveBannerAdSize`) → Unity Ads `BP_Banner_Android` (`UnityBannerSize.getDynamicSize`). Strictly hidden on `Ludo` and `SnakeLadder` gameplay boards, and baked `"BANNER AD SPACE"` placeholder text is cleared at runtime in [UiKit.cs](file:///d:/LudoVibe/Assets/Scripts/LudoVibe/UI/UiKit.cs).
4. **Independent Privacy & Consent Preserved:**
   - UMP resolves advertising consent before initializing AdMob or Unity Ads (forwarding `gdpr.consent`, `privacy.consent`, and `UnityAds.setUserConsent`), and exposes an **AD PRIVACY OPTIONS** button inside `Settings → Privacy & Terms` whenever required by UMP (EEA/UK).
   - `PrivacyConsentManager` remains 100% independent of UMP for Firebase Analytics (`firebase_analytics_collection_enabled="false"` default in manifest).

---

## 3. Observed Automated Test & Binary Verification Results

* **Automated Tests:** **`330 / 330` PASSED** (`282` EditMode + `48` PlayMode, `0` failures).
* **Development APK:** `D:\LudoVibe\Builds\Android\LUDORA-Dev.apk` — `97,239,945` B (`92.74 MB`), `0` errors, `SHA-256: 4BA7754113FD3844BE337847C8ED3177B82B9662E5A7FF22B4002726BD369099`
  * `DEV_APK_HAS_TEST_APP_ID = True`, `DEV_APK_HAS_PROD_APP_ID_LEAK = False`
* **Signed Release AAB:** `D:\LudoVibe\Builds\Android\LUDORA-Release.aab` — `57,043,328` B (`54.40 MB`), `0` errors, `jarsigner -verify` = **`jar verified.`**, `SHA-256: AF45C59109BD2825A55571CA1B8720D49E14F163B986B0F8BF0034A3E5542DB0`
  * **Release DEX (`9,775` classes):** `com.ludovibe.ads` (`17`), `com.google.android.gms.ads` (`658`), `com.google.android.ump` (`19`), `com.google.ads.mediation.unity` (`29`), `com.unity3d.ads` (`1,336`), `com.unity3d.services` (`305`), `com.ludovibe.analytics` (`1`), `com.google.firebase.analytics` (`35`), `com.ludovibe.auth` (`4`), `androidx.credentials` (`495`), `com.ess.notifications` (`2`), `com.google.firebase.messaging` (`3`), `com.google.firebase.appcheck` (`6`).
  * **R8-Preserved Bridge Methods:** `initializeWithConsent=True`, `preloadInterstitial=True`, `showInterstitial=True`, `tryShowUnityInterstitialOnUiThread=True`, `tryShowUnityRewardedOnUiThread=True`, `showUnityFallbackBanner=True`, `isInterstitialReady=True`, `isRewardedReady=True`, plus all `LudoraAnalyticsBridge` methods (`setConsent`, `resetAnalyticsData`, `logEvent`, `setUserProperty`).
  * **Merged Release Manifest:** `package="com.emperorsmartsolutions.ludora"`, `APPLICATION_ID="ca-app-pub-9661048212416719~9957609312"`, `HAS_TEST_ADMOB_LEAK=False`, `AD_ID=True`, `firebase_analytics_collection_enabled="false"`, `ESSFirebaseMessagingService=True`, `ess_ludora_alerts=True`.
  * **Packaged Asset IDs:** `banner=True`, `inter=True`, `rew=True`, `unityGame=True`, `uBanner=True`, `uInter=True`, `uRew=True`, **`statsKeyLeak=False`**, `ESS Push proj/appId/prodUrl=True`.

---

## 4. Required External Dashboard Steps & Physical Device QA (`UNVERIFIED`)

1. **AdMob Console Mediation Groups (for Server-Side Waterfall/Bidding on Top of Client Fallback):**
   - In AdMob Console → **Mediation → Mediation groups**, create groups for **Banner**, **Interstitial**, and **Rewarded** targeting Android (`LUDORA`), add **Unity Ads** as an ad source using Game ID `800546376` + your Org Core ID + Stats API Key (in AdMob Console ONLY), and map:
     - `9229659030` → `BP_Banner_Android`
     - `1295328691` → `BP_Interstitial_Android`
     - `2041434150` → `BP_Rewarded_Android`
   - *(Even before AdMob Console mediation groups are active, the direct Unity Ads client fallback built into `LudoraAdsBridge` already fills automatically if AdMob fails to fill!)*
2. **Google Play Console Declarations (`BLK-P0-06`):**
   - Set **App Content → Ads** = **`Yes, my app contains ads`**.
   - Set **App Content → Advertising ID** = **`Yes`** (`Advertising or marketing`, `Analytics`).
   - Update **Data Safety** to declare Advertising ID / ad interaction data collected for Advertising/Marketing by AdMob & Unity Ads, and ensure your hosted `app-ads.txt` includes both your AdMob publisher ID (`pub-9661048212416719`) and Unity Ads authorized seller lines.
3. **Physical Device QA (`UNVERIFIED` until tested on phone):**
   - Test `LUDORA-Dev.apk` on a physical Android phone first to verify sample Banner (Lobby/Shop/Inventory only, hidden in match), post-match Interstitial (Home & Play Again + 120s cooldown), and Rewarded video completion.
   - Then upload `LUDORA-Release.aab` to Play Internal Testing (bump `versionCode` to `5` if `vc4` was already uploaded) to verify live AdMob + Unity Ads fallback, Google Sign-In, Online Multiplayer, and ESS Push.
