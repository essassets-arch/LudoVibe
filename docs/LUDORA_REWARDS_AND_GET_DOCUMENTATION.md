# LUDORA — Complete Rewards, `GET` Buttons & Ad-Unlock Documentation

> **Single-Source Reference** documenting every reward flow, `GET` / `CLAIM` / `WATCH` button, inventory cosmetic unlock, No-Ads duration pass, cooldown rule, ad format trigger, persistence key, and Release vs. Development behavior in **LUDORA** (`d:\LudoVibe`).
>
> **Verified Against Source Code & Binaries:** `2026-12-22` (`v1.0.5`, `versionCode 6`)  
> **Primary Source Files:**
> - `Assets/Scripts/LudoVibe/Monetization/AdManager.cs`
> - `Assets/Scripts/LudoVibe/Monetization/AdPlacementRegistry.cs`
> - `Assets/Scripts/LudoVibe/Monetization/AdPolicyEngine.cs`
> - `Assets/Scripts/LudoVibe/Monetization/AdNetworkRouter.cs`
> - `Assets/Scripts/LudoVibe/Monetization/RewardVerificationService.cs`
> - `Assets/Scripts/LudoVibe/Monetization/NoAdsEntitlementService.cs`
> - `Assets/Scripts/LudoVibe/Monetization/MonetizationAnalytics.cs`
> - `Assets/Scripts/LudoVibe/Core/LudoVibeApp.cs`
> - `Assets/Scripts/LudoVibe/Core/GameModels.cs`
> - `Assets/Scripts/LudoVibe/Core/GameStateManager.cs`
> - `Assets/Scripts/LudoVibe/Core/EconomyAndServices.cs`
> - `Assets/Scripts/LudoVibe/Core/AdMobMediatedAdService.cs`
> - `Assets/Scripts/LudoVibe/Core/LudoraMonetizationConfig.cs`
> - `Assets/Resources/LudoraMonetizationConfig.asset`
> - `Assets/Scripts/LudoVibe/UI/LobbyScreenView.cs`
> - `Assets/Scripts/LudoVibe/UI/ShopScreenView.cs`
> - `Assets/Scripts/LudoVibe/UI/InventoryScreenView.cs`
> - `Assets/Scripts/LudoVibe/UI/ModalManager.cs`
> - `Assets/Scripts/LudoVibe/UI/PrivacyConsentOverlay.cs`
> - `Assets/Scripts/LudoVibe/UI/UiKit.cs`

---

## 1. Quick Master Summary — Every Reward & `GET` Button in LUDORA

