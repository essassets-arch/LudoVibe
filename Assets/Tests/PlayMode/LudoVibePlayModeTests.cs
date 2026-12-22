using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LudoVibe.Tests
{
    public sealed class LudoVibePlayModeTests
    {
        private const string SaveKey = "ludo_vibe_unity_save_v1";
        private const string RecoveryKey = "ludo_vibe_active_match_recovery_v1";
        private const string ConsentKey = PrivacyConsentManager.PrefsKey;
        private const string LanguageKey = "ludora_language_code_v1";

        private LudoVibeApp _app;
        private bool _hadPriorSave;
        private string _priorSaveJson;
        private bool _hadPriorRecovery;
        private string _priorRecoveryJson;
        private bool _hadPriorConsent;
        private string _priorConsentJson;
        private bool _hadPriorLang;
        private string _priorLangCode;

        [UnitySetUp]
        public IEnumerator LoadMainScene()
        {
            // Preserve any existing developer PlayerPrefs save so tests never overwrite real player data
            _hadPriorSave = PlayerPrefs.HasKey(SaveKey);
            _priorSaveJson = _hadPriorSave ? PlayerPrefs.GetString(SaveKey) : string.Empty;
            _hadPriorRecovery = PlayerPrefs.HasKey(RecoveryKey);
            _priorRecoveryJson = _hadPriorRecovery ? PlayerPrefs.GetString(RecoveryKey) : string.Empty;
            _hadPriorConsent = PlayerPrefs.HasKey(ConsentKey);
            _priorConsentJson = _hadPriorConsent ? PlayerPrefs.GetString(ConsentKey) : string.Empty;
            _hadPriorLang = PlayerPrefs.HasKey(LanguageKey);
            _priorLangCode = _hadPriorLang ? PlayerPrefs.GetString(LanguageKey) : string.Empty;

            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.DeleteKey(RecoveryKey);
            PlayerPrefs.DeleteKey(ConsentKey);
            PlayerPrefs.DeleteKey(LanguageKey);
            PlayerPrefs.Save();
            LocalizationManager.SetLanguage("en", persistPrefs: false, notify: false);

            // Never contact UGS from tests: no Cloud Save load/merge/sync, no Remote Config refresh
            LudoVibeApp.SuppressLiveServicesForTests = true;
            LudoVibeApp.PersistenceFrozenForTests = false;

            Time.timeScale = 1f;
            var op = SceneManager.LoadSceneAsync("Assets/Scenes/Main.unity", LoadSceneMode.Single);
            while (!op.isDone) yield return null;
            yield return null;

            _app = LudoVibeApp.Instance;
            Assert.IsNotNull(_app, "LudoVibeApp.Instance must exist in Main.unity");
            ResetAppSandboxState();
        }

        private void ResetAppSandboxState()
        {
            _app.State.SetLiveOpsEnabled(true);
            _app.State.Data.Coins = 5000;
            _app.State.Data.Wins = 0;
            _app.State.Data.Matches = 0;
            _app.State.Data.NoAdsDays = 0;
            _app.State.Data.NoAdsExpiryUtcTicks = 0;
            _app.State.Data.NoAdsAdProgress = 0;
            _app.State.Data.AdProgress.Clear();
            _app.State.Data.OwnedTokens = new List<string> { "pin", "pawn" };
            _app.State.Data.OwnedDice = new List<string> { "white" };
            _app.State.Data.EquippedToken = "pin";
            _app.State.Data.EquippedDice = "white";
            _app.State.Data.LanguageCode = "en";
            _app.State.Data.MusicStyleIndex = 0;
            LocalizationManager.SetLanguage("en", persistPrefs: false, notify: false);
            SfxManager.Instance?.SetMusicStyle(MusicStyle.RoyalFiesta, immediate: true);
            _app.State.Data.LastDailySpinUtcTicks = 0;
            _app.State.Data.LastDailyRewardUtcTicks = 0;
            _app.State.Data.LastFreeShopCoinsUtcTicks = 0;
            _app.State.Data.LastMatchSetupBonusUtcTicks = 0;
            _app.State.Data.MatchTransactions.Clear();
            _app.State.Data.CompletedTransactionIds.Clear();
            _app.Recovery.Clear();
            _app.State.Save();
            _app.Modals.Close(true);
            _app.ShowScreenImmediate(ScreenId.Lobby);
            _app.RefreshAllViews();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Time.timeScale = 1f;
            if (_app != null)
            {
                _app.LudoView.StopMatch();
                _app.SnakeView.StopMatch();
                _app.Modals.Close(true);
                _app.Recovery.Clear();
            }

            // Restore developer's original PlayerPrefs cleanly
            if (_hadPriorSave) PlayerPrefs.SetString(SaveKey, _priorSaveJson);
            else PlayerPrefs.DeleteKey(SaveKey);

            if (_hadPriorRecovery) PlayerPrefs.SetString(RecoveryKey, _priorRecoveryJson);
            else PlayerPrefs.DeleteKey(RecoveryKey);

            if (_hadPriorConsent) PlayerPrefs.SetString(ConsentKey, _priorConsentJson);
            else PlayerPrefs.DeleteKey(ConsentKey);

            if (_hadPriorLang) PlayerPrefs.SetString(LanguageKey, _priorLangCode);
            else PlayerPrefs.DeleteKey(LanguageKey);
            LocalizationManager.SetLanguage(_hadPriorLang ? _priorLangCode : "en", persistPrefs: false, notify: false);

            PlayerPrefs.Save();
            // Keep the restored PlayerPrefs safe: exiting Play Mode after the last test fires OnApplicationQuit,
            // which would otherwise save the in-memory test state over the developer's restored data.
            LudoVibeApp.PersistenceFrozenForTests = true;
            // Stays true until Play Mode exits; LudoVibeApp.ResetStatics clears both flags on the next Play session.
            LudoVibeApp.SuppressLiveServicesForTests = true;
            yield return null;
        }

        [UnityTest]
        public IEnumerator BakedUi_PreservesAllSerializedScreensAndDisablesDiceJuice()
        {
            Assert.IsTrue(_app.HasBakedUi, "Main.unity baked UI must stay intact!");
            var ludoDiceJuice = _app.LudoView.transform.Find("BottomAvatarsRow/DiceButton")?.GetComponent<UiButtonJuice>();
            var snakeDiceJuice = _app.SnakeView.transform.Find("BottomAvatarsRow/SnakeDiceButton")?.GetComponent<UiButtonJuice>();
            if (ludoDiceJuice != null) Assert.IsFalse(ludoDiceJuice.enabled, "UiButtonJuice must be disabled on Ludo dice button");
            if (snakeDiceJuice != null) Assert.IsFalse(snakeDiceJuice.enabled, "UiButtonJuice must be disabled on Snake dice button");
            yield return null;
        }

        [UnityTest]
        public IEnumerator CrossFade_BlocksInputDuringTransitionSoEntryFeeIsNeverLost()
        {
            int startCoins = _app.State.Data.Coins;
            var cfg = new MatchSetupConfig { Mode = GameMode.VsComputer, PlayerCount = 2, HumanColor = PlayerColor.Red, FeeIndex = 2 }; // 500 fee
            _app.StartConfiguredMatch(cfg);

            Assert.IsTrue(_app.Transitions.IsTransitioning, "CrossFade should be active immediately");
            var fadeImg = _app.Transitions.transform.Find("FadeVeil")?.GetComponent<Image>();
            Assert.IsNotNull(fadeImg);
            Assert.IsTrue(fadeImg.raycastTarget, "FadeVeil MUST block clicks during transition!");

            _app.GoScreen(ScreenId.Shop);

            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen);
            Assert.IsTrue(_app.LudoView.Engine.IsActive);
            Assert.AreEqual(startCoins - 500, _app.State.Data.Coins);
            Assert.IsFalse(fadeImg.raycastTarget, "FadeVeil should release raycastTarget after fade completes");
        }

        [UnityTest]
        public IEnumerator RestartActiveMatch_ChargesEntryFeeAgainAndPreventsFreePotExploit()
        {
            _app.State.Data.Coins = 1000;
            var cfg = new MatchSetupConfig { Mode = GameMode.VsComputer, PlayerCount = 2, HumanColor = PlayerColor.Red, FeeIndex = 2 }; // 500 fee
            _app.StartConfiguredMatch(cfg);

            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }
            Assert.AreEqual(500, _app.State.Data.Coins);
            string firstMatchId = _app.LudoView.Engine.MatchId;

            _app.RestartActiveMatch();
            yield return null;
            Assert.AreEqual(0, _app.State.Data.Coins);
            Assert.AreNotEqual(firstMatchId, _app.LudoView.Engine.MatchId);

            _app.RestartActiveMatch();
            waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen);
            Assert.AreEqual(0, _app.State.Data.Coins);
        }

        [UnityTest]
        public IEnumerator OnMatchFinished_IsIdempotentAgainstDuplicateSettlement()
        {
            _app.State.Data.Coins = 1000;
            var cfg = new MatchSetupConfig { Mode = GameMode.VsComputer, PlayerCount = 2, HumanColor = PlayerColor.Red, FeeIndex = 2 }; // 500 fee -> 1000 pot
            _app.StartConfiguredMatch(cfg);
            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }

            var ludo = _app.LudoView;
            ludo.Engine.Players[0].Tokens = new[] { 56, 56, 56, 56 };
            var ranks = ludo.Engine.BuildFinalRankings(ludo.Engine.Players[0]);
            string mid = ludo.Engine.MatchId;

            _app.OnMatchFinished(mid, GameMode.VsComputer, ranks);
            Assert.AreEqual(1500, _app.State.Data.Coins);

            // Duplicate call MUST NOT pay out a second time!
            _app.OnMatchFinished(mid, GameMode.VsComputer, ranks);
            Assert.AreEqual(1500, _app.State.Data.Coins);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SnakeQuickSkinBar_DoesNotUnlockLockedSkinsForFree()
        {
            _app.QuickStartSnake(2);
            yield return null;

            Assert.IsFalse(_app.State.OwnsToken("balloon"));
            var balloonBtn = _app.SnakeView.transform.Find("QuickSkinBar/QuickSkin_balloon")?.GetComponent<Button>();
            Assert.IsNotNull(balloonBtn);
            balloonBtn.onClick.Invoke();
            yield return null;

            Assert.IsFalse(_app.State.OwnsToken("balloon"));
            Assert.AreEqual(ModalId.ItemPreview, _app.Modals.ActiveModal);
            Assert.AreEqual("pin", _app.State.Data.EquippedToken);

            _app.Modals.Close(true);
            var pawnBtn = _app.SnakeView.transform.Find("QuickSkinBar/QuickSkin_pawn")?.GetComponent<Button>();
            pawnBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual("pawn", _app.State.Data.EquippedToken);
        }

        [UnityTest]
        public IEnumerator PauseAndResume_LocksBoardInputsAndRestoresTimeScale()
        {
            _app.QuickStartLudo(2, GameMode.VsComputer);
            yield return null;
            Assert.IsTrue(_app.LudoView.CanAcceptRollInput);

            _app.OpenPauseSettings();
            yield return null;
            Assert.AreEqual(GameRunState.Paused, _app.RunState);
            Assert.AreEqual(0f, Time.timeScale, 0.001f);
            Assert.IsFalse(_app.LudoView.CanAcceptRollInput, "Roll input must be locked while paused");

            _app.Modals.Close(true);
            yield return null;
            Assert.AreEqual(GameRunState.Playing, _app.RunState);
            Assert.AreEqual(1f, Time.timeScale, 0.001f);
            Assert.IsTrue(_app.LudoView.CanAcceptRollInput);
        }

        [UnityTest]
        public IEnumerator ModalClose_CancelsDailySpinCoroutineWithoutLeakingCoins()
        {
            int beforeCoins = _app.State.Data.Coins;
            _app.OpenModal(ModalId.DailySpin);
            yield return null;

            var spinBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_DailySpin/SpinGoBtn")?.GetComponent<Button>();
            Assert.IsNotNull(spinBtn);
            spinBtn.onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.15f);

            _app.Modals.Close(true);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            Assert.AreEqual(beforeCoins, _app.State.Data.Coins);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LudoEmojiBubbles_CleanedUpCompletelyOnStopMatch()
        {
            _app.QuickStartLudo(4, GameMode.VsComputer);
            yield return null;

            _app.LudoView.SendHumanEmoji(0);
            _app.LudoView.SendHumanEmoji(1);
            yield return null;

            _app.LudoView.StopMatch();
            yield return null;

            var seatRed = _app.LudoView.transform.Find("BottomAvatarsRow/Seat_Red");
            Assert.IsNotNull(seatRed);
            Assert.IsNull(seatRed.Find("EmojiBubble"), "StopMatch must destroy all active EmojiBubble objects!");
        }

        [UnityTest]
        public IEnumerator RapidDoubleDiceRoll_OnlyStartsOneTurnAndNeverCorruptsPhase()
        {
            _app.QuickStartLudo(2, GameMode.VsComputer);
            _app.LudoView.Engine.Players[0].Tokens[0] = 5;
            yield return null;

            int beforeVer = _app.LudoView.Engine.StateVersion;
            _app.LudoView.TriggerHumanRoll(3);
            _app.LudoView.TriggerHumanRoll(6);
            _app.LudoView.TriggerHumanRoll(4);

            Assert.AreEqual(3, _app.LudoView.Engine.DiceValue, "Second/third rapid taps must not overwrite first roll");
            Assert.Greater(_app.LudoView.Engine.StateVersion, beforeVer);
            yield return null;
        }

        // ==================== PHASE 7.1 NEW REGRESSION TESTS ====================

        [UnityTest]
        public IEnumerator LudoAnimationInterruption_MidHop_ReconstructsExactVisualPositionAndUnlocksInput()
        {
            _app.QuickStartLudo(2, GameMode.LocalMultiplayer);
            var ludo = _app.LudoView;
            ludo.Engine.Players[0].Tokens[0] = 10;
            ludo.RefreshVisuals(instant: true);
            yield return null;

            // Roll 5 -> only token 0 is eligible, auto-moves 10 -> 15
            ludo.TriggerHumanRoll(5);
            // Wait deterministically until dice shuffle + auto-move begins hop animation (frame-rate independent at 60 FPS)
            float waitMove = 0f;
            while (ludo.Engine.Players[0].Tokens[0] != 15 && waitMove < 2.5f)
            {
                waitMove += Time.deltaTime;
                yield return null;
            }
            yield return new WaitForSeconds(0.15f);
            Assert.IsTrue(ludo.IsAnimating, "Token hop animation should be actively mid-hop before interruption");

            // Interrupt visual animation mid-hop and reconstruct from authoritative engine state!
            ludo.ForceReconstructVisuals();
            yield return null;

            Assert.AreEqual(15, ludo.Engine.Players[0].Tokens[0], "Engine must hold exact final progress 15 with no duplicate move");
            Assert.IsFalse(ludo.IsAnimating, "Animation flag must be cleared cleanly");

            Vector2 actual = ludo.GetTokenVisualPosition(PlayerColor.Red, 0);
            Vector2 expected = ludo.GetExpectedTokenLocalPos(PlayerColor.Red, 0);
            Assert.Less(Vector2.Distance(actual, expected), 0.25f, $"Token visual {actual} did not snap to engine position {expected}");

            // Next player (Yellow in LocalMultiplayer) must have unlocked roll input!
            Assert.AreEqual(PlayerColor.Yellow, ludo.Engine.CurrentPlayer.Color);
            Assert.IsTrue(ludo.CanAcceptRollInput, "Input lock must not remain stuck after animation interruption");
        }

        [UnityTest]
        public IEnumerator SnakeAnimationInterruption_DuringLadderAndSnake_ReconstructsExactTileAndUnlocksInput()
        {
            _app.QuickStartSnake(2);
            var snake = _app.SnakeView;
            // Force Local (human vs human) by disabling bot on seat 1 so we can verify unlocked human input directly
            snake.Engine.Players[1].IsBot = false;
            snake.Engine.Players[1].IsHuman = true;

            // 1. Ladder climb interruption: tile 3 + roll 2 -> 5 -> climbs ladder to 14!
            snake.Engine.Players[0].Tile = 3;
            snake.RefreshVisuals(instant: true);
            yield return null;

            snake.TriggerHumanRoll(2);
            yield return new WaitForSeconds(0.95f); // Mid-hop / mid-ladder climb!
            snake.ForceReconstructVisuals();
            yield return null;

            Assert.AreEqual(14, snake.Engine.Players[0].Tile, "Engine must atomically hold ladder destination tile 14");
            Assert.IsFalse(snake.IsAnimating);
            Assert.IsFalse(snake.Engine.IsBusy);
            Assert.Less(Vector2.Distance(snake.GetPlayerTokenVisualPosition(0), snake.GetExpectedPlayerLocalPos(0)), 0.25f);
            Assert.IsTrue(snake.CanAcceptRollInput, "Next player must be able to roll after ladder interruption");

            // 2. Snake slide interruption: seat 1 on tile 22 + roll 3 -> 25 -> slides snake to 17!
            snake.Engine.Players[1].Tile = 22;
            snake.RefreshVisuals(instant: true);
            yield return null;

            snake.TriggerHumanRoll(3);
            yield return new WaitForSeconds(1.05f); // Mid-snake slide!
            snake.ForceReconstructVisuals();
            yield return null;

            Assert.AreEqual(17, snake.Engine.Players[1].Tile, "Engine must atomically hold snake tail destination tile 17");
            Assert.IsFalse(snake.IsAnimating);
            Assert.IsFalse(snake.Engine.IsBusy);
            Assert.Less(Vector2.Distance(snake.GetPlayerTokenVisualPosition(1), snake.GetExpectedPlayerLocalPos(1)), 0.25f);
            Assert.IsTrue(snake.CanAcceptRollInput, "Input must unlock cleanly after snake slide interruption");
        }

        [UnityTest]
        public IEnumerator LocalMultiplayer_Player2Victory_DisplaysPlayer2WinnerAndCorrectStats()
        {
            _app.State.Data.Coins = 2000;
            int startWins = _app.State.Data.Wins;
            int startMatches = _app.State.Data.Matches;

            var cfg = new MatchSetupConfig
            {
                Mode = GameMode.LocalMultiplayer,
                PlayerCount = 2,
                HumanColor = PlayerColor.Red,
                FeeIndex = 2 // 500 fee
            };
            _app.StartConfiguredMatch(cfg);
            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }

            var ludo = _app.LudoView;
            // Advance to Player 2 (Yellow), put 3 tokens finished and 4th token at 55
            ludo.Engine.AdvanceTurn();
            var p2 = ludo.Engine.CurrentPlayer;
            Assert.AreEqual("PLAYER 2", p2.Name);
            Assert.IsTrue(p2.IsHuman);
            Assert.IsFalse(p2.IsBot);
            Assert.IsFalse(p2.IsLocalOwner);

            p2.Tokens = new[] { 56, 56, 56, 55 };
            ludo.Engine.ExecuteRoll(1);
            var winMove = ludo.Engine.ExecuteMove(3);
            Assert.IsTrue(winMove.WonMatch);

            var ranks = ludo.Engine.BuildFinalRankings(p2);
            _app.OnMatchFinished(ludo.Engine.MatchId, ludo.Engine.LastConfig.Mode, ranks);
            yield return null;

            Assert.AreEqual(ModalId.Victory, _app.Modals.ActiveModal);
            var ribbonTxt = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Victory/VictoryRibbon/Title")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(ribbonTxt);
            Assert.AreEqual("PLAYER 2 WINS!", ribbonTxt.text);

            // Verify stats & local owner attribution (Player 1 did not win; no computer attribution)
            Assert.AreEqual(startMatches + 1, _app.State.Data.Matches);
            Assert.AreEqual(startWins, _app.State.Data.Wins, "Local owner win count must not increment when Player 2 wins");
            Assert.AreEqual(1500, _app.State.Data.Coins, "Local owner wallet must not receive pot when Player 2 wins");
        }

        [UnityTest]
        public IEnumerator InterruptedActiveMatchRecovery_RestoresLudoMatchWithoutRechargingEntryFeeAndPreventsDuplicateSettlement()
        {
            _app.State.Data.Coins = 2000;
            var cfg = new MatchSetupConfig { Mode = GameMode.LocalMultiplayer, PlayerCount = 2, HumanColor = PlayerColor.Red, FeeIndex = 2 }; // 500 fee -> 1000 pot
            _app.StartConfiguredMatch(cfg);
            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }

            Assert.AreEqual(1500, _app.State.Data.Coins);
            string origMatchId = _app.LudoView.Engine.MatchId;
            _app.LudoView.Engine.Players[0].Tokens[0] = 19;
            _app.PersistActiveMatchSnapshot();
            _app.State.Save();

            // Simulate full app crash & relaunch by reloading Main.unity from scratch!
            var reloadOp = SceneManager.LoadSceneAsync("Assets/Scenes/Main.unity", LoadSceneMode.Single);
            while (!reloadOp.isDone) yield return null;
            yield return null;

            _app = LudoVibeApp.Instance;
            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen, "Startup recovery must restore active Ludo screen");
            Assert.AreEqual(origMatchId, _app.LudoView.Engine.MatchId, "Original MatchId must be preserved");
            Assert.AreEqual(origMatchId, _app.ActiveMatchId);
            Assert.AreEqual(1500, _app.State.Data.Coins, "Entry fee MUST NOT be deducted a second time on recovery");
            Assert.AreEqual(19, _app.LudoView.Engine.Players[0].Tokens[0], "Saved token progress must be restored");
            Assert.IsTrue(_app.LudoView.CanAcceptRollInput, "Restored match must be playable");

            Vector2 vis = _app.LudoView.GetTokenVisualPosition(PlayerColor.Red, 0);
            Vector2 exp = _app.LudoView.GetExpectedTokenLocalPos(PlayerColor.Red, 0);
            Assert.Less(Vector2.Distance(vis, exp), 0.25f, "Restored board token visual must align with restored engine state");

            // Idempotent re-invocation of recovery MUST NOT refund or duplicate coins
            Assert.IsTrue(_app.TryRecoverInterruptedActiveMatch());
            Assert.AreEqual(1500, _app.State.Data.Coins);

            // Settle recovered match as local owner win -> pays 1000 pot ONCE (1500 -> 2500) and clears recovery
            _app.LudoView.Engine.Players[0].Tokens = new[] { 56, 56, 56, 56 };
            var ranks = _app.LudoView.Engine.BuildFinalRankings(_app.LudoView.Engine.Players[0]);
            _app.OnMatchFinished(origMatchId, GameMode.LocalMultiplayer, ranks);
            Assert.AreEqual(2500, _app.State.Data.Coins);

            // Next relaunch MUST land on Lobby (previously settled match MUST NOT resume!)
            var reload2 = SceneManager.LoadSceneAsync("Assets/Scenes/Main.unity", LoadSceneMode.Single);
            while (!reload2.isDone) yield return null;
            yield return null;

            _app = LudoVibeApp.Instance;
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen, "Settled match must never be resumed on subsequent launch");
            Assert.AreEqual(2500, _app.State.Data.Coins);
        }

        [UnityTest]
        public IEnumerator InterruptedActiveMatchRecovery_RestoresSnakeMatchWithoutRechargingEntryFee()
        {
            _app.State.Data.Coins = 1500;
            var cfg = new MatchSetupConfig { Mode = GameMode.SnakeLadder, PlayerCount = 2, HumanColor = PlayerColor.Blue, FeeIndex = 2 }; // 500 fee
            _app.StartConfiguredMatch(cfg);
            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }

            Assert.AreEqual(1000, _app.State.Data.Coins);
            string snakeMatchId = _app.SnakeView.Engine.MatchId;
            _app.SnakeView.Engine.Players[0].Tile = 44;
            _app.PersistActiveMatchSnapshot();
            _app.State.Save();

            // Full scene reload simulating OS process restart
            var reloadOp = SceneManager.LoadSceneAsync("Assets/Scenes/Main.unity", LoadSceneMode.Single);
            while (!reloadOp.isDone) yield return null;
            yield return null;

            _app = LudoVibeApp.Instance;
            Assert.AreEqual(ScreenId.SnakeLadder, _app.ActiveScreen, "Startup recovery must restore Snake & Ladder screen");
            Assert.AreEqual(snakeMatchId, _app.SnakeView.Engine.MatchId);
            Assert.AreEqual(1000, _app.State.Data.Coins, "Entry fee must not be re-deducted on Snake recovery");
            Assert.AreEqual(44, _app.SnakeView.Engine.Players[0].Tile);
            Assert.AreEqual(PlayerColor.Blue, _app.SnakeView.Engine.Players[0].Color);
            Assert.IsTrue(_app.SnakeView.CanAcceptRollInput, "Recovered Snake match must remain playable");
            Assert.Less(Vector2.Distance(_app.SnakeView.GetPlayerTokenVisualPosition(0), _app.SnakeView.GetExpectedPlayerLocalPos(0)), 0.25f);
        }

        [UnityTest]
        public IEnumerator InterruptedActiveMatchRecovery_CorruptSnapshotSafelyAbandonsWithoutDuplicatingBalance()
        {
            _app.State.Data.Coins = 1000;
            var cfg = new MatchSetupConfig { Mode = GameMode.SnakeLadder, PlayerCount = 2, HumanColor = PlayerColor.Red, FeeIndex = 2 }; // 500 fee
            _app.StartConfiguredMatch(cfg);
            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }

            Assert.AreEqual(500, _app.State.Data.Coins);
            string activeId = _app.SnakeView.Engine.MatchId;

            // Corrupt the persisted snapshot with an invalid tile (tile = 999) for that active MatchId
            var corruptRec = new ActiveMatchRecoveryRecord
            {
                MatchId = activeId,
                Mode = GameMode.SnakeLadder,
                SnakeSnapshot = _app.SnakeView.Engine.ExportSnapshot()
            };
            corruptRec.SnakeSnapshot.Players[0].Tile = 999;
            _app.Recovery.SaveRawJsonForTesting(JsonUtility.ToJson(corruptRec));
            _app.State.Save();

            var reloadOp = SceneManager.LoadSceneAsync("Assets/Scenes/Main.unity", LoadSceneMode.Single);
            while (!reloadOp.isDone) yield return null;
            yield return null;

            _app = LudoVibeApp.Instance;
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen, "Corrupt snapshot must safely fall back to Lobby");
            Assert.AreEqual(500, _app.State.Data.Coins, "Corrupt active match must not duplicate balance");
            var tx = _app.Transactions.FindTransaction(activeId);
            Assert.IsNotNull(tx);
            Assert.AreEqual(MatchTransactionStatus.Abandoned, tx.Status);
            Assert.IsFalse(_app.Recovery.TryLoad(out _), "Corrupt snapshot must be cleared cleanly");
        }

        [UnityTest]
        public IEnumerator UnavailableAdAndIapProviders_NeverGrantCoinsOrPurchases()
        {
            _app.Ads = new UnavailableAdService();
            _app.Iap = new UnavailableIapService();
            int startCoins = _app.State.Data.Coins;

            _app.BuyPack("Starter Pack", 20000, 3, "20K + 3D NO ADS");
            _app.ClaimFreeShopCoins(500);
            _app.WatchNoAdsProgress();
            _app.WatchNoAds5DaysProgress();
            _app.WatchNoAds15DaysProgress();
            _app.WatchCoinPack6kProgress();
            _app.WatchCoinPack15kProgress();
            _app.WatchCoinPack50kProgress();
            _app.WatchStarterPackProgress();
            _app.WatchCoinChest50kProgress();
            _app.WatchChristmasSaleProgress();
            _app.ClaimMatchSetupBonusCoins();
            yield return null;

            Assert.AreEqual(startCoins, _app.State.Data.Coins, "Unavailable providers must never grant coins");
            Assert.IsFalse(_app.State.IsNoAdsActive, "Unavailable providers must never grant No-Ads");
            Assert.AreEqual(0, _app.State.Data.NoAdsAdProgress, "Unavailable ad provider must never advance ad progress");
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.NoAds5DaysProgressKey));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.NoAds15DaysProgressKey));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.CoinPack6kProgressKey));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.CoinPack15kProgressKey));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.CoinPack50kProgressKey));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.StarterPackProgressKey));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.CoinChest50kProgressKey));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.ChristmasSaleProgressKey));
        }

        [UnityTest]
        public IEnumerator RemoveAdsAllThreeCards_UseRewardedAdsWhenIapDisabled()
        {
            var sandbox = new SandboxAdService { SimulateFailure = false };
            _app.Ads = sandbox;
            _app.Iap = new UnavailableIapService();
            _app.ShowScreenImmediate(ScreenId.Shop);
            _app.RefreshAllViews();
            yield return null;

            var removeRow = _app.ShopView.transform.Find("ShopScroll/Viewport/Content/RemoveAdsRow");
            Assert.IsNotNull(removeRow);
            Assert.IsTrue(removeRow.gameObject.activeSelf);

            var sun16h = removeRow.Find("Sun_16 HOURS")?.GetComponent<Button>();
            var sun5d  = removeRow.Find("Sun_5 DAYS")?.GetComponent<Button>();
            var sun15d = removeRow.Find("Sun_15 DAYS")?.GetComponent<Button>();
            Assert.IsNotNull(sun16h);
            Assert.IsNotNull(sun5d);
            Assert.IsNotNull(sun15d);
            Assert.IsTrue(sun16h.gameObject.activeSelf);
            Assert.IsTrue(sun5d.gameObject.activeSelf, "5 DAYS card must be visible in Ads-only mode");
            Assert.IsTrue(sun15d.gameObject.activeSelf, "15 DAYS card must be visible in Ads-only mode");

            Assert.AreEqual("Watch (0/5)",  sun16h.transform.Find("ActionBar/Lbl")?.GetComponent<TextMeshProUGUI>()?.text);
            Assert.AreEqual("Watch (0/15)", sun5d.transform.Find("ActionBar/Lbl")?.GetComponent<TextMeshProUGUI>()?.text);
            Assert.AreEqual("Watch (0/30)", sun15d.transform.Find("ActionBar/Lbl")?.GetComponent<TextMeshProUGUI>()?.text);

            // Watch 15 rewarded ads on 5 DAYS -> unlocks 5 days No-Ads and resets progress to 0
            for (int i = 0; i < LudoVibeApp.NoAds5DaysRequiredAds; i++)
                sun5d.onClick.Invoke();
            yield return null;

            Assert.IsTrue(_app.State.IsNoAdsActive, "5 DAYS rewarded ads must activate No-Ads");
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.NoAds5DaysProgressKey), "5 DAYS progress must reset after unlock");
            Assert.AreEqual(ModalId.Congrats, _app.Modals.ActiveModal);
            _app.Modals.Close(true);

            // Watch 1 rewarded ad on 15 DAYS -> advances progress to 1/30
            sun15d.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, _app.State.GetAdProgress(LudoVibeApp.NoAds15DaysProgressKey));
            Assert.AreEqual("Watch (1/30)", sun15d.transform.Find("ActionBar/Lbl")?.GetComponent<TextMeshProUGUI>()?.text);

            // Coin Packs row is also visible and powered by rewarded ads in Ads-only mode
            var coinPacksRow = _app.ShopView.transform.Find("ShopScroll/Viewport/Content/CoinPacksRow");
            Assert.IsNotNull(coinPacksRow);
            Assert.IsTrue(coinPacksRow.gameObject.activeSelf, "CoinPacksRow must be visible in Ads-only mode");
            var pack6k = coinPacksRow.Find("CoinCard_6K")?.GetComponent<Button>();
            var pack15k = coinPacksRow.Find("CoinCard_15K")?.GetComponent<Button>();
            var pack50k = coinPacksRow.Find("CoinCard_50K")?.GetComponent<Button>();
            Assert.IsNotNull(pack6k);
            Assert.IsNotNull(pack15k);
            Assert.IsNotNull(pack50k);
            Assert.AreEqual("Watch (0/5)",  pack6k.transform.Find("CtaStrip/Txt")?.GetComponent<TextMeshProUGUI>()?.text);
            Assert.AreEqual("Watch (0/10)", pack15k.transform.Find("CtaStrip/Txt")?.GetComponent<TextMeshProUGUI>()?.text);
            Assert.AreEqual("Watch (0/20)", pack50k.transform.Find("CtaStrip/Txt")?.GetComponent<TextMeshProUGUI>()?.text);

            int coinsBeforePack = _app.State.Data.Coins;
            for (int i = 0; i < LudoVibeApp.CoinPack6kRequiredAds; i++)
                pack6k.onClick.Invoke();
            yield return null;

            Assert.AreEqual(coinsBeforePack + 9000, _app.State.Data.Coins, "6K Coin Pack (+3K Extra) must grant 9,000 coins after 5 verified ads");
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.CoinPack6kProgressKey));
            Assert.AreEqual(ModalId.Congrats, _app.Modals.ActiveModal);
            _app.Modals.Close(true);

            // Christmas Sale modal is openable in Ads-only mode and GET advances Rewarded Video progress
            _app.OpenModal(ModalId.DiwaliSpecial);
            yield return null;
            Assert.AreEqual(ModalId.DiwaliSpecial, _app.Modals.ActiveModal);
            var titleTxt = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_DiwaliSpecial/DiwaliFrame/DiwaliTitle")?.GetComponent<TextMeshProUGUI>();
            Assert.AreEqual("Christmas", titleTxt?.text);
            var xmasGetBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_DiwaliSpecial/BuyDiwaliBtn")?.GetComponent<Button>();
            Assert.IsNotNull(xmasGetBtn);
            int coinsBeforeXmas = _app.State.Data.Coins;
            for (int i = 0; i < LudoVibeApp.ChristmasSaleRequiredAds; i++)
            {
                xmasGetBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_DiwaliSpecial/BuyDiwaliBtn")?.GetComponent<Button>();
                Assert.IsNotNull(xmasGetBtn);
                xmasGetBtn.onClick.Invoke();
            }
            yield return null;

            Assert.AreEqual(coinsBeforeXmas + 6000, _app.State.Data.Coins, "Christmas Sale must grant +6,000 coins after 10 verified ads");
            Assert.IsTrue(_app.State.OwnsToken("lantern") && _app.State.OwnsToken("diya") && _app.State.OwnsDice("diwali"));
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.ChristmasSaleProgressKey));
            Assert.AreEqual(ModalId.Congrats, _app.Modals.ActiveModal);
            _app.Modals.Close(true);

            // Starter Pack & 50K Coin Chest also work 100% ad-based when IAP is disabled!
            var starterBanner = _app.ShopView.transform.Find("ShopScroll/Viewport/Content/StarterPackBanner");
            Assert.IsNotNull(starterBanner);
            Assert.IsTrue(starterBanner.gameObject.activeSelf, "Starter Pack must be visible via Rewarded Ads when IAP disabled");
            var starterBtn = starterBanner.Find("BuyStarter")?.GetComponent<Button>();
            Assert.IsNotNull(starterBtn);
            Assert.AreEqual("Watch (0/15)", starterBtn.transform.Find("Price")?.GetComponent<TextMeshProUGUI>()?.text);

            int coinsBeforeStarter = _app.State.Data.Coins;
            for (int i = 0; i < LudoVibeApp.StarterPackRequiredAds; i++)
                starterBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(coinsBeforeStarter + 20000, _app.State.Data.Coins, "Starter Pack must grant +20,000 coins after 15 verified ads");
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.StarterPackProgressKey));
            Assert.AreEqual(ModalId.Congrats, _app.Modals.ActiveModal);
            _app.Modals.Close(true);

            var offerChestBtn = _app.ShopView.transform.Find("ShopScroll/Viewport/Content/SpecialOffersRow/OfferChest")?.GetComponent<Button>();
            Assert.IsNotNull(offerChestBtn);
            Assert.IsTrue(offerChestBtn.gameObject.activeSelf, "50K Coin Chest banner must be visible in Ads-only mode");
            _app.OpenModal(ModalId.CoinOffer);
            yield return null;
            Assert.AreEqual(ModalId.CoinOffer, _app.Modals.ActiveModal);
            int coinsBeforeChest = _app.State.Data.Coins;
            for (int i = 0; i < LudoVibeApp.CoinChest50kRequiredAds; i++)
            {
                var chestGet = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_CoinOffer/BuyChestBtn")?.GetComponent<Button>();
                Assert.IsNotNull(chestGet);
                chestGet.onClick.Invoke();
            }
            yield return null;
            Assert.AreEqual(coinsBeforeChest + 50000, _app.State.Data.Coins, "50K Chest must grant +50,000 coins after 15 verified ads");
            Assert.AreEqual(0, _app.State.GetAdProgress(LudoVibeApp.CoinChest50kProgressKey));
            Assert.AreEqual(ModalId.Congrats, _app.Modals.ActiveModal);
            _app.Modals.Close(true);
        }

        [UnityTest]
        public IEnumerator SevenAuditFixes_PrivacyCopy_ChristmasNames_RenewDynamicDuration_RewardRushChips_AndFbHonesty()
        {
            // 1. PrivacyConsentOverlay must never claim "zero third-party ads" when Ads are enabled
            _app.Ads = new SandboxAdService { SimulateFailure = false };
            _app.Iap = new UnavailableIapService();
            _app.PrivacyConsent.ResetToUnknown();
            Assert.IsTrue(_app.TryOpenFirstLaunchPrivacyPrompt());
            yield return null;
            var bodyTxt = _app.PrivacyOverlay.transform.Find("PrivacyConsentBackdrop/PrivacyConsentPanelHost/PrivacyConsentCard/PrivacyBodyPanel/PrivacyBodyText")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(bodyTxt);
            Assert.IsFalse(bodyTxt.text.Contains("zero third-party ads"), "Live-Ads disclosure must never falsely claim zero third-party ads");
            _app.PrivacyOverlay.Hide();

            // 2. Christmas Sale labels have auto-sizing enabled & match Inventory catalog names
            Assert.AreEqual("Holiday Lantern", GameCatalog.FindToken("lantern").DisplayName);
            Assert.AreEqual("Festive Flame", GameCatalog.FindToken("diya").DisplayName);
            _app.OpenModal(ModalId.DiwaliSpecial);
            yield return null;
            var xmasItemLbl = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_DiwaliSpecial/DiwaliFrame/DiwaliItems/Holiday Lantern/Lb")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(xmasItemLbl);
            Assert.IsTrue(xmasItemLbl.enableAutoSizing, "Christmas Sale item labels must auto-size to prevent clipping");
            _app.Modals.Close(true);

            // 3. Renew No-Ads reflects actual dynamic No-Ads status (not hardcoded "1 DAY LEFT!")
            _app.State.Data.NoAdsExpiryUtcTicks = 0;
            _app.State.Data.NoAdsDays = 0;
            _app.OpenModal(ModalId.RenewNoAds);
            yield return null;
            var renewSub2 = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_RenewNoAds/RenewCard/Sub2")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(renewSub2);
            Assert.AreNotEqual("1 DAY LEFT!", renewSub2.text, "Renew No-Ads must display real dynamic status, not static 1 DAY LEFT!");
            Assert.IsNotNull(_app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_RenewNoAds/RenewAdProg"), "Renew No-Ads must show ad progress in Ads-only mode");
            _app.Modals.Close(true);

            // 4. Reward Rush requires exact 2 verified ads to unlock Tier 2 (matching 2 play chips)
            _app.ShowScreenImmediate(ScreenId.Lobby);
            _app.OpenModal(ModalId.RewardRush);
            yield return null;
            Assert.AreEqual(1, _app.State.Data.RewardRushUnlocked);
            var watchRr = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_RewardRush/RRSheet/WatchRRBtn")?.GetComponent<Button>();
            Assert.IsNotNull(watchRr);
            watchRr.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, _app.State.Data.RewardRushUnlocked, "1st ad should fill 1/2 chips without prematurely unlocking Tier 2");
            Assert.AreEqual(1, _app.State.Data.RewardRushCurrentTierAds);
            watchRr = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_RewardRush/RRSheet/WatchRRBtn")?.GetComponent<Button>();
            watchRr.onClick.Invoke();
            yield return null;
            Assert.AreEqual(2, _app.State.Data.RewardRushUnlocked, "2nd ad must unlock Tier 2");
            _app.Modals.Close(true);

            // 5. Facebook Group tile stays hidden & never grants unverified free coins when FacebookGroupUrl is empty
            int coinsBeforeFb = _app.State.Data.Coins;
            _app.RefreshAllViews();
            yield return null;
            var fbMeta = _app.LobbyView.transform.Find("HeroRow/MetaFB")?.gameObject;
            Assert.IsNotNull(fbMeta);
            Assert.IsFalse(fbMeta.activeSelf, "Unconfigured FB Group tile must stay hidden");
            _app.Modals.OpenFacebookGroup();
            yield return null;
            var fbJoin = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_FacebookGroup/FBJoinBtn")?.GetComponent<Button>();
            Assert.IsNotNull(fbJoin);
            fbJoin.onClick.Invoke();
            yield return null;
            Assert.AreEqual(coinsBeforeFb, _app.State.Data.Coins, "FB Group must never grant unverified free coins without a real configured URL");
            _app.Modals.Close(true);
        }

        [UnityTest]
        public IEnumerator MatchSetupGet500Btn_RequiresVerifiedAdAndEnforcesPersistentCooldown()
        {
            _app.State.Data.Coins = 100;
            var cfg = new MatchSetupConfig { Mode = GameMode.VsComputer, PlayerCount = 2, HumanColor = PlayerColor.Red, FeeIndex = 2 }; // 500 fee > 100 coins

            // 1. With UnavailableAdService -> Get500Btn MUST NOT grant coins
            _app.Ads = new UnavailableAdService();
            _app.Modals.OpenMatchSetup(cfg);
            yield return null;
            var get500Btn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_MatchSetup/SetupCard/Get500Btn")?.GetComponent<Button>();
            Assert.IsNotNull(get500Btn);
            get500Btn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(100, _app.State.Data.Coins, "Unavailable ad service must never grant Get500 bonus");

            // 2. With failing SandboxAdService -> MUST NOT grant coins
            var sandbox = new SandboxAdService { SimulateFailure = true };
            _app.Ads = sandbox;
            get500Btn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(100, _app.State.Data.Coins, "Failed ad playback must never grant Get500 bonus");

            // 3. With verified SandboxAdService -> grants +500 once (100 -> 600)
            sandbox.SimulateFailure = false;
            get500Btn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(600, _app.State.Data.Coins, "Verified ad completion should grant +500 once");

            // 4. Immediately reopening with low coins and tapping Get500Btn again MUST be blocked by cooldown!
            _app.State.Data.Coins = 100;
            _app.Modals.OpenMatchSetup(cfg);
            yield return null;
            get500Btn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_MatchSetup/SetupCard/Get500Btn")?.GetComponent<Button>();
            Assert.IsNotNull(get500Btn);
            get500Btn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(100, _app.State.Data.Coins, "Repeated Get500Btn tap must be blocked by persistent UTC cooldown");
        }

        [UnityTest]
        public IEnumerator LiveOpsDisabled_HidesPromoEntryPointsAndBlocksAllPromoActionHandlers()
        {
            int startCoins = _app.State.Data.Coins;
            _app.State.SetLiveOpsEnabled(false);
            _app.RefreshAllViews();
            yield return null;

            // Presentation gating: Lobby promo tiles & Shop Diwali banner hidden
            var metaSpin = _app.LobbyView.transform.Find("HeroRow/MetaSpin")?.gameObject;
            var metaGetCoin = _app.LobbyView.transform.Find("HeroRow/MetaGetCoin")?.gameObject;
            var offerDiwali = _app.ShopView.transform.Find("ShopScroll/Viewport/Content/SpecialOffersRow/OfferDiwali")?.gameObject;
            Assert.IsNotNull(metaSpin);
            Assert.IsNotNull(metaGetCoin);
            Assert.IsNotNull(offerDiwali);
            Assert.IsFalse(metaSpin.activeSelf, "MetaSpin must be hidden when LiveOpsEnabled == false");
            Assert.IsFalse(metaGetCoin.activeSelf, "MetaGetCoin (RewardRush) must be hidden when LiveOpsEnabled == false");
            Assert.IsFalse(offerDiwali.activeSelf, "Shop OfferDiwali must be hidden when LiveOpsEnabled == false");

            // Settings modal must omit LiveOps ShortcutsRow
            _app.OpenModal(ModalId.Settings);
            yield return null;
            Assert.IsNull(_app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/ShortcutsRow"));
            _app.Modals.Close(true);

            // Action-handler gating: calling OpenModal OR ModalManager methods directly MUST all be blocked!
            _app.OpenModal(ModalId.RewardRush);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            _app.OpenModal(ModalId.DailyRewards);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            _app.OpenModal(ModalId.DiwaliSpecial);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            _app.OpenModal(ModalId.DailySpin);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);

            _app.Modals.OpenRewardRush();
            _app.Modals.OpenDailyRewards();
            _app.Modals.OpenDiwaliSpecial();
            _app.Modals.OpenDailySpin();
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            Assert.AreEqual(startCoins, _app.State.Data.Coins);

            // Ordinary gameplay MUST remain 100% functional while LiveOps is disabled!
            _app.QuickStartLudo(2, GameMode.VsComputer);
            yield return null;
            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen);
            Assert.IsTrue(_app.LudoView.CanAcceptRollInput);
        }

        // ==================== FREE PRACTICE MODE ====================

        private IEnumerator WaitForFade()
        {
            float waited = 0f;
            while (_app.Transitions.IsTransitioning && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }
        }

        private T InSetup<T>(string relPath) where T : Component =>
            _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_MatchSetup/" + relPath)?.GetComponent<T>();

        private T InVictory<T>(string relPath) where T : Component =>
            _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Victory/" + relPath)?.GetComponent<T>();

        private void ForceLudoLocalOwnerWin()
        {
            var eng = _app.LudoView.Engine;
            Assert.IsTrue(eng.CurrentPlayer.IsLocalOwner, "Local owner should hold the first turn");
            eng.CurrentPlayer.Tokens = new[] { 56, 56, 56, 55 };
            Assert.IsTrue(eng.ExecuteRoll(1).Valid);
            Assert.IsTrue(eng.ExecuteMove(3).WonMatch);
            _app.OnMatchFinished(eng.MatchId, eng.LastConfig.Mode, eng.BuildFinalRankings(eng.Players[0]));
        }

        [UnityTest]
        public IEnumerator BrokePlayer_DefaultsToPractice_PlaysFullMatchWithNoCoinOrStatChange()
        {
            _app.State.Data.Coins = 0;
            _app.OpenSetup(GameMode.VsComputer);
            yield return null;

            Assert.AreEqual("PRACTICE MATCH", InSetup<TextMeshProUGUI>("SetupTitle").text);
            Assert.AreEqual("PRACTICE", InSetup<TextMeshProUGUI>("SetupCard/FeeRow/FeeVal/Txt").text);
            Assert.AreEqual("Practice: no coins won or lost", InSetup<TextMeshProUGUI>("SetupCard/PotInfo").text);
            Assert.IsNull(InSetup<Button>("SetupCard/Get500Btn"), "No coin prompt should appear for a free match");

            InSetup<Button>("StartMatchBtn").onClick.Invoke();
            yield return WaitForFade();

            var eng = _app.LudoView.Engine;
            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen, "A broke player must be able to start a match");
            Assert.IsTrue(eng.IsActive);
            Assert.IsTrue(eng.LastConfig.IsPractice);
            Assert.AreEqual(0, eng.PotPrize);
            Assert.AreEqual(0, _app.State.Data.Coins);

            ForceLudoLocalOwnerWin();
            yield return null;

            Assert.AreEqual(ModalId.Victory, _app.Modals.ActiveModal);
            Assert.AreEqual("PRACTICE WIN!", InVictory<TextMeshProUGUI>("VictoryRibbon/Title").text);
            Assert.AreEqual("PRACTICE", InVictory<TextMeshProUGUI>("VictoryCard/PodiumList/Rank_0/Reward").text);
            Assert.IsNull(InVictory<Button>("VicBtns/DoubleRewardBtn"), "Practice must not offer a 2X multiplier");
            Assert.AreEqual(0, _app.State.Data.Coins, "Practice must never award coins");
            Assert.AreEqual(0, _app.State.Data.Wins, "Practice must not count toward Wins");
            Assert.AreEqual(0, _app.State.Data.Matches, "Practice must not count toward Matches");

            // Once the player can afford a paid match again, the auto-selected Practice reverts
            _app.Modals.Close(true);
            _app.State.Data.Coins = 5000;
            _app.OpenSetup(GameMode.VsComputer);
            yield return null;
            Assert.AreEqual("CLASSIC MATCH", InSetup<TextMeshProUGUI>("SetupTitle").text);
            Assert.IsFalse(_app.SetupConfig.IsPractice);
        }

        [UnityTest]
        public IEnumerator PracticeRematch_ChargesNothingAndStaysPractice()
        {
            _app.State.Data.Coins = 0;
            _app.OpenSetup(GameMode.VsComputer);
            yield return null;
            InSetup<Button>("StartMatchBtn").onClick.Invoke();
            yield return WaitForFade();
            string firstId = _app.LudoView.Engine.MatchId;

            _app.RestartActiveMatch();
            yield return WaitForFade();

            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen, "A broke player's rematch must not bounce to the Lobby");
            Assert.AreNotEqual(firstId, _app.LudoView.Engine.MatchId);
            Assert.IsTrue(_app.LudoView.Engine.LastConfig.IsPractice);
            Assert.IsTrue(_app.Transactions.FindTransaction(_app.LudoView.Engine.MatchId).IsPractice);
            Assert.AreEqual(0, _app.State.Data.Coins);
        }

        [UnityTest]
        public IEnumerator ManualPractice_MinusAtLowestFeeEntersPractice_PlusLeaves()
        {
            _app.State.Data.Coins = 5000;
            _app.SetupConfig.FeeIndex = 0;
            _app.OpenSetup(GameMode.LocalMultiplayer);
            yield return null;
            Assert.AreEqual("LOCAL MULTIPLAYER", InSetup<TextMeshProUGUI>("SetupTitle").text);

            InSetup<Button>("SetupCard/FeeRow/FeeMinus").onClick.Invoke();
            yield return null;
            Assert.AreEqual("LOCAL PRACTICE", InSetup<TextMeshProUGUI>("SetupTitle").text);
            Assert.AreEqual("PRACTICE", InSetup<TextMeshProUGUI>("SetupCard/FeeRow/FeeVal/Txt").text);

            // A manual Practice choice is kept even though the player can afford paid matches
            _app.Modals.Close(true);
            _app.OpenSetup(GameMode.LocalMultiplayer);
            yield return null;
            Assert.AreEqual("LOCAL PRACTICE", InSetup<TextMeshProUGUI>("SetupTitle").text);

            InSetup<Button>("SetupCard/FeeRow/FeePlus").onClick.Invoke();
            yield return null;
            Assert.AreEqual("LOCAL MULTIPLAYER", InSetup<TextMeshProUGUI>("SetupTitle").text);
            Assert.AreEqual("100", InSetup<TextMeshProUGUI>("SetupCard/FeeRow/FeeVal/Txt").text);
        }

        [UnityTest]
        public IEnumerator PracticeSnake_WorksWithLiveOpsDisabledAndZeroCoins()
        {
            _app.State.Data.Coins = 0;
            _app.State.SetLiveOpsEnabled(false);
            _app.OpenSetup(GameMode.SnakeLadder);
            yield return null;
            Assert.AreEqual("SNAKE PRACTICE", InSetup<TextMeshProUGUI>("SetupTitle").text);

            InSetup<Button>("StartMatchBtn").onClick.Invoke();
            yield return WaitForFade();

            var eng = _app.SnakeView.Engine;
            Assert.AreEqual(ScreenId.SnakeLadder, _app.ActiveScreen);
            Assert.IsTrue(eng.IsActive);
            Assert.IsTrue(eng.LastIsPractice);
            Assert.AreEqual(0, eng.PotPrize);

            eng.Players[0].Tile = 99;
            var win = eng.ExecuteRollAndResolve(1);
            Assert.IsTrue(win.WonMatch);
            _app.OnMatchFinished(eng.MatchId, GameMode.SnakeLadder, eng.BuildFinalRankings());
            yield return null;

            Assert.AreEqual("PRACTICE WIN!", InVictory<TextMeshProUGUI>("VictoryRibbon/Title").text);
            Assert.AreEqual(0, _app.State.Data.Coins);
            Assert.AreEqual(0, _app.State.Data.Matches);
        }

        [UnityTest]
        public IEnumerator InterruptedPracticeMatch_ResumesAsPracticeAndStillPaysNothing()
        {
            _app.State.Data.Coins = 0;
            _app.OpenSetup(GameMode.VsComputer);
            yield return null;
            InSetup<Button>("StartMatchBtn").onClick.Invoke();
            yield return WaitForFade();

            string id = _app.LudoView.Engine.MatchId;
            _app.LudoView.Engine.Players[0].Tokens[0] = 12;
            _app.PersistActiveMatchSnapshot();
            _app.State.Save();

            var reload = SceneManager.LoadSceneAsync("Assets/Scenes/Main.unity", LoadSceneMode.Single);
            while (!reload.isDone) yield return null;
            yield return null;
            _app = LudoVibeApp.Instance;

            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen);
            Assert.AreEqual(id, _app.LudoView.Engine.MatchId);
            Assert.IsTrue(_app.LudoView.Engine.LastConfig.IsPractice, "Practice flag must survive recovery");
            Assert.AreEqual(12, _app.LudoView.Engine.Players[0].Tokens[0]);

            ForceLudoLocalOwnerWin();
            yield return null;
            Assert.AreEqual(0, _app.State.Data.Coins, "A recovered practice match must still pay nothing");
            Assert.AreEqual(0, _app.State.Data.Wins);
        }

        [UnityTest]
        public IEnumerator AudioAndMusic_GeneratesAllClips_AndScalesWithVolumeAndMute()
        {
            var sfx = SfxManager.Instance;
            Assert.IsNotNull(sfx);
            Assert.IsNotNull(sfx.SfxAudioSource);
            Assert.IsNotNull(sfx.AmbientAudioSource);
            Assert.IsTrue(sfx.AmbientAudioSource.isPlaying, "Lobby music should start playing on launch");
            Assert.AreEqual(MusicTrack.Lobby, sfx.CurrentMusicTrack);

            foreach (SfxId id in System.Enum.GetValues(typeof(SfxId)))
            {
                var clip = sfx.GetClip(id);
                Assert.IsNotNull(clip, $"Missing synthesized clip for SfxId.{id}");
                Assert.Greater(clip.length, 0.01f, $"Invalid clip length for SfxId.{id}");
            }
            foreach (MusicTrack track in System.Enum.GetValues(typeof(MusicTrack)))
            {
                var mclip = sfx.GetMusicClip(track);
                Assert.IsNotNull(mclip, $"Missing music clip for MusicTrack.{track}");
                Assert.Greater(mclip.length, 4f, $"Music clip too short for MusicTrack.{track}");
            }

            _app.SetMusicVolume(0f);
            yield return null;
            Assert.AreEqual(0f, sfx.AmbientAudioSource.volume, 0.001f);

            _app.SetMusicVolume(0.75f);
            yield return null;
            Assert.Greater(sfx.AmbientAudioSource.volume, 0.1f);

            float beforeMute = sfx.AmbientAudioSource.volume;
            if (_app.State.Data.SoundOn) _app.ToggleSound();
            yield return null;
            Assert.IsFalse(sfx.SoundEnabled);
            Assert.AreEqual(0f, sfx.AmbientAudioSource.volume, 0.001f);

            _app.ToggleSound();
            yield return null;
            Assert.IsTrue(sfx.SoundEnabled);
            Assert.AreEqual(beforeMute, sfx.AmbientAudioSource.volume, 0.02f);
        }

        [UnityTest]
        public IEnumerator AudioAndMusic_CrossfadesBetweenLobbyAndGameplay_AndMellowsOnPause()
        {
            var sfx = SfxManager.Instance;
            Assert.IsNotNull(sfx);
            _app.SetMusicVolume(0.8f);
            yield return null;

            _app.OpenSetup(GameMode.VsComputer);
            yield return null;
            InSetup<Button>("StartMatchBtn").onClick.Invoke();
            yield return WaitForFade();

            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen);
            Assert.AreEqual(MusicTrack.Gameplay, sfx.CurrentMusicTrack);
            yield return new WaitForSecondsRealtime(0.75f); // finish crossfade

            float unpausedVol = sfx.AmbientAudioSource.volume;
            Assert.Greater(unpausedVol, 0.2f);
            Assert.IsTrue(sfx.AmbientAudioSource.isPlaying);

            _app.OpenModal(ModalId.Settings);
            yield return new WaitForSecondsRealtime(0.4f);
            float pausedVol = sfx.AmbientAudioSource.volume;
            Assert.Less(pausedVol, unpausedVol * 0.65f, "Music should mellow when paused in settings");

            _app.Modals.Close(true);
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.Greater(sfx.AmbientAudioSource.volume, pausedVol);

            _app.LeaveActiveMatchToLobby();
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen);
            Assert.AreEqual(MusicTrack.Lobby, sfx.CurrentMusicTrack);
        }

        [UnityTest]
        public IEnumerator AudioAndMusic_SfxPoolHandlesRapidOverlappingPlays()
        {
            var sfx = SfxManager.Instance;
            Assert.IsNotNull(sfx);
            _app.SetSfxVolume(0.9f);

            sfx.Play(SfxId.TurnStart);
            sfx.Play(SfxId.Dice);
            sfx.Play(SfxId.Tick);
            sfx.Play(SfxId.Six);
            sfx.Play(SfxId.Step);
            sfx.Play(SfxId.Capture);
            sfx.Play(SfxId.Emoji);
            sfx.Play(SfxId.Equip);
            sfx.Play(SfxId.Forfeit);
            yield return null;

            Assert.IsTrue(sfx.SoundEnabled);
            Assert.AreEqual(0.9f, sfx.SfxGain, 0.001f);
        }

        [UnityTest]
        public IEnumerator FrameRatePolicy_Targets60FpsOnStartup()
        {
            yield return null;
            Assert.AreEqual(60, Application.targetFrameRate, "LudoVibeApp must explicitly target 60 FPS for smooth mobile play");
            Assert.AreEqual(0, QualitySettings.vSyncCount, "vSyncCount must be 0 so Application.targetFrameRate is respected");
        }

        [UnityTest]
        public IEnumerator FreeOnlyV1Mode_HidesDeadAdAndIapButtons_BannerStrip_AndShowsFreePlayShopCard()
        {
            _app.Ads = new UnavailableAdService();
            _app.Iap = new UnavailableIapService();
            _app.State.SetLiveOpsEnabled(true);
            _app.RefreshAllViews();
            yield return null;

            Assert.IsFalse(_app.IsAdsEnabled);
            Assert.IsFalse(_app.IsIapEnabled);

            // Lobby hides ad/IAP buttons and fake BANNER AD SPACE strip
            var lobbyGetCoin = _app.LobbyView.transform.Find("HeroRow/MetaGetCoin")?.gameObject;
            var lobbyNoAds = _app.LobbyView.transform.Find("HeroRow/MetaNoAds")?.gameObject;
            var lobbyBanner = _app.LobbyView.transform.Find("BottomNavWrap/AdBanner")?.gameObject;
            Assert.IsNotNull(lobbyGetCoin);
            Assert.IsNotNull(lobbyNoAds);
            Assert.IsNotNull(lobbyBanner);
            Assert.IsFalse(lobbyGetCoin.activeSelf, "Free-Only v1 must hide RewardRush ad button in Lobby");
            Assert.IsFalse(lobbyNoAds.activeSelf, "Free-Only v1 must hide paid No-Ads offer in Lobby");
            Assert.IsFalse(lobbyBanner.activeSelf, "Free-Only v1 must hide placeholder BANNER AD SPACE in Lobby");

            // Shop hides dead $0.21 / Watch Ads rows and shows Free Play Edition notice card
            var shopContent = _app.ShopView.transform.Find("ShopScroll/Viewport/Content");
            Assert.IsNotNull(shopContent);
            Assert.IsFalse(shopContent.Find("StarterPackBanner").gameObject.activeSelf);
            Assert.IsFalse(shopContent.Find("RemoveAdsRow").gameObject.activeSelf);
            Assert.IsFalse(shopContent.Find("FreeCoinsRow").gameObject.activeSelf);
            Assert.IsFalse(shopContent.Find("CoinPacksRow").gameObject.activeSelf);
            Assert.IsFalse(shopContent.Find("SpecialOffersRow").gameObject.activeSelf);
            Assert.IsFalse(_app.ShopView.transform.Find("BottomNavWrap/AdBanner").gameObject.activeSelf);
            Assert.IsTrue(shopContent.Find("FreePlayNoticeCard").gameObject.activeSelf, "Free Play Edition card must appear in Shop");

            // Inventory hides placeholder banner strip
            Assert.IsFalse(_app.InventoryView.transform.Find("BottomNavWrap/AdBanner").gameObject.activeSelf);

            // Paid/ad modals refuse to open directly
            _app.OpenModal(ModalId.RewardRush);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            _app.OpenModal(ModalId.RenewNoAds);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            _app.OpenModal(ModalId.CoinOffer);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);
            _app.OpenModal(ModalId.DiwaliSpecial);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal);

            // Victory modal omits 2X ad button when Ads are unavailable
            var ranks = new System.Collections.Generic.List<MatchRankingEntry>
            {
                new MatchRankingEntry { Name = "YOU", Color = PlayerColor.Red, IsHuman = true, IsLocalOwner = true, Reward = 500 }
            };
            _app.Modals.OpenVictory(GameMode.VsComputer, ranks, 500);
            yield return null;
            Assert.IsNull(InVictory<Button>("VicBtns/DoubleRewardBtn"), "Free-Only v1 must omit 2X ad button on Victory");
            _app.Modals.Close(true);
        }

        [UnityTest]
        public IEnumerator SettingsModal_OpensPrivacyAndTermsModalCleanly()
        {
            _app.OpenModal(ModalId.Settings);
            yield return null;

            var legalBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/PrivacyTermsBtn")?.GetComponent<Button>();
            Assert.IsNotNull(legalBtn, "Settings modal must expose Privacy & Terms button outside a match");
            legalBtn.onClick.Invoke();
            yield return null;

            Assert.AreEqual(ModalId.PrivacyLegal, _app.Modals.ActiveModal);
            var summary = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_PrivacyLegal/PrivacyCard/LegalBodyPanel/LegalSummary")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(summary);
            StringAssert.Contains("Delete", summary.text);
            Assert.IsFalse(summary.text.Contains("OAuth"), "Player-facing privacy text must not expose internal technical jargon");
            Assert.IsFalse(summary.text.Contains("UGS"), "Player-facing privacy text must not expose internal technical jargon");
            Assert.IsFalse(summary.text.Contains("Ludo Vibe"), "Privacy summary must use LUDORA branding");
            StringAssert.Contains("LUDORA", summary.text);

            // Live public privacy policy URL button must be present
            var openPolicyBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_PrivacyLegal/PrivacyCard/OpenPolicyBtn")?.GetComponent<Button>();
            Assert.IsNotNull(openPolicyBtn, "Privacy & Terms modal must expose View Full Privacy Policy button");
            Assert.AreEqual("https://emperorsmartsolutions.com/ludora/privacy-policy.html", ModalManager.PrivacyPolicyUrl);

            // Back to Settings button must redirect cleanly back to Settings modal
            var backSettingsBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_PrivacyLegal/PrivacyCard/BackToSettingsBtn")?.GetComponent<Button>();
            Assert.IsNotNull(backSettingsBtn);
            backSettingsBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(ModalId.Settings, _app.Modals.ActiveModal, "Back button in Privacy & Terms must return to Settings");

            _app.Modals.Close(true);
        }

        [UnityTest]
        public IEnumerator IndependentPrivacyConsentOverlay_AndSettingsToggle_ManageConsentWithoutBlockingGameplay()
        {
            // 1. Fresh launch starts fail-closed (Unknown -> analytics disabled)
            Assert.IsNotNull(_app.PrivacyConsent);
            Assert.AreEqual(AnalyticsConsentState.Unknown, _app.PrivacyConsent.AnalyticsState);
            Assert.IsFalse(_app.CloudAnalytics.AnalyticsConsentGranted);

            // 2. First-launch prompt: Back press dismisses while keeping Unknown (Not Decided -> disabled)
            Assert.IsTrue(_app.TryOpenFirstLaunchPrivacyPrompt());
            yield return null;
            Assert.IsTrue(_app.PrivacyOverlay.IsOpen);
            var bodyTxt = _app.PrivacyOverlay.transform.Find("PrivacyConsentBackdrop/PrivacyConsentPanelHost/PrivacyConsentCard/PrivacyBodyPanel/PrivacyBodyText")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(bodyTxt);
            Assert.IsFalse(bodyTxt.text.Contains("Firebase"), "User-facing consent copy must stay free of technical jargon");
            Assert.IsFalse(bodyTxt.text.Contains("UMP"), "User-facing consent copy must stay free of technical jargon");
            Assert.IsFalse(bodyTxt.text.Contains("GA4"), "User-facing consent copy must stay free of technical jargon");

            _app.HandleBackPress();
            yield return null;
            Assert.IsFalse(_app.PrivacyOverlay.IsOpen);
            Assert.AreEqual(AnalyticsConsentState.Unknown, _app.PrivacyConsent.AnalyticsState);
            Assert.IsFalse(_app.CloudAnalytics.AnalyticsConsentGranted);

            // 3. Re-open prompt -> tap ALLOW -> Granted persisted & CloudAnalytics enabled
            Assert.IsTrue(_app.TryOpenFirstLaunchPrivacyPrompt());
            yield return null;
            _app.PrivacyOverlay.AllowButton.onClick.Invoke();
            yield return null;
            Assert.IsFalse(_app.PrivacyOverlay.IsOpen);
            Assert.AreEqual(AnalyticsConsentState.Granted, _app.PrivacyConsent.AnalyticsState);
            Assert.IsTrue(_app.CloudAnalytics.AnalyticsConsentGranted);
            Assert.IsFalse(_app.TryOpenFirstLaunchPrivacyPrompt(), "Prompt must not re-open once user has decided.");

            // 4. Settings -> Privacy & Terms toggle withdraws consent (ON -> OFF -> Denied)
            _app.OpenModal(ModalId.PrivacyLegal);
            yield return null;
            var toggleBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_PrivacyLegal/PrivacyCard/AnalyticsConsentRow/AnalyticsConsentToggleBtn")?.GetComponent<Button>();
            Assert.IsNotNull(toggleBtn, "Privacy & Terms modal must expose Gameplay Analytics toggle");
            var toggleLbl = toggleBtn.GetComponentInChildren<TextMeshProUGUI>();
            Assert.AreEqual("ON", toggleLbl.text);

            toggleBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(AnalyticsConsentState.Denied, _app.PrivacyConsent.AnalyticsState);
            Assert.IsFalse(_app.CloudAnalytics.AnalyticsConsentGranted);

            var toggleBtnAfter = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_PrivacyLegal/PrivacyCard/AnalyticsConsentRow/AnalyticsConsentToggleBtn")?.GetComponent<Button>();
            Assert.AreEqual("OFF", toggleBtnAfter.GetComponentInChildren<TextMeshProUGUI>().text);
            _app.Modals.Close(true);

            // 5. Gameplay (Ludo + Snake) works identically while analytics consent is Denied
            _app.QuickStartLudo(2, GameMode.VsComputer);
            yield return null;
            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen);
            Assert.IsTrue(_app.LudoView.Engine.IsActive);
            _app.LeaveActiveMatchToLobby();
            yield return WaitForFade();

            _app.QuickStartSnake(2);
            yield return null;
            Assert.AreEqual(ScreenId.SnakeLadder, _app.ActiveScreen);
            Assert.IsTrue(_app.SnakeView.Engine.IsActive);
            _app.LeaveActiveMatchToLobby();
            yield return WaitForFade();

            // 6. Force Update takes precedence over Privacy Consent prompt, exposes Update Now & Cancel/Exit,
            //    cannot be skipped with Back, and unlocks cleanly once updated.
            _app.PrivacyConsent.ResetToUnknown();
            _app.ApplyForceUpdateEvaluation(new ForceUpdateEvaluation
            {
                IsUpdateRequired = true,
                FromPlayStore = true,
                CurrentVersionName = "1.0.4",
                AvailableVersionCode = 6,
                PlayStoreMarketUrl = "market://details?id=com.emperorsmartsolutions.ludora",
                PlayStoreHttpsUrl = "https://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora",
                Message = "Please update."
            });
            yield return null;
            Assert.IsTrue(_app.IsForceUpdateRequired);
            Assert.IsTrue(_app.ForceUpdateOverlay.IsOpen);
            Assert.IsNotNull(_app.ForceUpdateOverlay.UpdateNowButton);
            Assert.IsNotNull(_app.ForceUpdateOverlay.ExitButton);
            Assert.AreEqual("UPDATE NOW", _app.ForceUpdateOverlay.UpdateNowButton.GetComponentInChildren<TextMeshProUGUI>()?.text);
            Assert.AreEqual("CANCEL / EXIT", _app.ForceUpdateOverlay.ExitButton.GetComponentInChildren<TextMeshProUGUI>()?.text);
            Assert.IsFalse(_app.TryOpenFirstLaunchPrivacyPrompt(), "Privacy prompt must stay blocked while Force Update is active");
            Assert.IsFalse(_app.PrivacyOverlay.IsOpen);
            _app.HandleBackPress();
            Assert.IsTrue(_app.ForceUpdateOverlay.IsOpen, "Back press must never dismiss mandatory update popup");
            _app.OpenModal(ModalId.Settings);
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal, "Modals must stay blocked while Force Update is active");
            _app.ApplyForceUpdateEvaluation(new ForceUpdateEvaluation { IsUpdateRequired = false });
            yield return null;
            Assert.IsFalse(_app.IsForceUpdateRequired);
            Assert.IsFalse(_app.ForceUpdateOverlay.IsOpen);
        }

        [UnityTest]
        public IEnumerator OfferModalsAndShop_ShowGetButtonsWithoutCurrencyAmounts()
        {
            // Verify Shop runtime labels and Offer modals display "GET" with zero "$" prices.
            _app.Modals.OpenRenewNoAds();
            yield return null;
            var renewBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_RenewNoAds/RenewCta")?.GetComponent<Button>();
            Assert.IsNotNull(renewBtn);
            Assert.AreEqual("GET", renewBtn.GetComponentInChildren<TextMeshProUGUI>().text);
            foreach (var tmp in _app.Modals.GetComponentsInChildren<TextMeshProUGUI>(true))
                Assert.IsFalse(tmp.text.Contains("$"), $"RenewNoAds must not display currency amount: {tmp.text}");

            _app.Modals.OpenCoinOffer();
            yield return null;
            var chestBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_CoinOffer/BuyChestBtn")?.GetComponent<Button>();
            Assert.IsNotNull(chestBtn);
            Assert.AreEqual("GET", chestBtn.GetComponentInChildren<TextMeshProUGUI>().text);
            foreach (var tmp in _app.Modals.GetComponentsInChildren<TextMeshProUGUI>(true))
                Assert.IsFalse(tmp.text.Contains("$"), $"CoinOffer must not display currency amount: {tmp.text}");

            _app.Modals.OpenDiwaliSpecial();
            yield return null;
            var diwaliBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_DiwaliSpecial/BuyDiwaliBtn")?.GetComponent<Button>();
            Assert.IsNotNull(diwaliBtn);
            Assert.AreEqual("GET", diwaliBtn.GetComponentInChildren<TextMeshProUGUI>().text);
            foreach (var tmp in _app.Modals.GetComponentsInChildren<TextMeshProUGUI>(true))
                Assert.IsFalse(tmp.text.Contains("$"), $"DiwaliSpecial must not display currency amount: {tmp.text}");

            _app.Modals.Close(true);

            foreach (var tmp in _app.ShopView.GetComponentsInChildren<TextMeshProUGUI>(true))
                Assert.IsFalse(tmp.text.Contains("$"), $"ShopScreenView must not display currency amount: {tmp.text}");
        }

        [UnityTest]
        public IEnumerator AllScreensModalsAndRedirects_WorkCleanlyInFreeOnlyLudoraMode()
        {
            _app.Ads = new UnavailableAdService();
            _app.Iap = new UnavailableIapService();
            _app.State.SetLiveOpsEnabled(true);
            _app.ShowScreenImmediate(ScreenId.Lobby);
            _app.RefreshAllViews();
            yield return null;

            string shotDir = System.Environment.GetEnvironmentVariable("LUDOVIBE_QA_SHOT_DIR");
            bool captureShots = !string.IsNullOrEmpty(shotDir);
            if (captureShots) System.IO.Directory.CreateDirectory(shotDir);

            string storeDir = System.Environment.GetEnvironmentVariable("LUDOVIBE_STORE_SHOT_DIR");
            bool captureStore = !string.IsNullOrEmpty(storeDir);
            if (captureStore) System.IO.Directory.CreateDirectory(storeDir);
            var diagToggle = _app.transform.root.Find("PortraitViewport/OnlineDiagToggle")?.gameObject;
            if (diagToggle == null)
            {
                var foundDiag = Object.FindAnyObjectByType<OnlineDiagnosticsOverlay>();
                if (foundDiag != null) diagToggle = foundDiag.transform.Find("OnlineDiagToggle")?.gameObject ?? GameObject.Find("OnlineDiagToggle");
            }
            bool prevDiagActive = diagToggle != null && diagToggle.activeSelf;
            if (captureStore && diagToggle != null) diagToggle.SetActive(false);

            // 1. Lobby branding, hidden legacy L/U/D/O letters, hidden Shop red '!' badge
            var logoVibe = _app.LobbyView.transform.Find("HeroRow/HeroLogo/LogoVibe")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(logoVibe);
            Assert.AreEqual("LUDORA", logoVibe.text, "Lobby hero title must read LUDORA");
            Assert.IsFalse(_app.LobbyView.transform.Find("HeroRow/HeroLogo/Logo_L").gameObject.activeSelf, "Legacy Logo_L must stay hidden");
            var shopNotif = _app.LobbyView.transform.Find("BottomNavWrap/NavTabs/Tab_Shop/ShopNotif")?.gameObject;
            if (shopNotif != null) Assert.IsFalse(shopNotif.activeSelf, "Shop red '!' badge must be hidden in Free-Only v1");
            if (captureShots) CaptureQaShot(shotDir, "01_Lobby_LUDORA.png");
            if (captureStore) CaptureQaShot(storeDir, "01_LUDORA_Lobby.png", 1080, 1920);

            // 2. Auth Welcome Overlay branding + Back press lock in welcome mode + closeable conflict prompt
            _app.OpenAuthLogin(isWelcomeMode: true);
            yield return null;
            var authBrand = _app.AuthOverlay.transform.Find("AuthOverlayBackdrop/AuthPanelHost/AuthSignInCard/AuthHeroLogo/AuthBrandMain")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(authBrand);
            Assert.AreEqual("LUDORA", authBrand.text);
            if (captureShots) CaptureQaShot(shotDir, "02_AuthWelcome_LUDORA.png");
            if (captureStore) CaptureQaShot(storeDir, "06_LUDORA_WelcomeSignIn.png", 1080, 1920);
            _app.HandleBackPress();
            yield return null;
            Assert.IsTrue(_app.AuthOverlay.IsOpen, "Welcome sign-in overlay must not dismiss accidentally on Back before choosing Guest/Google");
            _app.AuthOverlay.ShowConfirmSignOutGuestPrompt();
            yield return null;
            _app.HandleBackPress();
            yield return null;
            Assert.IsFalse(_app.AuthOverlay.IsOpen, "Non-welcome auth confirmation prompt must dismiss cleanly on Back");

            // 3. Shop Free-Only screen -> PlusBox hidden on coin pill -> FreePlayNoticeCard -> BackToLobby redirect
            _app.GoScreen(ScreenId.Shop);
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.Shop, _app.ActiveScreen);
            var shopPlusBox = _app.ShopView.transform.Find("TopBar/CoinPill/PlusBox")?.gameObject;
            if (shopPlusBox != null) Assert.IsFalse(shopPlusBox.activeSelf, "Shop coin pill must hide non-clickable '+' box");
            if (captureShots) CaptureQaShot(shotDir, "03_Shop_FreePlay.png");
            var shopBackPlay = _app.ShopView.transform.Find("ShopScroll/Viewport/Content/FreePlayNoticeCard/FreePlayActions/BackToLobbyBtn")?.GetComponent<Button>();
            Assert.IsNotNull(shopBackPlay);
            shopBackPlay.onClick.Invoke();
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen, "Shop Play-a-Match CTA must redirect cleanly back to Lobby");

            // 4. Inventory Free-Only screen -> Back button redirect to Lobby
            _app.GoScreen(ScreenId.Inventory);
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.Inventory, _app.ActiveScreen);
            if (captureShots) CaptureQaShot(shotDir, "04_Inventory_FreePlay.png");
            if (captureStore) CaptureQaShot(storeDir, "05_LUDORA_Inventory.png", 1080, 1920);
            _app.HandleBackPress();
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen, "Back key from Inventory must redirect cleanly to Lobby");

            // 5. Settings -> Privacy & Terms -> Back to Settings -> Close
            _app.OpenModal(ModalId.Settings);
            yield return null;
            if (captureShots) CaptureQaShot(shotDir, "05_Settings.png");
            var privBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/PrivacyTermsBtn")?.GetComponent<Button>();
            Assert.IsNotNull(privBtn);
            privBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(ModalId.PrivacyLegal, _app.Modals.ActiveModal);
            if (captureShots) CaptureQaShot(shotDir, "06_PrivacyLegal.png");
            _app.Modals.Close(true);

            // 5b. Profile modal Free Play stat (no 'No Ads: 0d') + clean capture
            _app.OpenModal(ModalId.Profile);
            yield return null;
            var profileStats = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Profile/ProfileCard/Stats")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(profileStats);
            Assert.IsFalse(profileStats.text.Contains("No Ads:"), "Free-Only v1 Profile must not display 'No Ads: 0d'");
            StringAssert.Contains("Free Play", profileStats.text);
            if (captureShots) CaptureQaShot(shotDir, "08_Profile.png");
            _app.Modals.Close(true);

            // 6. Online Room Overlay open, z-order front check on ShowAbortModal, and clean Back dismiss
            _app.OpenOnlineLobby();
            yield return null;
            Assert.IsTrue(_app.OnlineOverlay.IsOpen);
            if (captureShots) CaptureQaShot(shotDir, "07_OnlineHome.png");
            if (captureStore) CaptureQaShot(storeDir, "04_LUDORA_OnlineRooms.png", 1080, 1920);
            _app.HandleBackPress();
            yield return null;
            Assert.IsFalse(_app.OnlineOverlay.IsOpen, "Back key must dismiss Online Home cleanly");

            _app.OnlineOverlay.ShowAbortModal("Host left the room.");
            yield return null;
            Assert.AreEqual(_app.OnlineOverlay.transform.parent.childCount - 1, _app.OnlineOverlay.transform.GetSiblingIndex(),
                "ShowAbortModal must bring OnlineRoomOverlay to front sibling so it is never obscured");
            _app.OnlineOverlay.Close();

            // 7. Ludo & Snake gameplay enter -> clean store shots -> Pause on Back -> Leave to Lobby redirect
            _app.QuickStartLudo(4, GameMode.VsComputer);
            yield return null;
            Assert.AreEqual(ScreenId.Ludo, _app.ActiveScreen);
            if (captureStore) CaptureQaShot(storeDir, "02_LUDORA_ClassicLudo.png", 1080, 1920);
            _app.HandleBackPress();
            yield return null;
            Assert.AreEqual(ModalId.Settings, _app.Modals.ActiveModal, "Back during Ludo match must open Pause Settings");
            _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/LeaveBtn").GetComponent<Button>().onClick.Invoke();
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen, "Leaving Ludo match must redirect cleanly to Lobby");

            _app.QuickStartSnake(2);
            yield return null;
            Assert.AreEqual(ScreenId.SnakeLadder, _app.ActiveScreen);
            if (captureStore) CaptureQaShot(storeDir, "03_LUDORA_SnakeAndLadder.png", 1080, 1920);
            _app.HandleBackPress();
            yield return null;
            Assert.AreEqual(ModalId.Settings, _app.Modals.ActiveModal, "Back during Snake match must open Pause Settings");
            _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/LeaveBtn").GetComponent<Button>().onClick.Invoke();
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.Lobby, _app.ActiveScreen, "Leaving Snake match must redirect cleanly to Lobby");

            // 8. Redesigned Floating Bottom Nav displays proper REWARDS / INVENTORY / HOME / SHOP / EVENTS labels
            //    (zero "COMING SOON") and sits cleanly at y = 16 when no native mobile banner is active (zero 74px banner gap).
            var tabLeftLbl = _app.LobbyView.transform.Find("BottomNavWrap/NavTabs/Tab_SoonLeft/Label")?.GetComponent<TextMeshProUGUI>();
            var tabRightLbl = _app.LobbyView.transform.Find("BottomNavWrap/NavTabs/Tab_SoonRight/Label")?.GetComponent<TextMeshProUGUI>();
            Assert.AreEqual("REWARDS", tabLeftLbl?.text);
            Assert.AreEqual("EVENTS", tabRightLbl?.text);
            var navTabsRt = _app.LobbyView.transform.Find("BottomNavWrap/NavTabs") as RectTransform;
            Assert.IsNotNull(navTabsRt);
            Assert.AreEqual(16f, navTabsRt.anchoredPosition.y, 0.5f, "Floating Bottom Nav dock must sit at y=16 without empty 74px banner gap");

            // Safe TabSoonRight redirect in Free-Only v1 (tested last so its toast never overlays gameplay store captures)
            var tabSoonRight = _app.LobbyView.transform.Find("BottomNavWrap/NavTabs/Tab_SoonRight")?.GetComponent<Button>();
            Assert.IsNotNull(tabSoonRight);
            tabSoonRight.onClick.Invoke();
            yield return null;
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal, "TabSoonRight in Free-Only v1 must not open blocked IAP modal");
            if (captureStore && diagToggle != null) diagToggle.SetActive(prevDiagActive);
        }

        [UnityTest]
        public IEnumerator SnakeWinOnTile100_TokenStaysAtTile100_NeverDriftsBackTo99()
        {
            var cfg = new MatchSetupConfig
            {
                Mode = GameMode.SnakeLadder,
                PlayerCount = 2,
                HumanColor = PlayerColor.Red,
                IsPractice = true
            };
            _app.StartConfiguredMatch(cfg);
            yield return WaitForFade();

            _app.SnakeView.Engine.Players[0].Tile = 99;
            _app.SnakeView.RefreshVisuals(instant: true);
            yield return null;

            Vector2 pos99 = _app.SnakeView.GetPlayerTokenVisualPosition(0);

            // Roll exact 1 from tile 99 -> lands on tile 100 and wins!
            _app.SnakeView.TriggerHumanRoll(forcedValue: 1);

            float timeout = Time.realtimeSinceStartup + 5.0f;
            while (_app.Modals.ActiveModal != ModalId.Victory && Time.realtimeSinceStartup < timeout)
                yield return null;

            Assert.AreEqual(ModalId.Victory, _app.Modals.ActiveModal, "Landing on tile 100 must open Victory modal");
            Assert.AreEqual(100, _app.SnakeView.Engine.Players[0].Tile, "Winner logical tile must remain 100");

            // Let several extra frames run to ensure Update() NEVER pulls the token back toward 99
            for (int f = 0; f < 10; f++) yield return null;

            Vector2 finalVisualPos = _app.SnakeView.GetPlayerTokenVisualPosition(0);
            Vector2 expectedPos100 = _app.SnakeView.GetExpectedPlayerLocalPos(0);
            Assert.LessOrEqual(Vector2.Distance(finalVisualPos, expectedPos100), 1.5f,
                $"Winning token drifted off Tile 100! visual={finalVisualPos}, expected100={expectedPos100}, old99={pos99}");
            Assert.Greater(Vector2.Distance(finalVisualPos, pos99), 50f,
                "Winning token must stay at Tile 100 and never slide back to Tile 99");
        }

        [UnityTest]
        public IEnumerator FourSeatSideDice_MovesToActivePlayerCorner_InLudoAndSnake_AndFullScreenExpandsOn20x9()
        {
            _app.Ads = new UnavailableAdService();
            _app.Iap = new UnavailableIapService();
            string shotDir = System.Environment.GetEnvironmentVariable("LUDOVIBE_DICE_SHOT_DIR");
            bool captureShots = !string.IsNullOrEmpty(shotDir);
            if (captureShots) System.IO.Directory.CreateDirectory(shotDir);

            // Hide dev NET DBG pill during visual capture
            var foundDiag = Object.FindAnyObjectByType<OnlineDiagnosticsOverlay>();
            var diagToggle = foundDiag != null ? GameObject.Find("OnlineDiagToggle") : null;
            bool prevDiag = diagToggle != null && diagToggle.activeSelf;
            if (captureShots && diagToggle != null) diagToggle.SetActive(false);

            // 1. Classic Ludo 4-player Pass & Play: all 4 side dice docks visible, dice moves to each player's corner on their turn
            _app.QuickStartLudo(4, GameMode.LocalMultiplayer);
            yield return null;
            Canvas.ForceUpdateCanvases();

            var ludoDice = _app.LudoView.transform.Find("BottomAvatarsRow/DiceButton") as RectTransform;
            var ludoBoard = _app.LudoView.transform.Find("BoardOuterFrame") as RectTransform;
            Assert.IsNotNull(ludoDice);
            Assert.IsNotNull(ludoBoard);

            var dockRed = _app.LudoView.GetSeatDiceDock(PlayerColor.Red);
            var dockGreen = _app.LudoView.GetSeatDiceDock(PlayerColor.Green);
            var dockYellow = _app.LudoView.GetSeatDiceDock(PlayerColor.Yellow);
            var dockBlue = _app.LudoView.GetSeatDiceDock(PlayerColor.Blue);
            Assert.IsNotNull(dockRed); Assert.IsTrue(dockRed.gameObject.activeSelf);
            Assert.IsNotNull(dockGreen); Assert.IsTrue(dockGreen.gameObject.activeSelf);
            Assert.IsNotNull(dockYellow); Assert.IsTrue(dockYellow.gameObject.activeSelf);
            Assert.IsNotNull(dockBlue); Assert.IsTrue(dockBlue.gameObject.activeSelf);

            Assert.AreEqual(PlayerColor.Red, _app.LudoView.ActiveDiceSeat);
            Assert.Less(Vector2.Distance(ludoDice.position, dockRed.position), 2f, "Red turn dice must dock beside Bottom-Left Red avatar");
            if (captureShots) CaptureQaShot(shotDir, "01_Ludo_RedTurn_BL.png", 540, 960);

            // Roll 2 on Red (all tokens in yard -> Red's dice tumbles beside Red, then moves to Green Top-Left once animation settles)
            _app.LudoView.TriggerHumanRoll(2);
            float deadline = Time.realtimeSinceStartup + 8f;
            while ((!_app.LudoView.CanAcceptRollInput || _app.LudoView.Engine.CurrentPlayer.Color == PlayerColor.Red) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.AreEqual(PlayerColor.Green, _app.LudoView.Engine.CurrentPlayer.Color);
            Assert.AreEqual(PlayerColor.Green, _app.LudoView.ActiveDiceSeat);
            Assert.Less(Vector2.Distance(ludoDice.position, dockGreen.position), 2f, "Green turn dice must move beside Top-Left Green avatar");
            Assert.Greater(ludoDice.position.y, ludoBoard.position.y, "Top-Left dice must render above board center");
            if (captureShots) CaptureQaShot(shotDir, "02_Ludo_GreenTurn_TL.png", 540, 960);

            // Roll 3 on Green -> Green's dice tumbles beside Green TL, then moves to Yellow Top-Right
            _app.LudoView.TriggerHumanRoll(3);
            deadline = Time.realtimeSinceStartup + 8f;
            while ((!_app.LudoView.CanAcceptRollInput || _app.LudoView.Engine.CurrentPlayer.Color == PlayerColor.Green) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.AreEqual(PlayerColor.Yellow, _app.LudoView.Engine.CurrentPlayer.Color);
            Assert.AreEqual(PlayerColor.Yellow, _app.LudoView.ActiveDiceSeat);
            Assert.Less(Vector2.Distance(ludoDice.position, dockYellow.position), 2f, "Yellow turn dice must move beside Top-Right Yellow avatar");
            if (captureShots) CaptureQaShot(shotDir, "03_Ludo_YellowTurn_TR.png", 540, 960);

            // Verify 20:9 full-screen tall phone expansion (1080x2400 with 96px top punch-hole & 64px bottom gesture bar)
            var fitter = _app.PortraitViewport.GetComponent<SafeAreaViewportFitter>();
            Assert.IsNotNull(fitter);
            fitter.enabled = false;
            fitter.ApplyForResolution(1080, 2400, new Rect(0, 64, 1080, 2400 - 96 - 64), force: true);
            yield return null;
            Assert.IsTrue(fitter.CurrentLayout.IsFullScreenPortrait);
            Assert.AreEqual(2400f, _app.PortraitViewport.sizeDelta.y, 0.5f, "Tall 20:9 phone must expand PortraitViewport full height");
            Canvas.ForceUpdateCanvases();
            if (captureShots) CaptureQaShot(shotDir, "04_Ludo_20x9_FullScreen.png", 540, 1200);

            // Restore native test resolution layout
            fitter.enabled = true;
            fitter.Apply(force: true);
            yield return null;

            // 2. Snake & Ladder 4-player Pass & Play: all 4 side dice docks visible, dice moves to Seat 1 (TL) on Seat 1's turn
            _app.LudoView.StopMatch();
            _app.ShowScreenImmediate(ScreenId.SnakeLadder);
            _app.SnakeView.StartMatch(4, vsAi: false, entryFee: 0, isPractice: true);
            yield return null;
            Canvas.ForceUpdateCanvases();

            var snakeDice = _app.SnakeView.transform.Find("BottomAvatarsRow/SnakeDiceButton") as RectTransform;
            var dock0 = _app.SnakeView.GetSeatDiceDock(0);
            var dock1 = _app.SnakeView.GetSeatDiceDock(1);
            var dock2 = _app.SnakeView.GetSeatDiceDock(2);
            var dock3 = _app.SnakeView.GetSeatDiceDock(3);
            Assert.IsNotNull(snakeDice);
            Assert.IsTrue(dock0.gameObject.activeSelf && dock1.gameObject.activeSelf && dock2.gameObject.activeSelf && dock3.gameObject.activeSelf);
            Assert.AreEqual(0, _app.SnakeView.ActiveDiceSeatIndex);
            Assert.Less(Vector2.Distance(snakeDice.position, dock0.position), 2f, "Snake Seat 0 turn dice must dock beside Bottom-Left avatar");
            if (captureShots) CaptureQaShot(shotDir, "05_Snake_Seat0_BL.png", 540, 960);

            _app.SnakeView.TriggerHumanRoll(2);
            deadline = Time.realtimeSinceStartup + 8f;
            while ((!_app.SnakeView.CanAcceptRollInput || _app.SnakeView.Engine.TurnIndex == 0) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.AreEqual(1, _app.SnakeView.Engine.TurnIndex);
            Assert.AreEqual(1, _app.SnakeView.ActiveDiceSeatIndex);
            Assert.Less(Vector2.Distance(snakeDice.position, dock1.position), 2f, "Snake Seat 1 turn dice must move beside Top-Left avatar");
            if (captureShots) CaptureQaShot(shotDir, "06_Snake_Seat1_TL.png", 540, 960);

            if (captureShots && diagToggle != null) diagToggle.SetActive(prevDiag);
            _app.LeaveActiveMatchToLobby();
            yield return WaitForFade();
        }

        [UnityTest]
        public IEnumerator MusicStyles_AllThreeStereoStylesGenerateValidLoops_AndSwitchCleanlyFromSettings()
        {
            var sfx = SfxManager.Instance;
            Assert.IsNotNull(sfx);
            Assert.AreEqual(MusicStyle.RoyalFiesta, sfx.CurrentMusicStyle);

            void AssertCurrentClipsValidStereo()
            {
                foreach (MusicTrack track in System.Enum.GetValues(typeof(MusicTrack)))
                {
                    var clip = sfx.GetMusicClip(track);
                    Assert.IsNotNull(clip, $"Missing clip for {sfx.CurrentMusicStyle}/{track}");
                    Assert.AreEqual(2, clip.channels, $"Expected stereo music clip for {sfx.CurrentMusicStyle}/{track}");
                    Assert.Greater(clip.length, 10f, $"Expected full 8-bar loop (>10s) for {sfx.CurrentMusicStyle}/{track}");

                    var probe = new float[2048];
                    clip.GetData(probe, 0);
                    float maxAmp = 0f;
                    for (int i = 0; i < probe.Length; i++)
                        if (Mathf.Abs(probe[i]) > maxAmp) maxAmp = Mathf.Abs(probe[i]);
                    Assert.Greater(maxAmp, 0.02f, $"Audio buffer appears silent for {sfx.CurrentMusicStyle}/{track}");
                }
            }

            AssertCurrentClipsValidStereo();

            _app.OpenModal(ModalId.Settings);
            yield return null;
            Assert.AreEqual(ModalId.Settings, _app.Modals.ActiveModal);

            var nextBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/MusicStyleRow/MusicNextBtn")?.GetComponent<Button>();
            Assert.IsNotNull(nextBtn, "Settings must include MusicNextBtn");
            nextBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(MusicStyle.FestiveRhythm, sfx.CurrentMusicStyle);
            Assert.AreEqual((int)MusicStyle.FestiveRhythm, _app.State.Data.MusicStyleIndex);
            AssertCurrentClipsValidStereo();

            nextBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/MusicStyleRow/MusicNextBtn")?.GetComponent<Button>();
            nextBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(MusicStyle.VelvetLounge, sfx.CurrentMusicStyle);
            Assert.AreEqual((int)MusicStyle.VelvetLounge, _app.State.Data.MusicStyleIndex);
            AssertCurrentClipsValidStereo();

            nextBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/MusicStyleRow/MusicNextBtn")?.GetComponent<Button>();
            nextBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(MusicStyle.RoyalFiesta, sfx.CurrentMusicStyle);

            _app.Modals.Close(true);
        }

        [UnityTest]
        public IEnumerator SettingsCountryLanguagePicker_FiltersRegions_SwitchesLanguageLive_AndPersists()
        {
            string shotDir = System.Environment.GetEnvironmentVariable("LUDORA_LANG_QA_DIR");
            bool captureShots = !string.IsNullOrWhiteSpace(shotDir);
            if (captureShots) System.IO.Directory.CreateDirectory(shotDir);

            // 0. Capture clean unoccluded Lobby Homepage first
            yield return null;
            if (captureShots) CaptureQaShot(shotDir, "00_Lobby_Clean_NewUI.png", 540, 960);

            // 1. Open Settings and verify Language row
            _app.OpenModal(ModalId.Settings);
            yield return null;
            Assert.AreEqual(ModalId.Settings, _app.Modals.ActiveModal);
            var langBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Settings/SettingsCard/LanguageRow/LanguageChangeBtn")?.GetComponent<Button>();
            Assert.IsNotNull(langBtn, "Settings must show LanguageChangeBtn");
            if (captureShots) CaptureQaShot(shotDir, "01_Settings_EN.png", 540, 960);

            // 2. Open Country-Wise Language Picker
            langBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual(ModalId.LanguagePicker, _app.Modals.ActiveModal);
            if (captureShots) CaptureQaShot(shotDir, "02_LangPicker_All.png", 540, 960);

            // 2b. Check ASIA region (Japanese, Korean, Chinese, Thai, Vietnamese, Indonesian, etc.)
            var asiaFilter = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_LanguagePicker/LangCard/RegionFilterRow/Region_Asia")?.GetComponent<Button>();
            Assert.IsNotNull(asiaFilter);
            asiaFilter.onClick.Invoke();
            yield return null;
            if (captureShots) CaptureQaShot(shotDir, "02b_LangPicker_Asia.png", 540, 960);

            // 3. Filter to INDIA region and select India (Hindi)
            var indiaFilter = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_LanguagePicker/LangCard/RegionFilterRow/Region_India")?.GetComponent<Button>();
            Assert.IsNotNull(indiaFilter);
            indiaFilter.onClick.Invoke();
            yield return null;
            Assert.IsNotNull(_app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_LanguagePicker/LangCard/LangScroll/Viewport/Content/Lang_hi"));
            Assert.IsNotNull(_app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_LanguagePicker/LangCard/LangScroll/Viewport/Content/Lang_gu"));
            if (captureShots) CaptureQaShot(shotDir, "03_LangPicker_India.png", 540, 960);

            var hiBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_LanguagePicker/LangCard/LangScroll/Viewport/Content/Lang_hi")?.GetComponent<Button>();
            hiBtn.onClick.Invoke();
            yield return null;

            Assert.AreEqual("hi", _app.State.CurrentLanguageCode);
            Assert.AreEqual("hi", LocalizationManager.CurrentCode);
            Assert.AreEqual(ModalId.Settings, _app.Modals.ActiveModal);
            if (captureShots) CaptureQaShot(shotDir, "04_Settings_Hindi.png", 540, 960);

            _app.Modals.Close(true);
            yield return null;
            var aiTitleHi = _app.LobbyView.transform.Find("ModesGrid/ModeVsAI/Title")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(aiTitleHi);
            Assert.AreNotEqual("Vs Computer", aiTitleHi.text, "Lobby mode cards must translate immediately on language change");
            if (captureShots) CaptureQaShot(shotDir, "05_Lobby_Hindi.png", 540, 960);

            // 4. Switch to Spain (Spanish) and verify Lobby updates live
            _app.SetLanguage("es");
            yield return null;
            Assert.AreEqual("vs Ordenador", aiTitleHi.text);
            if (captureShots) CaptureQaShot(shotDir, "06_Lobby_Spanish.png", 540, 960);

            // 5. Switch to UAE (Arabic RTL) and verify live UI update
            _app.SetLanguage("ar-AE");
            yield return null;
            Assert.AreNotEqual("vs Ordenador", aiTitleHi.text);
            if (captureShots) CaptureQaShot(shotDir, "07_Lobby_Arabic.png", 540, 960);

            // 6. Switch back to English and verify exact default strings restored
            _app.SetLanguage("en");
            yield return null;
            Assert.AreEqual("Vs Computer", aiTitleHi.text);
            if (captureShots) CaptureQaShot(shotDir, "08_Lobby_English_NewUI.png", 540, 960);
        }

        [UnityTest]
        public IEnumerator SnakePassPlayToggle_VictoryLayout_ShopPlusAndLanguageRegion_HaveZeroBugs()
        {
            // 1. Snake & Ladder MatchSetup exposes VS COMPUTER / PASS & PLAY toggle and launches 2 Human players when Pass & Play is selected
            _app.OpenSetup(GameMode.SnakeLadder);
            yield return null;
            Assert.AreEqual(ModalId.MatchSetup, _app.Modals.ActiveModal);
            Assert.IsTrue(_app.SetupConfig.SnakeVsAi, "Snake & Ladder defaults to VS COMPUTER for backward compatibility");

            var ppBtn = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_MatchSetup/SetupCard/SnakeOpponentRow/SnakePassPlayBtn")?.GetComponent<Button>();
            Assert.IsNotNull(ppBtn, "Snake & Ladder setup must expose PASS & PLAY opponent button");
            ppBtn.onClick.Invoke();
            yield return null;
            Assert.IsFalse(_app.SetupConfig.SnakeVsAi, "Tapping PASS & PLAY must switch SnakeVsAi to false");

            _app.StartConfiguredMatch(_app.SetupConfig);
            yield return WaitForFade();
            Assert.AreEqual(ScreenId.SnakeLadder, _app.ActiveScreen);
            Assert.IsFalse(_app.SnakeView.Engine.LastVsAi, "Started Snake & Ladder match must honor PASS & PLAY mode");
            Assert.AreEqual(2, _app.SnakeView.Engine.Players.Count);
            Assert.IsTrue(_app.SnakeView.Engine.Players[0].IsHuman && !_app.SnakeView.Engine.Players[0].IsBot);
            Assert.IsTrue(_app.SnakeView.Engine.Players[1].IsHuman && !_app.SnakeView.Engine.Players[1].IsBot);

            // Reset SnakeVsAi back to default true and test 2-player Victory Podium compact VLG layout
            _app.SetupConfig.SnakeVsAi = true;
            var rankings = _app.SnakeView.Engine.BuildFinalRankings();
            _app.Modals.OpenVictory(GameMode.SnakeLadder, rankings, 0, _app.ActiveMatchId);
            yield return null;
            var vlg = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_Victory/VictoryCard/PodiumList")?.GetComponent<VerticalLayoutGroup>();
            Assert.IsNotNull(vlg);
            Assert.IsFalse(vlg.childForceExpandHeight, "Victory podium VerticalLayoutGroup must not stretch 2-player rows apart with a blank middle gap");
            _app.Modals.Close(true);

            // 2. Shop StarterPack '+' sign is sized generously with Overflow so it is never clipped invisible
            _app.ShowScreenImmediate(ScreenId.Shop);
            _app.RefreshAllViews();
            yield return null;
            var plusTxt = _app.ShopView.transform.Find("ShopScroll/Viewport/Content/StarterPackBanner/Plus")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(plusTxt);
            Assert.AreEqual(TextOverflowModes.Overflow, plusTxt.overflowMode);
            Assert.GreaterOrEqual(plusTxt.rectTransform.sizeDelta.y, 80f);

            // 3. Language Picker AMERICAS pill fits with zero text truncation
            _app.OpenModal(ModalId.LanguagePicker);
            yield return null;
            var americasTxt = _app.Modals.transform.Find("ModalBackdrop/ModalHost/Modal_LanguagePicker/LangCard/RegionFilterRow/Region_Americas/Label")?.GetComponent<TextMeshProUGUI>();
            Assert.IsNotNull(americasTxt);
            Canvas.ForceUpdateCanvases();
            americasTxt.ForceMeshUpdate();
            Assert.IsFalse(americasTxt.isTextTruncated, "AMERICAS region button text must not truncate");
            Assert.LessOrEqual(americasTxt.preferredWidth, americasTxt.rectTransform.rect.width + 8f, "AMERICAS label must fit inside its button rect");
            _app.Modals.Close(true);
        }

        private static void CaptureQaShot(string dir, string fileName, int w = 540, int h = 960)
        {
            var cam = Camera.main ?? Object.FindAnyObjectByType<Camera>();
            if (cam == null) return;
            Canvas.ForceUpdateCanvases();
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, fileName), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
