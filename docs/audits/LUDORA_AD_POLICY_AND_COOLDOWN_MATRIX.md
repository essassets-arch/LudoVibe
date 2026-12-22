# LUDORA — Centralized Ad Policy & Cooldown Matrix

**Audit Date:** `2026-12-22`  
**Scope:** Audit of current Banner, Interstitial, and Rewarded policy behavior (including the current `45s` Interstitial cooldown) and specification of the centralized `AdPolicyEngine`.

---

## 1. Evaluation of the Current `45`-Second Interstitial Cooldown & Trigger Surface

### 1.1 Observed Current Configuration (`LudoraMonetizationConfig.asset`)
- `InterstitialCooldownSeconds = 45` (enforced floor `Math.Max(30, configured)` in `AdMobMediatedAdService.cs:294`).
- `DisableInterstitialCooldownInDevelopment = true` (`0s` cooldown in Development APKs).
- **7 active Interstitial trigger points:** `GoScreen` (nav tab switch), `OpenSetup`, `OpenOnlineLobby`, `OpenModal`, `OpenCongrats` (`COLLECT`), `OpenRenewNoAds` (`X`), `OpenItemPreview` (`EQUIP NOW`), plus `LeaveActiveMatchToLobby` and post-match `RestartActiveMatch`.

### 1.2 AdMob Policy & UX Risk Assessment

| Trigger Point | Current Behavior | Google AdMob Policy / UX Assessment | Recommended Centralized Policy |
| :--- | :--- | :--- | :--- |
| **Post-Match Exit (`BACK TO LOBBY` / `LEAVE`)** | Fires on exit (`45s` cap) | **COMPLIANT & OPTIMAL** — natural gameplay break. | **ENABLED** (subject to central cooldown + No-Ads + grace window). |
| **Post-Match Rematch (`PLAY AGAIN` when `Ended`)** | Fires before new match starts (`45s` cap) | **COMPLIANT** — natural transition between matches; zero gameplay interruption. | **ENABLED** (strictly never on mid-match Pause → Restart). |
| **Lobby Mode Launch (`Vs Computer`, `Local`, `Snake`, `Online`)** | Fires before Match Setup / Online Overlay | **ACCEPTABLE IF CAPPED** — major mode-selection break. | **ENABLED** (governed by central cooldown). |
| **Bottom Nav Switch (`Lobby ↔ Inventory ↔ Shop`)** | Fires on every screen change (`45s` cap) | **MODERATE RISK AT `45s`** — frequent tab switching can feel aggressive; acceptable at `60s–90s` cap. | **ENABLED** with recommended **`60s`–`90s`** Release cooldown (or configurable via `LudoraMonetizationConfig`). |
| **Opening Popups (`OpenModal`)** | Fires on opening Daily Spin, Daily Rewards, Reward Rush, Christmas Sale, FB, Profile, Settings | **HIGH FRICTION ON REWARDED MODALS** — player taps `GET COIN` / `Christmas Sale` intending to watch a Rewarded Ad and gets hit with an Interstitial first! | **ALLOW ONLY FOR NON-REWARDED MODALS** (e.g., `DailyRewards`, `DailySpin`, `FacebookGroup`) OR disable on `RewardRush`, `DiwaliSpecial`, `RenewNoAds`, `CoinOffer`, `Settings`, `Profile`. |
| **Reward `COLLECT` (`OpenCongrats`)** | Fires on `COLLECT` even after Rewarded Video (`FreeCoins`, `CoinPacks`, `RewardRush`, `UnlockSkin`) | **SEVERE UX & POLICY VIOLATION (`AUD-005`)** — hits player with an Interstitial immediately after watching a 30s Rewarded Video! | **DISABLE AFTER REWARDED VIDEOS**; enforce mandatory **`45s–60s` Post-Rewarded Grace Window** across ALL interstitial placements! Keep enabled ONLY on free grants (`DailyRewards` D1–D6, `DailySpin`, `FB Group`). |
| **Closing `RenewNoAds` (`X`)** | Fires when dismissing modal | **POLICY RISK (AdMob "Interstitial on Close/Exit")** — users tapping `X` expect dismissal, not a forced ad. | **DISABLE BY DEFAULT** (`Enabled = false` in registry). |
| **Equipping Owned Skin (`ItemPreview` → `EQUIP NOW`)** | Fires on equip | **POOR UX / MICRO-ACTION INTERRUPTION** — equipping owned cosmetics is a fast utility action. | **DISABLE BY DEFAULT** (`Enabled = false` in registry). |

