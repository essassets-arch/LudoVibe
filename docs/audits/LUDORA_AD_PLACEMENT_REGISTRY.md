# LUDORA — Complete Advertisement Placement Registry (Phase A Audit + Target Schema)

**Audit Date:** `2026-12-22`  
**Scope:** Every Rewarded, Banner, and Interstitial placement currently in code (`D:\LudoVibe`), plus the 2 proposed ad-based `GET` placements to fulfill `"make all ad based get"` (pending Phase C approval).

---

## 1. Existing 12 Rewarded Ad Placements (Audited From Source Code)

All 12 existing placements route through `IAdService.ShowRewardedVerified(placementId, callback)` → AdMob Rewarded (`ca-app-pub-9661048212416719/2041434150` Release / `.../5224354917` Dev) → Unity Ads Fallback (`BP_Rewarded_Android`).

| # | Placement ID | Format | Current Call Site (`File : Method`) | Eligible Screen(s) | Ads Needed / Progress Key | Exact Reward | Cooldown / Limit | Current Idempotency Prefix | Audit Finding |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | `unlock_skin` | Rewarded | `ModalManager.cs:1049` (`OpenItemPreview`) | `Inventory`, `MatchSetup` (via `ItemPreview`) | `5` ads (`t_<id>` or `d_<id>`) | Unlock & equip chosen Token (`16` skins) or Dice (`4` dice) | One-time per cosmetic | `skin_ad_<tok>` | Fires unwanted `showInterstitialOnCollect: true` right after 5th rewarded ad (`AUD-005`). |
| 2 | `christmas_sale` | Rewarded | `LudoVibeApp.cs:1633` (`WatchChristmasSaleProgress`) | `Lobby` (`EVENTS`), `Shop`, `Settings` → `DiwaliSpecial` modal | `10` ads (`christmas_sale`) | `lantern` + `diya` + `diwali` dice + `72h` No-Ads + `+6,000` Coins | Repeatable (resets `0/10`); requires `LiveOpsEnabled` | `christmas_sale_<tok>` + `_noads_` + `_coins_` | Label clipping (`AUD-010 #1`) & naming mismatch (`AUD-010 #2`). |
| 3 | `remove_ads_16h` | Rewarded | `LudoVibeApp.cs:1549` (`WatchNoAdsProgress`) | `Shop` (`16 HOURS` sunburst card) | `5` ads (`Data.NoAdsAdProgress`) | `16` hours No-Ads (additive UTC) | Repeatable (resets `0/5`) | `noads_ad_<tok>` | Legacy separate field `NoAdsAdProgress` instead of unified `AdProgress`. |
| 4 | `remove_ads_5d` | Rewarded | `LudoVibeApp.cs:1592` (`WatchNoAds5DaysProgress`) | `Shop` (`5 DAYS` card) & `Lobby` → `RenewNoAds` (`GET`) | `15` ads (`noads_5d`) | `5 Days` (`120h`) No-Ads (additive UTC) | Repeatable (resets `0/15`) | `remove_ads_5d_<tok>` | `RenewNoAds` shows static `"1 DAY LEFT!"` copy (`AUD-010 #6`) and doesn't show `(X/15)` on its `GET` button. |
| 5 | `remove_ads_15d` | Rewarded | `LudoVibeApp.cs:1595` (`WatchNoAds15DaysProgress`) | `Shop` (`15 DAYS` card) | `30` ads (`noads_15d`) | `15 Days` (`360h`) No-Ads (additive UTC) | Repeatable (resets `0/30`) | `remove_ads_15d_<tok>` | Works cleanly; needs centralized placement registry + analytics. |
| 6 | `shop_free_coins` | Rewarded | `LudoVibeApp.cs:1471` (`ClaimFreeShopCoins`) | `Shop` (`FREE COINS`: `200`, `500`, `600`) | `1` ad | `+200`, `+500`, or `+600` Coins | **2 min** UTC shared cooldown (`LastFreeShopCoinsUtcTicks`) | `shop_free_<tok>` | Triggers interstitial on `COLLECT` immediately after rewarded video (`AUD-005`). |
| 7 | `shop_pack_6k` | Rewarded | `LudoVibeApp.cs:1503` (`WatchCoinPack6kProgress`) | `Shop` (`6K + 3K Extra`) | `5` ads (`coin_pack_6k`) | `+9,000` Coins | Repeatable (resets `0/5`) | `shop_pack_6k_<tok>` + `_grant_` | Triggers interstitial on `COLLECT` immediately after 5th rewarded video (`AUD-005`). |
| 8 | `shop_pack_15k` | Rewarded | `LudoVibeApp.cs:1506` (`WatchCoinPack15kProgress`) | `Shop` (`15K + 7.5K Extra`) | `10` ads (`coin_pack_15k`) | `+22,500` Coins | Repeatable (resets `0/10`) | `shop_pack_15k_<tok>` + `_grant_` | Same post-rewarded interstitial collision (`AUD-005`). |
| 9 | `shop_pack_50k` | Rewarded | `LudoVibeApp.cs:1509` (`WatchCoinPack50kProgress`) | `Shop` (`50K + 25K Extra`) | `20` ads (`coin_pack_50k`) | `+75,000` Coins | Repeatable (resets `0/20`) | `shop_pack_50k_<tok>` + `_grant_` | Same post-rewarded interstitial collision (`AUD-005`). |
| 10 | `reward_rush` | Rewarded | `ModalManager.cs:587` (`OpenRewardRush`) | `Lobby` (`GET COIN` tile) → `RewardRush` modal | **BUG:** UI shows `1/2/3` chips, code unlocks 1 tier per `1` ad! | Unlocks Tier 2 (`1,800`), Tier 3 (`2,500`) | `LiveOpsEnabled`; timer is visual-only (`12h`) | `rr_ad_<tok>` | Chip count vs. code mismatch (`AUD-010 #3`) + `CLAIM` triggers interstitial after rewarded ad. |
| 11 | `match_setup_500` | Rewarded | `LudoVibeApp.cs:1430` (`ClaimMatchSetupBonusCoins`) | `MatchSetup` modal (only when `Coins < EntryFee`) | `1` ad | `+500` Coins | **15 min** UTC cooldown (`LastMatchSetupBonusUtcTicks`) | `setup_bonus_<tok>` | Properly guarded with `_matchSetupBonusInFlight`, verified token & cooldown. |
| 12 | `victory_double` | Rewarded | `ModalManager.cs:1770` (`OpenVictory`) | `Victory` podium (paid offline wins only, `humanPrize > 0`) | `1` ad | Extra `+100%` of won match pot (`AwardedCoins`) | **1×** per `MatchId` (`double_<matchId>`) | `double_<matchId>` | Properly idempotent via `MatchTransactionManager.TryClaimDoubleReward`. |