| Feature / Location | Button / CTA Label | Requirement (Android Release) | Exact Reward Granted | Cooldown / Limit | Ad Format & Placement Key |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Daily Rewards (Days 1–6)** *(Bottom Nav → `REWARDS`)* | Tap active Day card (`Today`..`Day 06`) | Free tap (sequential order) | Day 1: `+500` · Day 2: `+700` · Day 3: `+1,000` · Day 4: `+1,200` · Day 5: `+1,500` · Day 6: `+2,000` Coins | **20 hours** UTC between claims | No rewarded ad; Interstitial on `COLLECT` |
| **Daily Rewards (Day 7)** *(Bottom Nav → `REWARDS`)* | Tap `Day 07` card | Free tap (after Days 1–6) | **`+3,000` Coins** + **`3 Days` (`72h`) No-Ads** + **`Hot Balloon` Pawn** (`balloon`, auto-equipped) | **20 hours** after Day 6; **recurring Week 2+ reset** 20h after Day 7 | None (No-Ads activates immediately) |
| **Inventory — Pawns** *(Bottom Nav → `INVENTORY`)* | `0/5 ADS` → Preview `WATCH ADS (X/5)` | **5 Rewarded Ads** per locked pawn (`16` locked skins) | Unlocks & auto-equips chosen Pawn skin | One-time permanent unlock per skin | Rewarded (`unlock_skin`); no immediate back-to-back Interstitial (`45s` post-rewarded grace) |
| **Inventory — Dice** *(Bottom Nav → `INVENTORY` → Dice tab)* | `0/5 ADS` → Preview `WATCH ADS (X/5)` | **5 Rewarded Ads** per locked die (`4` locked dice) | Unlocks & auto-equips chosen Dice skin | One-time permanent unlock per die | Rewarded (`unlock_skin`); no immediate back-to-back Interstitial (`45s` post-rewarded grace) |
| **Christmas Sale** *(Bottom Nav → `EVENTS` / Shop / Settings)* | `GET` (timer line shows `Watch Ads (X/10)`) | **10 Rewarded Ads** *(or IAP if IAP enabled)* | **`Holiday Lantern` (`lantern`)** + **`Christmas Dice` (`diwali`)** + **`Festive Flame` (`diya`)** + **`3 Days` (`72h`) No-Ads** + **`+6,000` Coins** | Repeatable (progress resets to `0/10` after grant) | Rewarded (`christmas_sale`); no interstitial on `COLLECT` |
| **Shop — Starter Pack** | `Watch (0/15)` *(or `GET` if IAP enabled)* | **15 Rewarded Ads** *(100% Ad-Based `GET` in Android)* | **`+20,000` Coins** + **`3 Days` (`72h`) No-Ads** | Repeatable (progress resets `0/15`, stacks additively) | Rewarded (`shop_starter_pack`); no interstitial on `COLLECT` |
| **Shop — Remove Ads `16 HOURS`** | `Watch (0/5)` | **5 Rewarded Ads** | **`16 Hours` No-Ads** | Repeatable (progress resets `0/5`, stacks additively) | Rewarded (`remove_ads_16h`) |
| **Shop — Remove Ads `5 DAYS`** | `Watch (0/15)` *(or `GET` if IAP enabled)* | **15 Rewarded Ads** *(or IAP)* | **`5 Days` (`120h`) No-Ads** | Repeatable (progress resets `0/15`, stacks additively) | Rewarded (`remove_ads_5d`) |
| **Shop — Remove Ads `15 DAYS`** | `Watch (0/30)` *(or `GET` if IAP enabled)* | **30 Rewarded Ads** *(or IAP)* | **`15 Days` (`360h`) No-Ads** | Repeatable (progress resets `0/30`, stacks additively) | Rewarded (`remove_ads_15d`) |
| **Shop — Free Coins (`200` / `500` / `600`)** | `CLAIM` | **1 Rewarded Ad** | `+200`, `+500`, or `+600` Coins | **2 minutes** UTC shared cooldown | Rewarded (`shop_free_coins`); no back-to-back Interstitial |
| **Shop — Coin Pack `6K (+3K Extra)`** | `Watch (0/5)` *(or `GET` if IAP enabled)* | **5 Rewarded Ads** *(or IAP)* | **`+9,000` Coins** | Repeatable (resets `0/5`) | Rewarded (`shop_pack_6k`); no back-to-back Interstitial |
| **Shop — Coin Pack `15K (+7.5K Extra)`** | `Watch (0/10)` *(or `GET` if IAP enabled)* | **10 Rewarded Ads** *(or IAP)* | **`+22,500` Coins** | Repeatable (resets `0/10`) | Rewarded (`shop_pack_15k`); no back-to-back Interstitial |
| **Shop — Coin Pack `50K (+25K Extra)`** | `Watch (0/20)` *(or `GET` if IAP enabled)* | **20 Rewarded Ads** *(or IAP)* | **`+75,000` Coins** | Repeatable (resets `0/20`) | Rewarded (`shop_pack_50k`); no back-to-back Interstitial |
| **Shop — 50K Coin Chest** *(Special Offer Banner → `ModalId.CoinOffer`)* | `GET` (shows `Watch Ads (X/15)`) | **15 Rewarded Ads** *(100% Ad-Based `GET` in Android)* | **`+50,000` Coins** | Repeatable (resets `0/15`) | Rewarded (`shop_coin_chest_50k`); no back-to-back Interstitial |
| **Lobby — `DAILY SPIN`** *(Top-Left Meta Tile)* | `SPIN NOW!` | Free spin | Random slice: `100`, `200`, `250`, `500`, `750`, `1,000`, `2,000`, or `5,000` Coins | **3 hours** UTC cooldown | Interstitial on open & `COLLECT` (subject to `60s` cooldown) |
| **Lobby — `GET COIN` (Reward Rush)** *(Top-Right Meta Tile)* | `WATCH` to fill chips / `CLAIM` to collect | Tier 1 (`1,200`) unlocked; Tier 2 (`1,800`) = **2** Rewarded Ads; Tier 3 (`2,500`) = **3** Rewarded Ads | Up to **`5,500` Coins** per 12h UTC cycle (`1,200` + `1,800` + `2,500`; Tier 0 `200` starts claimed) | **Real 12-hour UTC reset** (`RewardRushWindowStartUtcTicks`) | Rewarded (`reward_rush`); no back-to-back Interstitial |
| **Lobby — `NO ADS OFFER` (Renew No-Ads)** *(Bottom-Right Meta Tile)* | `GET` (`SAVE 50%`, shows `Watch Ads (X/15)`) | Shares **`15` Rewarded Ads** counter (`noads_5d`) *(or IAP)* | **`5 Days` (`120h`) No-Ads** | Repeatable (stacks additively); shows real remaining No-Ads duration | Rewarded (`remove_ads_5d`); no punitive Interstitial on `X` close |
| **Lobby — `FB GROUP`** *(Bottom-Left Meta Tile)* | `JOIN ON Facebook` *(Tile hidden unless `FacebookGroupUrl` is configured)* | Opens verified HTTPS `FacebookGroupUrl` | Honest community link (never grants fake coins without real destination/verification) | Only visible when `FacebookGroupUrl` is set in `LudoraMonetizationConfig` | Policy-managed Interstitial on open |
| **Match Setup — Low Coins Bonus** *(Shown only when Coins < Entry Fee)* | `GET 500` | **1 Rewarded Ad** | **`+500` Coins** | **15 minutes** UTC cooldown | Rewarded (`match_setup_500`) |
| **Victory Podium — Match Win & `2X REWARD`** | `2X REWARD` | Win a paid offline match + **1 Rewarded Ad** | Base Pot = `EntryFee × PlayerCount` (`200`..`20,000`); `2X` grants an extra `+100%` of won pot | 1× per won match (`double_<matchId>`) | Rewarded (`victory_double`) |

---

## 2. How Build Modes Control `GET`, Ads & IAP

LUDORA separates **Ad availability** (`IsAdsEnabled`) and **In-App Purchase availability** (`IsIapEnabled`) so there are zero broken or dead buttons across build configurations:

