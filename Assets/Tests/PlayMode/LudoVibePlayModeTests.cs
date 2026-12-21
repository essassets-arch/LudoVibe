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

        private LudoVibeApp _app;
        private bool _hadPriorSave;
        private string _priorSaveJson;
        private bool _hadPriorRecovery;
        private string _priorRecoveryJson;

        [UnitySetUp]
        public IEnumerator LoadMainScene()
        {
            // Preserve any existing developer PlayerPrefs save so tests never overwrite real player data
            _hadPriorSave = PlayerPrefs.HasKey(SaveKey);
            _priorSaveJson = _hadPriorSave ? PlayerPrefs.GetString(SaveKey) : string.Empty;
            _hadPriorRecovery = PlayerPrefs.HasKey(RecoveryKey);
            _priorRecoveryJson = _hadPriorRecovery ? PlayerPrefs.GetString(RecoveryKey) : string.Empty;

            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.DeleteKey(RecoveryKey);
            PlayerPrefs.Save();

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
            _app.State.Data.OwnedTokens = new List<string> { "pin", "pawn" };
            _app.State.Data.OwnedDice = new List<string> { "white" };
            _app.State.Data.EquippedToken = "pin";
            _app.State.Data.EquippedDice = "white";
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
            _app.ClaimMatchSetupBonusCoins();
            yield return null;

            Assert.AreEqual(startCoins, _app.State.Data.Coins, "Unavailable providers must never grant coins");
            Assert.IsFalse(_app.State.IsNoAdsActive, "Unavailable providers must never grant No-Ads");
            Assert.AreEqual(0, _app.State.Data.NoAdsAdProgress, "Unavailable ad provider must never advance ad progress");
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

            // 8. Safe TabSoonRight redirect in Free-Only v1 (tested last so its toast never overlays gameplay store captures)
            var tabSoonRight = _app.LobbyView.transform.Find("BottomNavWrap/NavTabs/Tab_SoonRight")?.GetComponent<Button>();
            Assert.IsNotNull(tabSoonRight);
            tabSoonRight.onClick.Invoke();
            yield return null;
            Assert.AreEqual(ModalId.None, _app.Modals.ActiveModal, "TabSoonRight in Free-Only v1 must not open blocked IAP modal");
            if (captureStore && diagToggle != null) diagToggle.SetActive(prevDiagActive);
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