### 1.3 Cooldown Recommendation (`45s` vs. `60s`–`90s`)
- **`45s` Release Cooldown Verdict:** Technically permitted by AdMob SDK, **but risky** when combined with menu/modal triggers — can drive early uninstalls and accidental-click invalid traffic flags.
- **Recommended Production Setting (for Phase C approval):**
  - **Central Release Interstitial Cooldown:** **`60s`** (or **`90s`** for safer retention; keep **`45s`** only if owner explicitly prefers maximum fill frequency, with hard code floor `>= 30s`).
  - **Post-Rewarded Interstitial Grace Window:** **`45s`** after any completed Rewarded Video Ad (prevents double-fullscreen ad fatigue).
  - **Development APK Cooldown:** Keep `0s` when `DisableInterstitialCooldownInDevelopment = true` so QA can verify test interstitials without waiting, while verifying Release cooldown via unit tests.

---

## 2. Centralized `AdPolicyEngine` Decision Matrix

Every ad request passes through ONE pure policy function (`AdPolicyEngine`) evaluating all 10 mandatory dimensions in strict fail-closed order:

| Check Order | Policy Dimension | Banner (`menu_bottom_banner`) | Interstitial (`inter_*`) | Rewarded (`unlock_skin`, `shop_*`, etc.) |
| :---: | :--- | :--- | :--- | :--- |
| 1 | **Force Update Overlay Active** | Block (`ForceUpdateActive`) | Block (`ForceUpdateActive`) | Block (`ForceUpdateActive`) |
| 2 | **Global Ad Enablement (`EnableAdsInRelease` / Dev test flag)** | Block (`AdsDisabledByConfig`) | Block (`AdsDisabledByConfig`) | Block (`AdsDisabledByConfig`) |
| 3 | **Consent & Privacy (`CanRequestAds`)** | Block (`ConsentNotGranted`) | Block (`ConsentNotGranted`) | Block (`ConsentNotGranted`) |
| 4 | **Placement Registry (`Enabled`)** | Block (`PlacementDisabled`) | Block (`PlacementDisabled`) | Block (`PlacementDisabled`) |
| 5 | **Player No-Ads Entitlement (`NoAdsEntitlementService.IsActive`)** | **Block (`NoAdsActive`)** | **Block (`NoAdsActive`)** | **ALLOWED** (opt-in player choice) |
| 6 | **Gameplay State (`ScreenId` & `GameRunState`)** | Allow ONLY on `Lobby`, `Inventory`, `Shop` (`Title` state) | Block whenever `Ludo` / `SnakeLadder` active & `RunState == Playing` or `Paused` | Allow on eligible screen/modal (`Victory` allowed when `RunState == Ended`) |
| 7 | **Fullscreen Concurrency Guard** | Hide (`View.GONE`) while fullscreen ad showing | Block if another Interstitial or Rewarded ad is currently showing | Block if another Rewarded or Interstitial ad is currently showing |
| 8 | **Central Interstitial Cooldown & Post-Rewarded Grace** | N/A | Block if `now - lastInterstitialShown < cooldown` OR `now - lastRewardedCompleted < postRewardedGrace` | N/A (checks placement-specific UTC reward cooldown instead, e.g., `2m` Free Coins / `15m` Setup Bonus) |
| 9 | **LiveOps Kill-Switch (`LiveOpsEnabled`)** | N/A | N/A | Block for LiveOps placements (`christmas_sale`, `reward_rush`) when `LiveOpsEnabled == false` |
| 10 | **Network & Fill Availability** | Request/show primary or fallback | Show if ready; if unready, warmup & return immediately (do NOT consume cooldown!) | Fail closed with user-friendly message if neither AdMob nor Unity Ads has a ready fill (NEVER substitute an Interstitial!) |

---

## 3. Non-Negotiable Policy Invariants (Enforced by Automated Tests)

1. **Zero Gameplay Interruptions:** Banners and Interstitials NEVER appear while `ActiveScreen` is `Ludo` or `SnakeLadder` and `RunState` is `Playing` or `Paused`.
2. **Zero Cooldown Consumption on Failure:** `lastInterstitialShownUtc` updates **strictly** inside `OnInterstitialShown` (never on `OnInterstitialFailed` or `not_ready`).
3. **Zero Interstitial Substitution for Rewarded:** Rewarded placements NEVER fall back to Interstitial ads.
4. **Zero Duplicate Banners:** Only ONE banner view (either AdMob OR Unity Ads fallback) may ever be visible at once, and bottom navigation dock positioning (`y = 80` with live native banner vs `y = 16` without) updates cleanly on banner/No-Ads changes.
5. **Single Frequency Governor:** No individual screen or modal keeps its own interstitial timer — all interstitial frequency enforcement lives exclusively in `AdPolicyEngine`.