| Runtime Mode | `IsAdsEnabled` | `IsIapEnabled` | How `GET` Buttons & Shop Cards Behave |
| :--- | :---: | :---: | :--- |
| **Android Release (`EnableAdsInRelease = true`)** *(Current Live Config)* | **`true`** (`AdManager` → `AdNetworkRouter` → live AdMob + on-demand Unity Ads fallback) | **`false`** (`UnavailableIapService`, fail-closed) | **100% Ad-Based `GET`**: Every Shop & Offer item (including `Starter Pack` `15` ads, `50K Coin Chest` `15` ads, `Remove Ads` `5/15/30` ads, `Coin Packs` `5/10/20` ads, `Christmas Sale` `10` ads, `Renew No-Ads` `15` ads, `Inventory` `5` ads) runs via verified Rewarded Video Ads (`Watch (X/Y)` or `GET`). |
| **Android Development APK (`Debug.isDebugBuild`, `UseAdBasedGetInDevelopment = true`)** | **`true`** (Forces Google Sample Test Ad IDs + Unity `testMode=true`, `0s` interstitial cooldown) | **`false`** (`UnavailableIapService`, matches Release 100% Ad-Based `GET`) | Every `GET`, `Watch (X/Y)`, `CLAIM`, `0/5 ADS`, and `2X REWARD` button plays a **Google Sample Test Rewarded Ad** so QA tests the exact same ad-based flow as Release with zero fake IAP shortcut. |
| **Unity Editor Play Mode** | **`true`** (`SandboxAdService` via `AdManager` — instant verified token) | **`true`** (`SandboxIapService` — instant receipt) | Instant deterministic QA & automated testing with zero network ad requests. |
| **iOS Release (`IosEnableAdsInRelease = false`) / Free-Only Fallback** | **`false`** (`UnavailableAdService`) | **`false`** (`UnavailableIapService`) | Shop hides all ad/IAP rows and displays the **`FREE PLAY EDITION`** card; locked Inventory items show **`COMING SOON`** (non-interactable); `GET COIN`, `NO ADS OFFER`, `Christmas Sale`, `GET 500`, and `2X REWARD` stay hidden. |
| **Remote Kill-Switch (`LiveOpsEnabled = false`)** | Unchanged | Unchanged | Closes and blocks `DailyRewards`, `DailySpin`, `RewardRush`, and `Christmas Sale` (`ModalId.DiwaliSpecial`). |

---

## 3. Detailed Breakdown by Screen & Popup

### 3.1 Daily Rewards (`ModalId.DailyRewards`)
- **Where Players Open It:** Bottom Nav **`REWARDS`** tab, Settings → **`Daily Rewards`**, or Shop Free-Play Card → **`DAILY REWARDS`**.
- **Visual Layout:** Floating red ribbon (`DAILY REWARDS`), 3×2 grid for Days 1–6 (Day 1 golden `Today`, Day 2 purple `Tomorrow`, Days 3–6 royal blue `Day 03`–`Day 06`), and a wide golden banner card for `Day 07`.
- **Progression & Cooldown Logic (`GameStateManager.TryClaimDailyDay`):**
  - Strictly sequential: players must claim Day 1 before Day 2, up to Day 7. Tapping a future day displays `"Claim Day 0X first!"`.
  - Enforces a **20-hour real UTC cooldown** (`DailyRewardCooldown = TimeSpan.FromHours(20)`) stored in `PlayerSaveData.LastDailyRewardUtcTicks`. Tapping early displays `"Next reward ready in Xh YYm!"`.
  - Claimed days are stored in `PlayerSaveData.DailyClaimed` (`List<int>`) and merged via union on Cloud Save so claims are never lost across devices.

| Day | Card Label | Visual Graphic | Reward | Post-Claim Interstitial |
| :---: | :--- | :--- | :--- | :---: |
| **1** | `Today` | Single Gold Coin | **`+500` Coins** | Yes (on `COLLECT`) |
| **2** | `Tomorrow` | Single Gold Coin | **`+700` Coins** | Yes (on `COLLECT`) |
| **3** | `Day 03` | Single Gold Coin | **`+1,000` Coins** | Yes (on `COLLECT`) |
| **4** | `Day 04` | Coin Stack | **`+1,200` Coins** | Yes (on `COLLECT`) |
| **5** | `Day 05` | Coin Stack | **`+1,500` Coins** | Yes (on `COLLECT`) |
| **6** | `Day 06` | Coin Stack | **`+2,000` Coins** | Yes (on `COLLECT`) |
| **7** | `Day 07` | Coin Stack + No-Ads + Balloon Pawn | **`+3,000` Coins** + **`3 Days` (`72h`) No-Ads** + **`Hot Balloon` Pawn** (`balloon`, unlocked & equipped) | **No** (No-Ads immediately active; Banner hides) |
| **Total** | **7-Day Streak** | — | **`9,900` Coins + `3 Days` No-Ads + `Hot Balloon` Pawn** | — |

---

### 3.2 Inventory — Pawns & Dice (`InventoryScreenView` + `ModalId.ItemPreview`)
- **Where Players Open It:** Bottom Nav **`INVENTORY`** tab (`NEW!` badge) or tapping any locked thumbnail in `MatchSetup`.
- **Tabs:**
  - **Pawns Tab (left folder tab):** 3-column grid of all `18` token sets, each previewing Red, Green, Blue, and Yellow variants.
  - **Dice Tab (right folder tab):** 3-column grid of all `5` dice designs (6-pip face preview).
