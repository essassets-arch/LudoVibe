# ESS Reusable Master Prompt — LUDORA-Style Policy-Safe Ad Management (AdMob + Unity Ads Fallback)

Copy and paste the prompt block below into any Unity game conversation, and fill in only the **GAME DETAILS** section at the top.

> **Reference Implementation (Already Verified in Production on LUDORA `v1.0.4`):**
> - Config & Compliance Validator: `D:\LudoVibe\Assets\Scripts\LudoVibe\Core\LudoraMonetizationConfig.cs`
> - Unity Ad Service: `D:\LudoVibe\Assets\Scripts\LudoVibe\Core\AdMobMediatedAdService.cs`
> - Android Native Bridge (AdMob + UMP + Unity Ads Direct Fallback): `D:\LudoVibe\Assets\Editor\AndroidTemplates\DebugOnly\LudoraAdsBridge.java.txt`
> - iOS Native Bridge (ATT + UMP + AdMob + Unity Ads Direct Fallback): `D:\LudoVibe\Assets\Plugins\iOS\LudoraIosAdsBridge.mm`
> - Variant Manifest & Pre-Build Validator: `D:\LudoVibe\Assets\Editor\LudoraMonetizationBuildHelper.cs`

---

## Copy-Paste Prompt for Any Other ESS Game

