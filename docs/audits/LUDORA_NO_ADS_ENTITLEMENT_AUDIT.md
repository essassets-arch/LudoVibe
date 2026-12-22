# LUDORA — No-Ads Entitlement Audit (Phase A)

**Audit Date:** `2026-12-22`  
**Primary Audited Files:** `Assets/Scripts/LudoVibe/Core/GameStateManager.cs`, `Assets/Scripts/LudoVibe/Core/GameModels.cs`, `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`, `Assets/Scripts/LudoVibe/UI/ModalManager.cs`, `Assets/Scripts/LudoVibe/UI/ShopScreenView.cs`

---

## 1. All Current Sources of No-Ads Entitlement

| # | Source | Trigger / Requirement (Release) | Duration Granted | Code Path | Stacks Additively? |
| :-: | :--- | :--- | :---: | :--- | :---: |
| 1 | **Daily Rewards — Day 07** | Sequential 7-day login claim | `3 Days` (`72h`) | `ModalManager.cs:654` → `State.GrantNoAdsHours(72.0)` | Yes |
| 2 | **Christmas Sale Bundle** | `10` Rewarded Ads (`christmas_sale`) *(or IAP)* | `3 Days` (`72h`) | `LudoVibeApp.cs:1661` → `State.GrantNoAdsHours(72.0, txId)` | Yes |
| 3 | **Shop — `16 HOURS` Card** | `5` Rewarded Ads (`remove_ads_16h`) | `16 Hours` | `LudoVibeApp.cs:1572` → `State.GrantNoAdsHours(16.0)` | Yes |
| 4 | **Shop — `5 DAYS` Card** | `15` Rewarded Ads (`remove_ads_5d`) *(or IAP)* | `5 Days` (`120h`) | `LudoVibeApp.cs:1607` → `State.GrantNoAdsHours(120.0)` | Yes |
| 5 | **Lobby — `Renew No-Ads` (`GET`)** | Shares `15` Rewarded Ads (`remove_ads_5d`) *(or IAP)* | `5 Days` (`120h`) | `ModalManager.cs:830` → `WatchNoAds5DaysProgress()` | Yes |
| 6 | **Shop — `15 DAYS` Card** | `30` Rewarded Ads (`remove_ads_15d`) *(or IAP)* | `15 Days` (`360h`) | `LudoVibeApp.cs:1607` → `State.GrantNoAdsHours(360.0)` | Yes |
| 7 | **Shop — `Starter Pack`** *(Proposed Ad-Based `GET`)* | Currently IAP-only (`hidden` in Release); proposed `15` Rewarded Ads (`shop_starter_pack`) | `3 Days` (`72h`) | `ShopScreenView.cs:76` → `BuyPack` (proposed `WatchStarterPackProgress`) | Yes |

---

## 2. Detailed Requirement-by-Requirement Audit