- **Card Footer States:**
  1. **`✓ EQUIPPED`** (green bar + bright green card halo): Currently active cosmetic.
  2. **`EQUIP`** (blue bar): Owned; tapping opens Preview → `EQUIP NOW` (equips, refreshes board & UI, closes, and triggers cooldown-capped exit Interstitial).
  3. **`▶ 0/5 ADS`** (golden progress fill bar inside orange/green/purple footer): Locked; tapping opens `ItemPreview` with a **`WATCH ADS (X/5)`** button.
  4. **`COMING SOON`** (dark disabled bar): Shown only if `IsAdsEnabled == false`.
- **Unlock Flow (`ModalManager.OpenItemPreview`):**
  - Uses Rewarded Ad placement **`"unlock_skin"`** with single-use verification idempotency key `skin_ad_<token>`.
  - Progress is persisted per item in `PlayerSaveData.AdProgress`:
    - Tokens use key **`"t_<id>"`** (e.g., `"t_doll"`, `"t_cat"`).
    - Dice use key **`"d_<id>"`** (e.g., `"d_star"`, `"d_diwali"`).
  - Watching ads 1–4 shows toast `"Ad watched (X/5)!"` and immediately fills the golden progress bar.
  - Watching the **5th ad** permanently adds the ID to `OwnedTokens` / `OwnedDice`, equips it immediately, and opens the **`YOU UNLOCKED`** Congrats popup (which triggers a cooldown-capped Interstitial on `COLLECT`).

#### Complete Token (Pawn) Catalog (`18` Items)

| # | Internal ID | Display Name | Header Color | Unlock Rule | Alternate Unlock Source |
| :---: | :--- | :--- | :---: | :--- | :--- |
| 1 | `pin` | **Classic Pin** | Orange | **Free Starter** (Default Equipped) | Owned at install |
| 2 | `pawn` | **Royal Pawn** | Green | **Free Starter** | Owned at install |
| 3 | `doll` | **Matryoshka** | Orange | `5` Rewarded Ads (`t_doll`) | — |
| 4 | `cat` | **Lucky Cat** | Green | `5` Rewarded Ads (`t_cat`) | — |
| 5 | `heart` | **Candy Heart** | Purple | `5` Rewarded Ads (`t_heart`) | — |
| 6 | `bear` | **Teddy Bear** | Orange | `5` Rewarded Ads (`t_bear`) | — |
| 7 | `balloon` | **Hot Balloon** | Orange | `5` Rewarded Ads (`t_balloon`) | **Daily Rewards Day 07** |
| 8 | `soccer` | **Goal Ball** | Orange | `5` Rewarded Ads (`t_soccer`) | — |
| 9 | `lollipop` | **Swirl Pop** | Orange | `5` Rewarded Ads (`t_lollipop`) | — |
| 10 | `crown` | **King Medallion** | Green | `5` Rewarded Ads (`t_crown`) | — |
| 11 | `lantern` | **Holiday Lantern** | Purple | `5` Rewarded Ads (`t_lantern`) | **Christmas Sale Bundle** |
| 12 | `diya` | **Festive Flame** | Orange | `5` Rewarded Ads (`t_diya`) | **Christmas Sale Bundle** |
| 13 | `flag_in` | **India Coin** | Orange | `5` Rewarded Ads (`t_flag_in`) | — |
| 14 | `flag_ae` | **UAE Coin** | Green | `5` Rewarded Ads (`t_flag_ae`) | — |
| 15 | `flag_pk` | **Pakistan Coin** | Green | `5` Rewarded Ads (`t_flag_pk`) | — |
| 16 | `flag_sa` | **Saudi Coin** | Green | `5` Rewarded Ads (`t_flag_sa`) | — |
| 17 | `flag_bd` | **Bengal Coin** | Purple | `5` Rewarded Ads (`t_flag_bd`) | — |
| 18 | `flag_qa` | **Qatar Coin** | Purple | `5` Rewarded Ads (`t_flag_qa`) | — |

#### Complete Dice Catalog (`5` Items)

| # | Internal ID | Display Name | Header Color | Unlock Rule | Alternate Unlock Source |
| :---: | :--- | :--- | :---: | :--- | :--- |
| 1 | `white` | **Classic White** | Orange | **Free Starter** (Default Equipped) | Owned at install |
| 2 | `star` | **Golden Star** | Green | `5` Rewarded Ads (`d_star`) | — |
| 3 | `ruby` | **Crimson Gold** | Purple | `5` Rewarded Ads (`d_ruby`) | — |
| 4 | `citrus` | **Citrus Lime** | Orange | `5` Rewarded Ads (`d_citrus`) | — |
| 5 | `diwali` | **Christmas Dice** | Purple | `5` Rewarded Ads (`d_diwali`) | **Christmas Sale Bundle** |

---