---

## 2. Proposed New Ad-Based `GET` Placements (For Phase C Approval — `"make all ad based get"`)

Currently hidden in Android Release because `IsIapEnabled == false`. Pending owner approval in Phase C, registering these 2 placements makes **100%** of Shop & Offer `GET` buttons work cleanly on verified Rewarded Ads:

| # | Proposed Placement ID | Format | UI Location | Proposed Ads Required | Progress Key | Existing Reward (Unchanged) | Note |
| :-: | :--- | :--- | :--- | :---: | :--- | :--- | :--- |
| 13 | `shop_starter_pack` | Rewarded | `Shop` → `StarterPackBanner` (`GET` / `SAVE 14%`) | `15` ads *(confirm in Phase C)* | `starter_pack` | `+20,000` Coins + `3 Days` (`72h`) No-Ads | Keeps exact reward; repeatable or 1× per account (confirm preference in Phase C). |
| 14 | `shop_coin_chest_50k` | Rewarded | `Shop` → `OfferChest` → `ModalId.CoinOffer` (`GET` / `SAVE 54%`) | `15` ads *(confirm in Phase C)* | `coin_chest_50k` | `+50,000` Coins | Keeps exact `50,000` reward (scales proportionally between `15K=10 ads` and `75K=20 ads`). |

---

## 3. Banner & Interstitial Placements (Audited & Registered)

### 3.1 Banner Placement

| Placement ID | Format | Eligible Screens | Suppression Rules | Provider Mapping |
| :--- | :--- | :--- | :--- | :--- |
| `menu_bottom_banner` | Adaptive Anchored Banner | `Lobby`, `Inventory`, `Shop` ONLY | Hidden on `Ludo`, `SnakeLadder`, `ForceUpdateOverlay`, `IsNoAdsActive == true`, or `sFullScreenAdShowing == true` | AdMob `9229659030` (Dev `9214589741`) → Unity `BP_Banner_Android` |

### 3.2 Interstitial Placements (All 7 Audited Call Sites)