```text
Implement LUDORA-style policy-safe Ad Management (AdMob Primary + Dual-Layer Unity Ads Fallback) in this Unity game.

### GAME DETAILS (Fill in per game — NEVER paste Unity Stats API Key into code or assets!)
- Game Name: <YOUR_GAME_NAME>
- Android Package ID: <com.emperorsmartsolutions.yourgame>
- AdMob Android App ID: <ca-app-pub-XXXXXXXXXXXXXXXX~YYYYYYYYYY>
- AdMob Banner Unit ID: <ca-app-pub-XXXXXXXXXXXXXXXX/YYYYYYYYYY>
- AdMob Interstitial Unit ID: <ca-app-pub-XXXXXXXXXXXXXXXX/YYYYYYYYYY>
- AdMob Rewarded Unit ID: <ca-app-pub-XXXXXXXXXXXXXXXX/YYYYYYYYYY>
- Unity Ads Android Game ID: <NUMERIC_GAME_ID>
- Unity Ads Placements: Banner=<BP_Banner_Android>, Interstitial=<BP_Interstitial_Android>, Rewarded=<BP_Rewarded_Android>
- Interstitial Cooldown Seconds: 120 (minimum 30)
- Reference implementation on this PC (if accessible): D:\LudoVibe (LudoraMonetizationConfig.cs, AdMobMediatedAdService.cs, LudoraAdsBridge.java.txt, LudoraMonetizationBuildHelper.cs)

### REQUIRED PLAYER EXPERIENCE TIMELINE (STRICT POLICY-SAFE FLOW)
1. Open App -> Resolve Google UMP advertising consent FIRST (never mutate independent Firebase Analytics consent). Banner appears ONLY at the bottom of menu screens (Lobby / Home / Shop / Inventory). ZERO fullscreen/interstitial ads on app launch.
2. Tap Play / Start Match -> Immediately hide Banner (`View.GONE`) AND proactively call `WarmupInterstitial()` so both AdMob and Unity Ads fallback interstitials are preloaded in the background before the match finishes.
3. Active Gameplay -> ZERO ads on screen during gameplay (no banners, no interstitials, no mid-turn interruptions).
4. Match Ends (Victory / Result Popup) -> Player may optionally tap a Rewarded Video button (e.g., `2X REWARD`, free coins, skin unlock, or temporary No-Ads). Reward is granted ONLY on verified completion (`onUserEarnedReward` or Unity `COMPLETED` + single-use token), NEVER on early skip/close.
5. Natural Post-Match Break (`BACK TO LOBBY`, `PLAY AGAIN` when `RunState == Ended`, or `LEAVE MATCH TO LOBBY`) -> Try to show a cooldown-capped Interstitial (`120s` default). NEVER show on mid-match Pause -> Restart.
6. Back on Lobby / Shop / Inventory -> Banner reappears cleanly at the bottom (and hide any baked `"BANNER AD SPACE"` placeholder text while live ads are active).

### MANDATORY TECHNICAL & RELIABILITY RULES
1. Dual-Layer AdMob Primary + Unity Ads Direct Fallback:
   - Package `play-services-ads:25.5.0`, `user-messaging-platform:4.0.0`, `com.google.ads.mediation:unity:4.22.0.0`, and `com.unity3d.ads:unity-ads:4.22.0` in `mainTemplate.gradle` (plus full R8 keep rules in `proguard-user.txt`).
   - Initialize Google UMP -> forward consent to Unity Ads (`gdpr.consent`, `privacy.consent`, `UnityAds.setUserConsent`) -> initialize BOTH `MobileAds` AND `UnityAds` directly.
   - Preload BOTH AdMob and Unity Ads placements with exponential backoff retry (`5s -> 15s -> 30s -> 60s`) on `onAdFailedToLoad` so a single failed load NEVER disables ads for the session.
   - Guard fullscreen ads with a `sFullScreenAdShowing` mutex so two ads can never overlap.
   - Automatic Failover: If AdMob Interstitial/Rewarded/Banner fails to fill OR fails to show (`onAdFailedToShowFullScreenContent`), immediately fall back to the matching Unity Ads placement (`BP_Interstitial_Android`, `BP_Rewarded_Android`, `BP_Banner_Android`). Never display two banners simultaneously.
   - Accurate Cooldown: Consume the `120s` Interstitial cooldown ONLY when `OnInterstitialShown` confirms the ad actually displayed on screen (NEVER on failed/unready attempts). Always skip Banners & Interstitials when `NoAdsActive` is true.
   - Refresh menu UI (`RefreshAllViews` + banner sync) on `OnAdsSdkReady` so Rewarded buttons & Banners appear immediately after async SDK init.
   - Use standard anchored adaptive banners (`AdSize.getCurrentOrientationAnchoredAdaptiveBannerAdSize`) so banners fit cleanly at the bottom without overlapping navigation tabs.
   - Expose an `AD PRIVACY OPTIONS` button inside Settings -> Privacy when UMP reports `privacyOptionsRequired == true`.
2. Invalid-Traffic Dev vs. Release Safety Guard:
   - Development builds (`Debug.isDebugBuild && UseTestAdsInDevelopmentBuilds`) MUST ALWAYS resolve to Google's official sample test AdMob App/Unit IDs (`ca-app-pub-3940256099942544~3347511713`) + Unity Ads `testMode = true` even when real production IDs are saved in the config asset.
   - Release builds MUST fail pre-build if any production ID is missing, malformed, or uses Google's sample test prefix (`ca-app-pub-3940256099942544`).
   - Inject `com.google.android.gms.ads.APPLICATION_ID` + `AD_ID` via variant manifests (`launcher/src/debug/AndroidManifest.xml` = sample test ID; `launcher/src/release/AndroidManifest.xml` = production ID).
3. Strict Secret Hygiene & Independent Analytics:
   - NEVER store Unity Stats API Key, Organization Core ID, or server credentials in Unity assets, C#, Java, Git, or APK/AAB.
   - Keep Firebase Analytics consent 100% independent of UMP (`ApplyAdConsent` must NEVER grant or revoke `ANALYTICS_STORAGE`).
   - Keep existing scenes untouched (`0` diff on primary `.unity` scene) and preserve Firebase Push, Analytics, Google Sign-In, and Play Integrity.

### REQUIRED VERIFICATION BEFORE MARKING DONE
1. Unit tests verifying: Dev always forces Google sample test IDs + Unity `testMode=true`; Release blocks test IDs and accepts valid production IDs; Interstitial cooldown starts ONLY on `OnInterstitialShown` (never on `OnInterstitialFailed`) and respects `NoAdsActive`; zero Stats API Key leaks.
2. Build `Dev.apk` and verify via `aapt2` that it contains ONLY Google sample test `APPLICATION_ID` (zero production App ID leak).
3. Build signed `Release.aab` and verify via `jarsigner -verify`, `dexdump`, merged Release `AndroidManifest.xml`, and packaged asset scan that:
   - Signature = `jar verified.`
   - Merged Release manifest has the exact production `APPLICATION_ID`, `AD_ID`, and ZERO test ID leaks (`3940256099942544`).
   - Compiled DEX preserves `AdsBridge` (including Unity fallback methods), `MobileAds`, `UserMessagingPlatform`, `UnityAds`, and all existing Push/Analytics/Auth bridges.
   - All production AdMob Unit IDs + Unity Game/Placement IDs are packaged with zero secret leaks.
```