### 3.3 Christmas Sale Special Bundle (`ModalId.DiwaliSpecial`)
- **Where Players Open It:** Bottom Nav **`EVENTS`** tab, Shop → **`Christmas Sale`** offer card, or Settings → **`Christmas Sale`**.
- **Visual Layout:** Crimson festive card with 9 animated twinkling fairy lights (red/green/gold/white), italic golden **`Christmas SALE`** title, 3-item showcase strip (`Holiday Lantern` + `Christmas Dice` + `Festive Flame`), two evergreen `Bonus` cards (`3 Days` No-Ads & `6000` Coins), golden **`GET`** CTA button with **`SPECIAL OFFER`** circular badge, and countdown/progress footer.
- **Exact Bundle Rewards (Granted Together):**
  1. **`lantern`** Pawn (`Holiday Lantern` / `Lamp Pawn`)
  2. **`diwali`** Dice (`Christmas Dice`, auto-equipped)
  3. **`diya`** Pawn (`Festive Flame` / `Dia Pawn`, auto-equipped)
  4. **`3 Days` (`72 Hours`) No-Ads** (stacks additively, immediately hides Banner)
  5. **`+6,000` Coins**
- **How the `GET` Button Works:**
  - **Android Release (`!IsIapEnabled && IsAdsEnabled`):** Calls `LudoVibeApp.WatchChristmasSaleProgress()` with Rewarded Ad placement **`"christmas_sale"`**.
    - Requires **`10` completed Rewarded Ads** (`ChristmasSaleRequiredAds = 10`, progress key **`"christmas_sale"`**).
    - The bottom status line updates live: `Watch Ads (X/10) • 24h : MMm : SSs`.
    - Ads 1–9 show toast `"Christmas Sale Progress: X/10 Ads"` and refresh the popup.
    - Ad 10 resets progress to `0`, grants all 5 rewards atomically with idempotency keys (`christmas_sale_<token>`, `christmas_sale_noads_<token>`, `christmas_sale_coins_<token>`), and opens **`CHRISTMAS SALE! — CHRISTMAS SET + 6,000`** Congrats modal (no interstitial on `COLLECT` because No-Ads is now active).
  - **IAP Mode (`IsIapEnabled == true`, Editor/Dev Sandbox):** Calls `Iap.PurchaseProductVerified("diwali_special")` and grants the exact same 5 rewards upon verified receipt.

---

### 3.4 Shop Screen (`ShopScreenView`)
- **Where Players Open It:** Bottom Nav **`SHOP`** tab (green `Free` pill + red `!` badge) or Top Bar Coin Pill **`+`** button.
- **Price-Label Rule (`ApplyGetButtonLabels`):** All baked currency labels are stripped at runtime; buttons show clean **`GET`**, **`CLAIM`**, or **`Watch (X/Y)`** labels depending on `IsIapEnabled` vs. `IsAdsEnabled`.

#### Section 1: Starter Pack *(100% Ad-Based `GET` in Android)*
- **Items:** `3 DAYS` No-Ads + `20,000` Coins (`SAVE 14%` badge).
- **Android Release / Dev Button:** `Watch (0/15)` → `WatchStarterPackProgress()` (**15 Rewarded Ads**, placement `shop_starter_pack`, progress key `starter_pack`).
- **IAP Mode (Editor):** `GET` → `BuyPack("Starter Pack", 20000, 3, "20K + 3D NO ADS")`.
- **Visibility:** `StarterPackBanner.SetActive(iapEnabled || adsEnabled)`.

#### Section 2: Remove Ads (`REMOVE ADS`)
Three golden sunburst cards granting additive UTC No-Ads hours:

| Card | Android Release CTA | Requirement | Reward | Ad Progress Key | Rewarded Placement |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **`16 HOURS`** | `Watch (0/5)` | **5 Rewarded Ads** | **`16 Hours`** No-Ads | `Data.NoAdsAdProgress` | `remove_ads_16h` |
| **`5 DAYS`** | `Watch (0/15)` *(or `GET` if IAP)* | **15 Rewarded Ads** *(or IAP)* | **`5 Days` (`120h`)** No-Ads | `noads_5d` *(shared with Renew No-Ads modal)* | `remove_ads_5d` |
| **`15 DAYS`** (`BEST VALUE`) | `Watch (0/30)` *(or `GET` if IAP)* | **30 Rewarded Ads** *(or IAP)* | **`15 Days` (`360h`)** No-Ads | `noads_15d` | `remove_ads_15d` |

> **No-Ads Stacking Rule (`GameStateManager.GrantNoAdsHours`):** If a player already has active No-Ads time remaining, any newly earned No-Ads hours are **added onto the existing expiry timestamp** (`NoAdsExpiryUtcTicks`), never overwritten. While `IsNoAdsActive == true`, Banners and Interstitials are completely disabled, while optional Rewarded Video buttons remain available.

#### Section 3: Free Coins (`FREE COINS`)
Three cards (`200`, `500`, `600` Coins) with red `!` badges and green **`▶ CLAIM`** strips:
- **Requirement:** **1 Rewarded Ad** (`shop_free_coins`).
- **Cooldown:** Shared **2-minute real UTC cooldown** (`LastFreeShopCoinsUtcTicks`). Tapping during cooldown displays `"Next Free Coins ready in Xm YYs!"`.
- **Post-Claim:** Opens `FREE REWARD` Congrats popup → triggers cooldown-capped Interstitial on `COLLECT`.

#### Section 4: Coin Packs (`COIN PACKS`)
Three packs with purple bonus bands showing extra coins:

| Card Label | Bonus Band | Total Coins Granted | Android Release CTA | Ads Required | Progress Key | Rewarded Placement |
| :--- | :--- | :---: | :--- | :---: | :--- | :--- |
| **`6K`** | `+3K Extra` | **`9,000` Coins** | `Watch (0/5)` *(or `GET` if IAP)* | **5 Rewarded Ads** | `coin_pack_6k` | `shop_pack_6k` |
| **`15K`** | `+7.5K Extra` | **`22,500` Coins** | `Watch (0/10)` *(or `GET` if IAP)* | **10 Rewarded Ads** | `coin_pack_15k` | `shop_pack_15k` |
| **`50K`** (`BEST VALUE`) | `+25K Extra` | **`75,000` Coins** | `Watch (0/20)` *(or `GET` if IAP)* | **20 Rewarded Ads** | `coin_pack_50k` | `shop_pack_50k` |

- Progress resets to `0` after each full pack payout (repeatable). Completing a pack opens `COIN PACK UNLOCKED` Congrats → triggers Interstitial on `COLLECT`.

#### Section 5: Special Offers (`SPECIAL OFFERS`)
- **`Christmas Sale` Banner:** Opens `ModalId.DiwaliSpecial` (visible when `LiveOpsEnabled && (IsAdsEnabled || IsIapEnabled)`).
- **`50,000 Coins` Chest Banner (`Save 54% Chest!`):** Opens `ModalId.CoinOffer` (`GET` → `WatchCoinChest50kProgress()` requiring **15 Rewarded Ads**, placement `shop_coin_chest_50k`, progress key `coin_chest_50k`, live footer `Watch Ads (X/15)` in Android Release/Dev; or `BuyPack("50,000 Coin Chest", 50000, 0)` when IAP is enabled). Visible whenever `IsAdsEnabled || IsIapEnabled`.

---

### 3.5 Lobby Meta Buttons & In-Game Rewards

#### 1. Daily Spin Wheel (`DAILY SPIN` — Top-Left Lobby Tile)
- **Modal:** `ModalId.DailySpin` (`ModalManager.OpenDailySpin`).
- **Cooldown:** Real **3-hour UTC cooldown** (`LastDailySpinUtcTicks`). Red `!` badge lights up on the Lobby tile whenever ready; timer shows exact `HH:MM:SS` remaining while cooling down.
- **Prize Wheel (`GameCatalog.SpinWheelPrizes` — 8 equal slices, `12.5%` each):**
  - `100`, `200`, `250`, `500`, `750`, `1,000`, `2,000`, `5,000` Coins (mean payout: **`1,225` Coins**).
- **Ads:** No rewarded video required to spin. Opening the popup and tapping `COLLECT` on `DAILY SPIN WIN!` trigger cooldown-capped Interstitials.

#### 2. Reward Rush (`GET COIN` — Top-Right Lobby Tile with `FREE` Pill)
- **Modal:** `ModalId.RewardRush` (`ModalManager.OpenRewardRush`).
- **Tiers (`GameCatalog.RewardRushTiers`):**
  - Tier 0 (`200` Coins): Pre-claimed in new saves (`RewardRushClaimed = [0]`).
  - Tier 1 (`1,200` Coins): Pre-unlocked (`RewardRushUnlocked = 1`); player can immediately tap **`CLAIM`**.
  - Tier 2 (`1,800` Coins): Locked until player taps **`▶ WATCH`** and completes a verified Rewarded Ad (`reward_rush`).
  - Tier 3 (`2,500` Coins): Locked until player completes another verified Rewarded Ad (`reward_rush`).
- **Post-Claim:** Each `CLAIM` opens `REWARD CLAIMED` Congrats → triggers Interstitial on `COLLECT`.

#### 3. Renew No-Ads Offer (`NO ADS OFFER` — Bottom-Right Lobby Tile with `50%` Pill)
- **Modal:** `ModalId.RenewNoAds` (`ModalManager.OpenRenewNoAds`).
- **CTA (`GET` button):**
  - In Android Release (`!IsIapEnabled`): Runs `WatchNoAds5DaysProgress()` (`remove_ads_5d`, sharing the `15`-ad `noads_5d` counter with the Shop `5 DAYS` card) to grant `5 Days` (`120h`) No-Ads.
  - When IAP is enabled: Runs `BuyPack("Renew No Ads", 0, 5, "5 DAYS")`.
- **Close Button (`X`):** Fires `TryShowModalExitInterstitial()`.

#### 4. Facebook Group (`FB GROUP` — Bottom-Left Lobby Tile)
- **Modal:** `ModalId.FacebookGroup` (`ModalManager.OpenFacebookGroup`).
- **CTA (`JOIN ON Facebook`):** Grants one-time **`+500` Coins**, sets `State.Data.FbClaimed = true`, and opens `WELCOME TO COMMUNITY` Congrats → triggers Interstitial on `COLLECT`. Subsequent taps show `"Already joined LUDORA Community!"`.

#### 5. Match Setup Low-Coin Bonus (`GET 500`)
- **Shown When:** Inside `ModalId.MatchSetup` only if `State.Data.Coins < cfg.EntryFee` and `IsAdsEnabled == true`.
- **CTA (`▶ GET 500`):** Plays 1 Rewarded Ad (`match_setup_500`) → grants **`+500` Coins** with a **15-minute UTC cooldown** (`LastMatchSetupBonusUtcTicks`) and refreshes Match Setup so the player can enter the match.
- **Note:** If a player has `< 100` coins (below the cheapest paid entry fee), Match Setup also automatically defaults to **Free Practice (`0` entry fee)** so players are never soft-locked.

