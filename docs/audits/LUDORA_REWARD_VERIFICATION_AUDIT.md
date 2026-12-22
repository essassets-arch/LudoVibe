# LUDORA — Reward Verification & All-Systems Security Audit

**Audit Date:** `2026-12-22`  
**Scope:** Complete security audit of LUDORA's reward verification chain and all 17 player reward systems.

---

## 1. Honest Security Assessment of Current Verification Chain

### 1.1 Current Mechanism (What Actually Happens Today)
1. Player taps a rewarded button → C# calls `Ads.ShowRewardedVerified(placement, callback)`.
2. Native bridge (`LudoraAdsBridge.java.txt:606` / `650`, `LudoraIosAdsBridge.mm:289`) generates a **local random UUID** (`UUID.randomUUID()`).
3. On AdMob `onUserEarnedReward` (followed by `onAdDismissedFullScreenContent`) or Unity Ads `UnityAdsShowCompletionState.COMPLETED`, the bridge sends `OnRewardedResult` with `completed=true, token=<localUuid>` to `AdMobMediatedAdService`.
4. C# checks `res.Completed && !string.IsNullOrEmpty(res.VerificationToken)` and records `<prefix>_<token>` inside `PlayerSaveData.CompletedTransactionIds` (bounded 96-entry list in local `PlayerPrefs` + UGS Cloud Save).

### 1.2 Security Guarantee Matrix (Honest Gap Analysis)

| Security Control | Current Status | Evidence | Risk / Honest Limitation |
| :--- | :---: | :--- | :--- |
| **Blocks failed / skipped / canceled ad callbacks** | **ENFORCED** | `LudoraAdsBridge.java.txt:612-616, 661-664` (`sRewardEarnedForCurrentShow`, `COMPLETED` check) | Solid against normal user skips/closes. |
| **Blocks duplicate Unity callback invocations** | **ENFORCED** | `bool handled = false;` guard + `_pendingRewardCallback = null;` + `RecordTransactionId` | Solid against accidental double-callback bugs in C#/JNI. |
| **Placement-bound request nonce validation** | **MISSING** | Native `OnRewardedResult` includes `placement`, but `AdMobMediatedAdService.OnRewardedResult` ignores `p.placement`! | A stale/out-of-order callback from placement A could theoretically settle pending callback B if a timeout occurred. |
| **AdMob Server-Side Verification (SSV)** | **NOT CONFIGURED** | `0` occurrences of `ServerSideVerificationOptions` in `LudoraAdsBridge.java.txt` or `LudoraIosAdsBridge.mm` | No server-signed callback from Google AdMob verifies the impression off-device. |
| **Unity Ads Server-to-Server (S2S) Verification** | **NOT CONFIGURED** | `new UnityAdsShowOptions()` passed empty; no `gamerSid` / HMAC callback server | No server-signed callback from Unity Ads verifies completion off-device. |
| **Server-Authoritative Wallet / Rooted-Device Protection** | **NOT AVAILABLE (Client-Authoritative Economy)** | Coins, skins, and No-Ads expiry live in local `PlayerPrefs` + UGS Cloud Save | **Reduced Security Guarantee (Explicitly Documented):** Because LUDORA v1 uses an **offline virtual coin economy** (zero real-money cashout, zero online coin wagering — Online Rooms are strictly zero-economy friendly), a rooted/Frida attacker can edit local `PlayerPrefs`. Client-side verification protects against bugs, skips, and callback replays, **not** rooted local memory/storage tampering. |
| **96-Entry Idempotency Ledger Eviction** | **PARTIAL** | `GameStateManager.cs:14` (`MaxTransactionIds = 96`) | After 96 transactions, oldest tx IDs evict. Safe for single-session callbacks, but long-lived receipts (e.g., future IAP or SSV nonces) should use a dedicated persistent receipt hash or server ledger. |

### 1.3 Concrete Verification Improvements for Phase B (Without Inventing Fake Backends)
1. **Central `RewardVerificationService`:**
   - Issues a cryptographically random `requestNonce` per ad request and stores `(requestNonce, expectedPlacementId, issuedUtc)` as the single active pending ticket.
   - Verifies on callback: (a) `completed == true`, (b) `returnedPlacement == expectedPlacementId`, (c) `returnedNonce == requestNonce`, (d) non-empty `providerToken`, (e) `providerStatus != Unavailable`, and (f) single-use `RecordTransactionId("rew_" + placement + "_" + requestNonce + "_" + providerToken)`.
   - Never substitutes an Interstitial for a Rewarded Ad.
   - Records `reward_verified` + `reward_granted` (or `reward_rejected` with exact failure reason) to `MonetizationAnalytics`.