| Requirement | Current Implementation | Audit Status | Exact Finding & File Evidence |
| :--- | :--- | :---: | :--- |
| **Additive stacking without overwriting expiry** | `GameStateManager.GrantNoAdsHours` (lines 454–466): uses `max(NoAdsExpiryUtcTicks, utcNow.Ticks)` as base and adds `hours`. | **PASS** | Correctly stacks `16h + 72h = 88h`. |
| **UTC expiry storage** | Stored in `PlayerSaveData.NoAdsExpiryUtcTicks` (`DateTimeKind.Utc`). | **PASS** | Uses injected `Func<DateTime> _utcNow` (testable & timezone-safe). |
| **Immediate Banner & Interstitial suppression** | Callers manually call `SyncBannerForCurrentScreen()` after `GrantNoAdsHours`; `AdMobMediatedAdService` queries `() => State.IsNoAdsActive`. | **PARTIAL** | Works on grant, **but** callers must remember to call `SyncBannerForCurrentScreen()` manually; no automatic event fired by entitlement service! |
| **Rewarded ads remain available when permitted** | Rewarded ad methods do not block on `IsNoAdsActive`. | **PASS** | Opt-in skin unlocks, coin packs, 2X victory, and No-Ads extensions remain available during active No-Ads. |
| **Survives application restart** | Saved in `PlayerPrefs` (`ludo_vibe_unity_save_v1`) via `State.Save()`. | **PASS** | Verified by `NoAdsExpiry_UsesRealUtcTimestampAndExpiresCleanly`. |
| **Cloud Save never reduces valid entitlement** | `GameStateManager.MergeSaveData` (line 279): `Math.Max(local.NoAdsExpiryUtcTicks, cloud.NoAdsExpiryUtcTicks)`. | **PASS** | Monotonic maximum protects valid entitlements across devices. |
| **Expired entitlement reactivates normal ads** | `IsNoAdsActive` returns `false` once `utcNow.Ticks >= NoAdsExpiryUtcTicks`. | **DEFECT (`NOADS-001`)** | **Medium:** `LudoVibeApp.Update()` never checks for mid-session expiry transition! If No-Ads expires while player sits on Lobby/Shop/Inventory, `SyncBannerForCurrentScreen()` is NOT called until next screen change, and `no_ads_expired` analytics event is never emitted. |
| **Corrupted / invalid expiry data fails safely** | `GameStateManager.Sanitize` (line 113) & `RefreshNoAdsDerivedDays` (line 121). | **DEFECT (`NOADS-002`)** | **Medium:** No upper-bound validation on `NoAdsExpiryUtcTicks`! A corrupted value like `long.MaxValue` or negative ticks `< 0` causes `new DateTime(ticks)` or `AddHours(hours)` to throw `ArgumentOutOfRangeException`, or overflows `Mathf.CeilToInt((float)remDays)`, or poisons Cloud Save permanently via `Math.Max`! Also legacy `NoAdsDays` migration has no clamp (corrupted `NoAdsDays = 9999999` creates an invalid date!). |
| **Accurate UI status copy (`RenewNoAds` & `Profile`)** | `ModalManager.cs:784-804` (`OpenRenewNoAds`); `ModalManager.cs:1174` (`OpenProfile`) | **DEFECT (`NOADS-003`)** | **Medium (`AUD-010 #6`):** `OpenRenewNoAds` hardcodes `"1 DAY LEFT!"` and `"CURRENT: 5 DAYS / ENDING IN 1 DAY"` even when `RemainingNoAdsDays == 0` or `RemainingNoAdsDays == 14`! |

---

## 3. Target `NoAdsEntitlementService` Specification (Phase B)

Create `Assets/Scripts/LudoVibe/Monetization/NoAdsEntitlementService.cs` as the single authoritative No-Ads engine:

1. **Corruption Bounds (`MaxEntitlementDays = 3650` / 10 years, `MinValidUtcTicks = 2020-01-01`):**
   - `SanitizeExpiryTicks(long rawTicks, DateTime nowUtc)`: returns `0` if `rawTicks <= 0`, `rawTicks < MinValidUtcTicks`, or `rawTicks > nowUtc.AddDays(MaxEntitlementDays).Ticks` (prevents `ArgumentOutOfRangeException`, integer overflow, and Cloud Save poisoning!).
   - Legacy `NoAdsDays` migration clamped to `[0, 365]`.
2. **Idempotent Additive Grant:**
   - `GrantHours(double hours, string sourcePlacementId, string transactionId)`:
     - Validates `hours > 0 && hours <= 8760` (1 year max per single grant).
     - Enforces idempotency via `RecordTransactionId(transactionId)` when non-empty.
     - Computes `baseUtc = IsActive ? ExpiryUtc : nowUtc`; clamps result to `nowUtc.AddDays(MaxEntitlementDays)`.
     - Fires `OnActivated(sourcePlacementId, hours, newExpiryUtc)` → triggers `MonetizationAnalytics.TrackNoAdsActivated(...)` AND immediate `AdManager.SyncBannerForCurrentScreen()`.
3. **Mid-Session Expiry Detection (`Tick(DateTime nowUtc)`):**
   - Tracks `_wasActive`. On transition `true -> false`:
     - Clears derived `NoAdsDays = 0`.
     - Fires `OnExpired()` → emits `no_ads_expired` analytics event AND immediately re-syncs Banner & UI (`SyncBannerForCurrentScreen()`, `RefreshAllViews()`).
4. **Dynamic UI Formatter (`FormatStatusSummary()`):**
   - Drives `RenewNoAds` (`"AD-FREE ACTIVE: 2d 14h LEFT"` vs `"NO ACTIVE AD-FREE PASS"`) and `Profile` accurately from real remaining UTC time.
5. **Required Regression Tests:**
   - `NoAdsEntitlement_AdditiveStacking_SurvivesRestartAndCloudMerge()`
   - `NoAdsEntitlement_CorruptNegativeAndFarFutureTicks_FailSafelyWithoutCrash()`
   - `NoAdsEntitlement_MidSessionExpiry_FiresExpiredEventAndReenablesBannerEligibility()`
   - `NoAdsEntitlement_CloudMerge_NeverReducesValidExpiry_AndSanitizesCorruptRemoteTicks()`