#### 6. Gameplay Match Pot & Victory `2X REWARD`
- **Offline Paid Matches (`VsComputer`, `LocalMultiplayer`, `SnakeLadder`):**
  - Entry Fees: `100`, `250`, `500`, `1,000`, `2,500`, `5,000` Coins.
  - Winner Pot: `EntryFee × PlayerCount` (`200` up to `20,000` Coins), escrowed at match start via `MatchTransactionManager.BeginMatchEntry` (`entry_<matchId>`) and paid once on win via `SettleMatch` (`settle_<matchId>`).
  - **Free Practice** and **Online Friendly Rooms** always use `0` entry fee, `0` coin payout, and never modify `Wins` or `Matches`.
- **Victory Podium `2X REWARD` Button:**
  - Shown only on offline paid wins (`humanPrize > 0 && IsAdsEnabled`).
  - Plays **1 Rewarded Ad** (`victory_double`) → calls `Transactions.TryClaimDoubleReward(matchId)` (idempotency key `double_<matchId>`) to grant an extra **`+AwardedCoins`** (`1×` max per match), then hides the button.

---

## 4. Ad Management Policy, Placements & Cooldown Matrix

### 4.1 Active Ad SDK Configuration (`LudoraMonetizationConfig.asset`)
- **Primary Network:** Google AdMob (`play-services-ads:25.5.0` + Google UMP `4.0.0`).
- **Fallback Network:** Unity Ads (`4.22.0` mediation adapter + direct fallback if AdMob fails to fill or show).
- **Android Production IDs:**
  - AdMob App ID: `ca-app-pub-9661048212416719~9957609312`
  - Banner: `ca-app-pub-9661048212416719/9229659030` → Fallback `BP_Banner_Android`
  - Interstitial: `ca-app-pub-9661048212416719/1295328691` → Fallback `BP_Interstitial_Android`
  - Rewarded: `ca-app-pub-9661048212416719/2041434150` → Fallback `BP_Rewarded_Android`
  - Unity Ads Android Game ID: `800546376`
  - *(Reserved in asset, not yet called in runtime: Rewarded Interstitial `.../9919924170`, Native Advanced `.../8846515652`, App Open `.../9912185317`.)*
- **Dev Safety Guard:** When `Debug.isDebugBuild && UseTestAdsInDevelopmentBuilds`, the client strictly overrides to Google's official sample test IDs (`ca-app-pub-3940256099942544~3347511713`) and Unity `testMode = true`.

### 4.2 Exact Ad Format Rules
1. **Banner Ads:**
   - **Allowed Screens:** `Lobby`, `Inventory`, `Shop` ONLY.
   - **Hidden Automatically On:** `Ludo` gameplay, `SnakeLadder` gameplay, `ForceUpdateOverlay`, or whenever `State.IsNoAdsActive == true`.
   - **Dock Alignment:** Bottom Nav dock dynamically sits at `y = 80` above the live mobile banner, or `y = 16` flush at the bottom when no native banner is displayed.
2. **Interstitial Ads (`AdManager.TryShowInterstitial` via `AdPolicyEngine`):**
   - **Cooldown:** **`60` seconds in Release** (hard minimum `30s`) + **`45`-second Post-Rewarded Grace Window** (so watching a Rewarded Ad is never immediately followed by a forced Interstitial); **`0` seconds in Development** (`DisableInterstitialCooldownInDevelopment = true`).
   - **Fair Cooldown Consumption:** Cooldown starts **only** when `OnInterstitialShown` confirms the ad rendered (never consumed on load/show failure). Always suppressed when `IsNoAdsActive == true`, during active gameplay (`Playing`/`Paused`), during Force Update, or while another fullscreen ad is open.
   - **Watchdog:** 4-second safety timeout for Interstitials (and 10-second show-start watchdog for Rewarded Ads) prevents any transition stall if the native SDK fails to respond.
   - **Registered Placements (`AdPlacementRegistry`):**
     - `inter_post_match_exit`, `inter_post_match_rematch` (post-match breaks only, never mid-match restart)
     - `inter_mode_launch` (Lobby Mode Cards)
     - `inter_menu_nav` (`Lobby ↔ Inventory ↔ Shop`)
     - `inter_popup_open` (non-rewarded menu popups only; excludes `PrivacyLegal`, `LanguagePicker`, `ForceUpdate`, Pause/Settings, and rewarded offer popups)
     - `inter_reward_collect` (non-rewarded `COLLECT` popups like Daily Rewards / Daily Spin; never fires after Rewarded Ads)
     - Policy-disabled by default: `inter_renew_noads_close` (no punitive close ad) and `inter_cosmetic_equip` (no friction on equipping owned skins).
   - **Preload:** `AdManager.WarmupInterstitial()` runs automatically whenever entering `Ludo` or `SnakeLadder`.
