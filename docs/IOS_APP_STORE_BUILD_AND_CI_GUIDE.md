# LUDORA — Apple App Store (iOS) Build & Codemagic CI Guide

**Apple App ID:** `6850165122`  
**App Store Name:** `LUDORA: Ludo & Snake Board`  
**Bundle ID:** `com.emperorsmartsolutions.ludora` (Explicit, Team `TK76923XQR` — Emperor Smart Solutions)  
**App Store Connect Draft:** `https://appstoreconnect.apple.com/apps/6850165122/distribution/ios/version/inflight`

---

## 1. What Is Already Implemented in This Repo

1. **Opaque `1024×1024` RGB App Store Icon:** `Assets/Settings/LudoraIosIcon_1024.png` (24-bit RGB, PNG `ColorType=2`, zero alpha — prevents `ITMS-90717`).
2. **Apple Privacy Manifest (`ITMS-91064` / TN3181 compliant):** `Assets/Plugins/iOS/PrivacyInfo.xcprivacy` (declares `UserDefaults CA92.1`, `FileTimestamp C617.1`, `SystemBootTime 35F9.1`, `DiskSpace E174.1`, `NSPrivacyTracking=false`, no empty `NSPrivacyTrackingDomains`).
3. **Native iOS Sign in with Apple & Share Bridge:** `Assets/Plugins/iOS/LudoraIosAuthBridge.mm` (`ASAuthorizationAppleIDProvider` + `UIActivityViewController`) + Apple Guideline 4.8 safety in `AuthLoginOverlay.cs` (no Android-only Google Sign-In button exposed on iOS).
4. **Native iOS AdMob + UMP + ATT + Unity Ads Fallback Bridge:** `Assets/Plugins/iOS/LudoraIosAdsBridge.mm` + `LudoraMonetizationConfig` iOS fields (`IosEnableAdsInRelease = false` fail-closed until real iOS AdMob + iOS Unity Ads IDs are entered).
5. **Apple App Store Force-Update URL:** `ForceUpdateService.DefaultIosAppStoreUrl = "https://apps.apple.com/app/id6850165122"` (zero `play.google.com` references on iOS).
6. **Automated Xcode Exporter & Post-Processor:** `Assets/Editor/LudoraIosBuildPipeline.cs` (`Emperor -> iOS -> Validate / Export iOS Xcode Project`).
7. **Codemagic macOS CI Workflow:** `codemagic.yaml` (`mac_mini_m2`, Xcode `16.2`, `emperor_app_store_connect`, strips the Windows-local Android-only push UPM reference in the ephemeral macOS checkout, runs EditMode tests, builds signed `.ipa`, uploads automatically to TestFlight / App Store Connect!).
8. **Apple-Sized Screenshots Ready (`Format24bppRgb`, zero alpha):**
   - `StoreAssets/AppStore_iOS/iPhone_6_3/` (`1206×2622`, 6 PNGs — Required iPhone medium slot)
   - `StoreAssets/AppStore_iOS/iPhone_6_9/` (`1290×2796`, 6 PNGs — Optional iPhone large slot)
   - `StoreAssets/AppStore_iOS/iPad_13/` (`2064×2752`, 6 PNGs — Required iPad 13" slot)

---

## 2. How to Trigger Your First Signed iOS `.ipa` Upload to App Store Connect (Codemagic)

1. **Commit & push** the repo to GitHub (`origin: https://github.com/essassets-arch/LudoVibe.git`).
2. In **Codemagic** (`codemagic.io`):
   - Add the `LudoVibe` repository (`codemagic.yaml` at repo root is auto-detected).
   - Ensure the `unity_license` environment group and `emperor_app_store_connect` App Store Connect integration (already used by InkClash) are linked.
3. **Trigger a build** by pushing a git tag (or clicking **Start new build → `ios-appstore-release`**):
   ```powershell
   git tag ludora-ios-v1.0.0
   git push origin ludora-ios-v1.0.0
   ```
4. Codemagic (`mac_mini_m2`) will automatically run EditMode tests, export the Xcode project via `LudoraIosBuildPipeline.BuildIosXcodeProject`, sign with App Store Connect provisioning for `com.emperorsmartsolutions.ludora`, build `LUDORA.ipa`, and upload it straight to **App Store Connect → TestFlight / Build** (which also populates the `1024×1024` App Icon automatically!).

---

## 3. Enabling Live iOS Ads (When You Create Your iOS AdMob & iOS Unity Ads Units)

Do **NOT** reuse Android AdMob/Unity IDs on iOS. Once you create the **LUDORA (iOS)** app in AdMob Console and Unity Ads Dashboard:
1. Open `Assets/Resources/LudoraMonetizationConfig.asset` in Unity Inspector and fill:
   - `IosEnableAdsInRelease = true`
   - `IosAdMobAppId` (iOS `ca-app-pub-...~...`)
   - `IosBannerAdUnitId`, `IosInterstitialAdUnitId`, `IosRewardedAdUnitId`
   - `IosUnityAdsGameId` (numeric iOS Game ID) + `BP_Banner_iOS`, `BP_Interstitial_iOS`, `BP_Rewarded_iOS`
2. Push a new `ludora-ios-v1.0.x` tag — `LudoraIosBuildPipeline` automatically emits the CocoaPods `Podfile` (`Google-Mobile-Ads-SDK`, `GoogleUserMessagingPlatform`, `UnityAds 4.22.0`, `GoogleMobileAdsMediationUnity 4.22.0.0`) and `GADApplicationIdentifier`, and `codemagic.yaml` runs `pod install` and builds the workspace `.ipa` automatically.