| # | Target Placement ID | Current Call Site (`File : Method`) | Trigger Action | Eligible When | Policy Audit Verdict |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 1 | `inter_post_match_exit` | `LudoVibeApp.cs:1303` (`LeaveActiveMatchToLobby`) | `BACK TO LOBBY` / `LEAVE MATCH` | Post-match / leaving gameplay, `!NoAds`, cooldown elapsed | **KEEP (Primary AdMob-safe natural break)** |
| 2 | `inter_post_match_rematch` | `LudoVibeApp.cs:1244` (`RestartActiveMatch`) | `PLAY AGAIN` when `RunState == Ended` | Post-match rematch only (never mid-match Pause → Restart) | **KEEP (Primary AdMob-safe natural break)** |
| 3 | `inter_mode_launch` | `LudoVibeApp.cs:994, 856` (`OpenSetup`, `OpenOnlineLobby`) | Tapping Lobby Mode Cards (`Vs Computer`, `Local`, `Snake`, `Online`) | Lobby screen, `!NoAds`, cooldown & post-rewarded grace elapsed | **KEEP (Coarse transition, governed by central policy)** |
| 4 | `inter_menu_nav` | `LudoVibeApp.cs:954` (`GoScreen`) | Switching `Lobby ↔ Inventory ↔ Shop` | Menu screens only, `!NoAds`, cooldown & grace elapsed | **KEEP (Configurable toggle; central cooldown prevents spam)** |
| 5 | `inter_popup_open` | `LudoVibeApp.cs:1020` (`OpenModal`) | Opening Lobby/Nav/Shop popups (excludes `PrivacyLegal`, `LanguagePicker`, in-match `Settings`) | Menu screen & no modal open, `!NoAds`, cooldown & grace elapsed | **AUDIT CAUTION:** Risky when opening a Rewarded modal (`RewardRush`, `ChristmasSale`) — recommend skipping for Rewarded-only modals so user doesn't see an Interstitial *before* tapping `WATCH`! |
| 6 | `inter_reward_collect` | `ModalManager.cs:1106` (`OpenCongrats`) | Tapping `COLLECT` on Congrats modal | Free-grant rewards only (`DailyRewards` D1–D6, `DailySpin`, `FB Group`) | **FIX REQUIRED (`AUD-005`):** Disable on Rewarded-Video Congrats (`FreeCoins`, `CoinPacks`, `RewardRush`, `UnlockSkin`) so users never get hit by 2 back-to-back fullscreen ads! |
| 7 | `inter_renew_noads_close` | `ModalManager.cs:780` (`OpenRenewNoAds` `X`) | Closing `RenewNoAds` popup | Menu screen, `!NoAds` | **RECOMMEND DISABLE BY DEFAULT:** Showing an interstitial on `X` close is a classic AdMob "unexpected ad on dismiss" UX complaint; keep registered with `Enabled = false` unless explicitly approved. |
| 8 | `inter_cosmetic_equip` | `ModalManager.cs:1044` (`OpenItemPreview` `EQUIP NOW`) | Equipping an already-owned pawn/dice | Inventory screen, `!NoAds` | **RECOMMEND DISABLE BY DEFAULT:** Micro-interaction interruption; keep registered in `AdPlacementRegistry` with `Enabled = false` unless explicitly approved. |

---

## 4. Target `AdPlacementDefinition` Schema (For `AdPlacementRegistry`)

Every placement in `AdPlacementRegistry` will declare these exact immutable fields:

```csharp
public sealed class AdPlacementDefinition
{
    public string PlacementId;                  // Unique canonical ID (e.g., "unlock_skin", "inter_post_match_exit")
    public AdFormat Format;                     // Banner | Interstitial | Rewarded
    public bool EnabledByDefault;               // Central policy kill-switch per placement
    public ScreenId[] EligibleScreens;          // Explicit screen allowlist
    public bool AllowedDuringGameplay;          // Always false for Banner/Interstitial; true only for Victory/Post-match Rewarded
    public bool SuppressedByNoAds;              // true for Banner & Interstitial; false for opt-in Rewarded
    public int CooldownSeconds;                 // Placement-specific UTC cooldown (0 = none; Interstitial uses central cooldown)
    public int RequiredCompletions;             // 1 for single-watch rewards; 5/10/15/20/30 for multi-ad unlock/pack tiers
    public string ProgressKey;                  // Save key in PlayerSaveData.AdProgress (if multi-ad)
    public string AdMobUnitKey;                 // Maps to Banner/Interstitial/Rewarded unit in LudoraMonetizationConfig
    public string UnityFallbackPlacementKey;    // Maps to BP_Banner_Android / BP_Interstitial_Android / BP_Rewarded_Android
    public string AnalyticsCategory;            // e.g., "cosmetic_unlock", "no_ads_pass", "coin_pack", "post_match"
    public string RewardSummary;                // Human-readable audit description of exact reward (no secret or currency changes)
}
```