3. **Rewarded Video Ads (`AdManager.ShowRewarded` → `RewardVerificationService`):**
   - Strictly opt-in; never grants coins/skins/No-Ads on skip, cancel, or failure, and never substitutes an Interstitial.
   - Binds `(requestNonce, placementId, network, verificationToken)` inside `RewardVerificationService` and records single-use transaction IDs in `CompletedTransactionIds` (bounded 96-entry deduplication ledger) to block duplicate callbacks and replays.
   - Passes `customData = <placementId>:<requestNonce>` to AdMob `ServerSideVerificationOptions` and Unity Ads `gamerSid` to prepare for v2 backend SSV.
   - All **14** registered Rewarded placements: `unlock_skin`, `christmas_sale`, `remove_ads_16h`, `remove_ads_5d`, `remove_ads_15d`, `shop_free_coins`, `shop_pack_6k`, `shop_pack_15k`, `shop_pack_50k`, `reward_rush`, `match_setup_500`, `victory_double`, `shop_starter_pack`, `shop_coin_chest_50k`.

---

## 5. Persistence & Cloud Save Merge Rules (`PlayerSaveData`)

All reward balances, unlock progress, and cooldown timestamps are stored locally in `PlayerPrefs` (`ludo_vibe_unity_save_v1`) and merged deterministically with Unity Cloud Save (`GameStateManager.MergeSaveData`):

| Field | Type | Merge Strategy (Local vs. Cloud) | Purpose |
| :--- | :--- | :--- | :--- |
| `Coins` | `int` | Newer `(SaveRevision, LastUpdatedUtcTicks)` | Player's virtual coin balance (starts at `5,000`) |
| `OwnedTokens` / `OwnedDice` | `List<string>` | **Set Union** | Unlocked cosmetics are never lost across devices |
| `AdProgress` | `List<AdProgressEntry>` | **Max per key** | Tracks `t_*`, `d_*`, `christmas_sale`, `noads_5d`, `noads_15d`, `coin_pack_*` |
| `NoAdsAdProgress` | `int` | **Max** | Tracks `0..5` ads for `16 HOURS` No-Ads |
| `NoAdsExpiryUtcTicks` | `long` | **Max** | Authoritative UTC expiry for active No-Ads pass |
| `DailyClaimed` | `List<int>` | **Set Union** | Claimed Daily Reward days (`1..7`) |
| `LastDailyRewardUtcTicks` | `long` | **Max** | Enforces 20-hour Daily Reward cooldown |
| `LastDailySpinUtcTicks` | `long` | **Max** | Enforces 3-hour Daily Spin cooldown |
| `LastFreeShopCoinsUtcTicks` | `long` | **Max** | Enforces 2-minute Shop Free Coins cooldown |
| `LastMatchSetupBonusUtcTicks` | `long` | **Max** | Enforces 15-minute Match Setup `+500` cooldown |
| `RewardRushUnlocked` / `RewardRushClaimed` | `int` / `List<int>` | **Max** / **Set Union** | Reward Rush unlocked & claimed tier indices |
| `FbClaimed` | `bool` | **Logical OR** | One-time Facebook Group `+500` claim flag |
| `CompletedTransactionIds` | `List<string>` | **Bounded Union (`96`)** | Prevents duplicate reward or IAP payouts |
| `MatchTransactions` | `List<MatchTransactionRecord>` | **Higher Status per `MatchId` (`24`)** | Match entry escrow, settlement & `2X` idempotency |

---

## 6. Resolved QA & Audit Fixes (`v1.0.5`, `versionCode 6`)

All 7 previously documented QA/audit items have been resolved and covered by automated regression tests (`372/372` passed):

1. **Christmas Sale Item Label Clipping — RESOLVED:** `ModalManager.OpenDiwaliSpecial` now enables `enableAutoSizing` (`13f..20f`) with safe padding so `Holiday Lantern`, `Christmas Dice`, and `Festive Flame` fit cleanly without clipping.
2. **Cosmetic Name Alignment — RESOLVED:** Unified `GameCatalog.Tokens` so `lantern` = **`Holiday Lantern`** and `diya` = **`Festive Flame`** consistently across Christmas Sale and Inventory.
3. **Reward Rush Ad-Chip Count & Real 12h UTC Reset — RESOLVED:** Tier 2 now requires exactly **2** verified Rewarded Ads and Tier 3 requires exactly **3** verified Rewarded Ads (matching visual play chips with live green/brown fill via `RewardRushCurrentTierAds`), and the 12-hour timer (`RewardRushWindowStartUtcTicks`) performs a real UTC cycle reset.
4. **Daily Rewards Recurring Week 2+ Cycle — RESOLVED:** `GameStateManager.TryAdvanceDailyCycleIfReady` resets `DailyClaimed` automatically 20 hours after Day 7 so players continue earning weekly streaks indefinitely.
5. **Facebook Group External Destination — RESOLVED:** `LobbyScreenView` hides the `FB GROUP` tile until a valid HTTPS `FacebookGroupUrl` is configured in `LudoraMonetizationConfig`, and `ModalManager.OpenFacebookGroup` opens the real URL via `Application.OpenURL` without granting unverified fake coins.
6. **Renew No-Ads Dynamic Duration Copy — RESOLVED:** `ModalManager.OpenRenewNoAds` renders the player's actual remaining No-Ads duration from `NoAdsEntitlementService` alongside live `Watch Ads (X/15)` progress.
7. **100% Ad-Based `GET` Across Shop & Offers — RESOLVED:** `Starter Pack` (`shop_starter_pack`, `15` ads) and `50,000 Coin Chest` (`shop_coin_chest_50k`, `15` ads) now operate end-to-end via verified Rewarded Ads in Android Release & Development builds while `IsIapEnabled` remains fail-closed (`false`).