2. **SSV-Ready Native Passthrough:**
   - Pass `requestNonce` and anonymous `ugsPlayerId` into `ServerSideVerificationOptions` (AdMob) and `UnityAdsShowOptions.set("gamerSid", ...)` (Unity Ads) so that if LUDORA adds a server-authoritative wallet backend in v2, server-side SSV/S2S hooks are already wired on the client with zero breaking protocol changes.
3. **Explicit Reduced-Security Documentation:**
   - Document clearly in code comments and `LUDORA_AD_REMAINING_BLOCKERS.md` that v1 virtual coin rewards are **client-verified (SDK-completion + nonce + idempotency ledger)** and require a backend Cloud Code / wallet service before any real-money or ranked wager economy is ever enabled.

---

## 2. Complete Audit of All 17 Reward Systems

| # | Reward System | File & Method | Protected State Mutated | Exact Current Reward | Observed Defects / Risks |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 1 | **Daily Rewards (Days 1–7)** | `ModalManager.cs:625` (`OpenDailyRewards`, `ClaimDaily`), `GameStateManager.cs:492-531` | `Coins`, `DailyClaimed`, `LastDailyRewardUtcTicks`, `NoAdsExpiryUtcTicks`, `OwnedTokens`, `EquippedToken` | D1:`500`, D2:`700`, D3:`1000`, D4:`1200`, D5:`1500`, D6:`2000`, D7:`3000` + `72h` No-Ads + `balloon` | **Defect (`AUD-010 #4`):** Stops permanently after Day 7 (no recurring Week 2 cycle). `GrantCoins` uses `null` idempotency key (protected only by `DailyClaimed.Contains(day)`). |
| 2 | **Pawn Unlocks (`16` skins)** | `InventoryScreenView.cs:145`, `ModalManager.cs:990-1085` | `AdProgress["t_<id>"]`, `OwnedTokens`, `EquippedToken`, `CompletedTransactionIds` | Unlock + equip chosen pawn after `5` ads | **Defect (`AUD-005`):** Fires Interstitial on `COLLECT` immediately after 5th rewarded video. |
| 3 | **Dice Unlocks (`4` dice)** | `InventoryScreenView.cs:171`, `ModalManager.cs:990-1085` | `AdProgress["d_<id>"]`, `OwnedDice`, `EquippedDice`, `CompletedTransactionIds` | Unlock + equip chosen die after `5` ads | Same post-rewarded Interstitial collision (`AUD-005`). |
| 4 | **Christmas Sale Bundle** | `ModalManager.cs:666-760`, `LudoVibeApp.cs:1620-1675` | `AdProgress["christmas_sale"]`, `OwnedTokens` (`lantern`,`diya`), `OwnedDice` (`diwali`), `EquippedToken`, `EquippedDice`, `NoAdsExpiryUtcTicks`, `Coins` | `3` cosmetics + `72h` No-Ads + `6,000` Coins (`10` ads) | **Defects (`AUD-010 #1, #2`):** Clipped item labels (`Holiday Lan` etc.) and name mismatch with Inventory (`Lamp Pawn`/`Dia Pawn`). |
| 5 | **16-Hour No-Ads** | `ShopScreenView.cs:77`, `LudoVibeApp.cs:1547-1584` | `NoAdsAdProgress`, `NoAdsExpiryUtcTicks`, `CompletedTransactionIds` | `16h` No-Ads (`5` ads) | Uses legacy `Data.NoAdsAdProgress` field instead of `AdProgress` (keep backward-compatible migration!). |
| 6 | **5-Day No-Ads** | `ShopScreenView.cs:78-82`, `LudoVibeApp.cs:1592-1618` | `AdProgress["noads_5d"]`, `NoAdsExpiryUtcTicks`, `CompletedTransactionIds` | `120h` (`5d`) No-Ads (`15` ads) | Clean; shares `noads_5d` counter with `RenewNoAds`. |
| 7 | **15-Day No-Ads** | `ShopScreenView.cs:83-87`, `LudoVibeApp.cs:1595-1618` | `AdProgress["noads_15d"]`, `NoAdsExpiryUtcTicks`, `CompletedTransactionIds` | `360h` (`15d`) No-Ads (`30` ads) | Clean. |
| 8 | **Shop Free Coins (`200/500/600`)** | `ShopScreenView.cs:89-91`, `LudoVibeApp.cs:1462-1491` | `Coins`, `LastFreeShopCoinsUtcTicks`, `CompletedTransactionIds` | `+200`, `+500`, or `+600` Coins (`1` ad, `2m` UTC cooldown) | **Defect (`AUD-005`):** Fires Interstitial on `COLLECT` after rewarded ad. |
| 9 | **6K Coin Pack (`+3K Extra`)** | `ShopScreenView.cs:93-97`, `LudoVibeApp.cs:1503-1545` | `AdProgress["coin_pack_6k"]`, `Coins`, `CompletedTransactionIds` | `+9,000` Coins (`5` ads) | Same post-rewarded Interstitial collision (`AUD-005`). |
| 10 | **15K Coin Pack (`+7.5K Extra`)** | `ShopScreenView.cs:98-102`, `LudoVibeApp.cs:1506-1545` | `AdProgress["coin_pack_15k"]`, `Coins`, `CompletedTransactionIds` | `+22,500` Coins (`10` ads) | Same post-rewarded Interstitial collision (`AUD-005`). |
| 11 | **50K Coin Pack (`+25K Extra`)** | `ShopScreenView.cs:103-107`, `LudoVibeApp.cs:1509-1545` | `AdProgress["coin_pack_50k"]`, `Coins`, `CompletedTransactionIds` | `+75,000` Coins (`20` ads) | Same post-rewarded Interstitial collision (`AUD-005`). |
| 12 | **Daily Spin Wheel** | `ModalManager.cs:909-988` | `Coins`, `LastDailySpinUtcTicks` | Uniform random slice: `100`..`5,000` Coins (`3h` UTC cooldown) | Clean; coroutine safely canceled on `ModalManager.Close` (`ModalClose_CancelsDailySpinCoroutineWithoutLeakingCoins` tested). |
| 13 | **Reward Rush (`GET COIN`)** | `ModalManager.cs:465-623` | `RewardRushUnlocked`, `RewardRushClaimed`, `Coins`, `CompletedTransactionIds` | Tier 0:`200` (pre-claimed), Tier 1:`1,200`, Tier 2:`1,800`, Tier 3:`2,500` | **Defect (`AUD-010 #3`):** UI displays `2` & `3` ad chips for Tiers 2–3, yet code unlocks each tier in `1` ad; `12h` timer is cosmetic only and never resets claimed tiers. |
| 14 | **Renew No-Ads (`NO ADS OFFER`)** | `ModalManager.cs:762-835` | Shares `AdProgress["noads_5d"]`, `NoAdsExpiryUtcTicks` | `5 Days` (`120h`) No-Ads (`15` ads) | **Defect (`AUD-010 #6`):** Static `"1 DAY LEFT!"` copy; button shows plain `"GET"` without `(X/15)` progress indicator. |
| 15 | **Facebook Community (`FB GROUP`)** | `ModalManager.cs:837-882` | `FbClaimed`, `Coins` | One-time `+500` Coins | **Defect (`AUD-010 #5` / `BLK-P0-02`):** Does not open an external Facebook URL before granting coins. |
| 16 | **Match Setup Low-Coin `+500`** | `ModalManager.cs:435-451`, `LudoVibeApp.cs:1418-1460` | `Coins`, `LastMatchSetupBonusUtcTicks`, `CompletedTransactionIds` | `+500` Coins (`1` ad, `15m` UTC cooldown) | Well-protected (`TryConsumeMatchSetupBonus`). |
| 17 | **Victory `2X REWARD`** | `ModalManager.cs:1758-1812`, `EconomyAndServices.cs:436-451` | `MatchTransactions[].DoubleRewardTransactionId`, `Coins`, `CompletedTransactionIds` | `+100%` extra match pot (`1` ad, `1×` per won `MatchId`) | Well-protected (`TryClaimDoubleReward`). |
| *(+2)* | **Starter Pack & 50K Chest** *(Currently IAP-Only)* | `ShopScreenView.cs:76, 109`, `ModalManager.cs:885-907` | Hidden in Release (`!IsIapEnabled`) | `20K + 3D No-Ads` / `50,000` Coins | **Proposed Phase B (`AUD-004`):** Wire both `GET` buttons to verified Rewarded Ads (`shop_starter_pack`, `shop_coin_chest_50k`) when `!IsIapEnabled` so every `GET` works ad-based! |
