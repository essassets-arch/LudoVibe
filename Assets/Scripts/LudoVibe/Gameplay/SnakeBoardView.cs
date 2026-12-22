using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Interactive 10x10 Snake & Ladder gameplay screen matching ludo.html 1:1: gold-framed rounded pink/cream board,
    /// golden crown Finish tile 100, wooden ladders & spotted snakes overlay, tactile dice beside bottom-left avatar,
    /// and inline quick pawn switcher pill bar.
    /// </summary>
    public sealed class SnakeBoardView : MonoBehaviour
    {
        private LudoVibeApp _app;
        private readonly SnakeLadderEngine _engine = new SnakeLadderEngine();

        [SerializeField] private TopBarRefs _topBar;
        [SerializeField] private TextMeshProUGUI _statusPill;
        [SerializeField] private UnityEngine.UI.Image _diceWrapImg;
        [SerializeField] private UnityEngine.UI.Button _diceBtn;
        [SerializeField] private UnityEngine.UI.Image _diceFaceImg;
        [SerializeField] private RectTransform _diceRect;
        [SerializeField] private RectTransform _tokensLayer;
        [SerializeField] private RectTransform _pfxHost;
        [SerializeField] private UiParticleBurst _particles;
        [SerializeField] private CanvasGroup[] _seatGroups = new CanvasGroup[4];
        [SerializeField] private UnityEngine.UI.Image[] _seatAvatars = new UnityEngine.UI.Image[4];
        [SerializeField] private RectTransform[] _seatRings = new RectTransform[4];
        [SerializeField] private UnityEngine.UI.Button[] _quickSkinButtons = new UnityEngine.UI.Button[4];
        [SerializeField] private UnityEngine.UI.Image[] _quickSkinHighlights = new UnityEngine.UI.Image[4];

        private readonly List<RectTransform> _playerTokens = new List<RectTransform>(4);
        private readonly List<UnityEngine.UI.Image> _playerTokenImgs = new List<UnityEngine.UI.Image>(4);
        private readonly string[] _quickSkinIds = { "pin", "pawn", "balloon", "heart" };
        private readonly GameCommandValidator _validator = new GameCommandValidator();
        private readonly TurnTimerManager _turnTimer = new TurnTimerManager();

        private Coroutine _turnRoutine;
        private bool _isAnimating;
        private bool _dicePulsing;
        private bool _diceTumbling;
        private int _animatingPlayerIdx = -1;
        private int _lastWarnSec = -1;
        private readonly List<Vector2> _playerTargetPositions = new List<Vector2>(4);
        private readonly List<float> _playerTargetScales = new List<float>(4);
        private readonly RectTransform[] _seatDiceDocks = new RectTransform[4];
        private readonly GameObject[] _seatDiceIdleIcons = new GameObject[4];
        private int _activeDiceSeatIdx;
        private bool _fourSeatDiceLayoutReady;

        public SnakeLadderEngine Engine => _engine;
        public TurnTimerManager TurnTimer => _turnTimer;

        public bool CanAcceptRollInput =>
            _app != null && _app.RunState == GameRunState.Playing && _app.Modals.ActiveModal == ModalId.None &&
            !_isAnimating && !_diceTumbling && _engine.IsActive && !_engine.IsBusy &&
            _engine.CurrentPlayer != null && !_engine.CurrentPlayer.IsBot;

        public void Build(RectTransform parent)
        {
            var (c, m, e) = Palette.GetArenaGradient(ArenaTheme.Emerald);
            var bg = UiKit.CreateImage("SnakeBg", parent, LudoArtFactory.GetRadialBgSprite("bg_arena_Emerald", c, m, e), Color.white);
            UiKit.StretchFill(bg.rectTransform);
            UiKit.CreatePatternBackground(parent);

            _topBar = UiKit.CreateTopBar(parent, showBack: true, showSettings: true);

            // Top Row (Seat 1 TL, Status Pill Center, Seat 2 TR)
            var topRow = UiKit.CreateRect("TopAvatarsRow", parent);
            UiKit.SetAnchor(topRow, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0f, -152f), new Vector2(-56f, 168f));
            BuildSeat(topRow, 1, new Vector2(0, 0.5f), new Vector2(82f, 0f));
            BuildSeat(topRow, 2, new Vector2(1, 0.5f), new Vector2(-82f, 0f));

            var pillBg = UiKit.CreatePanel("StatusPill", topRow, "coin_pill", false);
            UiKit.SetAnchor(pillBg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(548f, 74f));
            _statusPill = UiKit.CreateText("StatusTxt", pillBg.transform, "Your Turn — Tap Dice!", 27f, Palette.Hex("#FFE878"), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.StretchFill(_statusPill.rectTransform, 14f, 14f, 4f, 6f);

            // Royal Carved Mahogany & Gold Framed 10x10 Snake & Ladder Board
            var boardOuter = UiKit.CreateImage("SnakeBoardFrame", parent,
                LudoArtFactory.GetSnakeBoardFrameSprite(),
                Color.white, false, UnityEngine.UI.Image.Type.Sliced);
            UiKit.SetAnchor(boardOuter.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 32f), new Vector2(1012f, 1012f));

            var boardClip = UiKit.CreateImage("SnakeBoardInner", boardOuter.transform, LudoArtFactory.GetRoundedMaskSprite(18f), Color.white, false, UnityEngine.UI.Image.Type.Sliced);
            UiKit.StretchFill(boardClip.rectTransform, 12f, 12f, 12f, 12f);
            var mask = boardClip.gameObject.AddComponent<UnityEngine.UI.Mask>();
            mask.showMaskGraphic = true;
            RectTransform boardInner = boardClip.rectTransform;

            Build10x10Grid(boardInner);

            var artOverlay = UiKit.CreateImage("SnakeLadderArt", boardInner, LudoArtFactory.GetSnakeBoardOverlaySprite(), Color.white);
            UiKit.StretchFill(artOverlay.rectTransform);

            _tokensLayer = UiKit.CreateRect("SnakeTokensLayer", boardOuter.transform);
            UiKit.StretchFill(_tokensLayer, 12f, 12f, 12f, 12f);

            _pfxHost = UiKit.CreateRect("SnakePfxLayer", boardOuter.transform);
            UiKit.StretchFill(_pfxHost, 12f, 12f, 12f, 12f);
            _particles = _pfxHost.gameObject.AddComponent<UiParticleBurst>();

            // Bottom Row (Seat 0 BL + Dice IMMEDIATELY BESIDE IT, Seat 3 BR — exact ludo.html!)
            var botRow = UiKit.CreateRect("BottomAvatarsRow", parent);
            UiKit.SetAnchor(botRow, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 220f), new Vector2(-56f, 176f));
            BuildSeat(botRow, 0, new Vector2(0, 0.5f), new Vector2(82f, 0f));
            BuildSeat(botRow, 3, new Vector2(1, 0.5f), new Vector2(-82f, 0f));

            _diceWrapImg = UiKit.CreatePanel("SnakeDiceButton", botRow, "dice_slot_ready", true);
            _diceRect = _diceWrapImg.rectTransform;
            UiKit.SetAnchor(_diceRect, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(262f, 0f), new Vector2(148f, 148f));
            _diceBtn = _diceWrapImg.gameObject.AddComponent<UnityEngine.UI.Button>();
            _diceBtn.targetGraphic = _diceWrapImg;
            _diceWrapImg.gameObject.AddComponent<UiButtonJuice>();

            _diceFaceImg = UiKit.CreateImage("DiceFace", _diceWrapImg.transform, LudoArtFactory.GetDiceSprite("white", 6), Color.white);
            UiKit.StretchFill(_diceFaceImg.rectTransform, 14f, 14f, 14f, 14f);

            // Inline Quick Pawn Switcher Bar (exact ludo.html .quick-pill)
            var quickBar = UiKit.CreateImage("QuickSkinBar", parent,
                LudoArtFactory.GetRoundedPanelSprite("quick_pill_bg", Palette.Hex("#051028", 0.66f), Palette.Hex("#040D20", 0.72f), new Color(1f, 1f, 1f, 0.22f), 22f, 2f, 0f, default, false),
                Color.white, false, UnityEngine.UI.Image.Type.Sliced);
            UiKit.SetAnchor(quickBar.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0f, 76f), new Vector2(468f, 106f));
            var hlg = quickBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 18f;
            hlg.padding = new RectOffset(22, 22, 12, 12);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _quickSkinButtons = new UnityEngine.UI.Button[_quickSkinIds.Length];
            _quickSkinHighlights = new UnityEngine.UI.Image[_quickSkinIds.Length];
            for (int i = 0; i < _quickSkinIds.Length; i++)
            {
                string skinId = _quickSkinIds[i];
                var btn = UiKit.CreateGlossyButton($"QuickSkin_{skinId}", quickBar.transform, string.Empty, i == 0 ? "dice_slot_ready" : "dark", 20f, null);
                _quickSkinButtons[i] = btn;
                _quickSkinHighlights[i] = btn.GetComponent<UnityEngine.UI.Image>();
                var ic = UiKit.CreateImage("Ic", btn.transform, LudoArtFactory.GetTokenSprite(skinId, SnakeLadderEngine.SeatColors[i]), Color.white);
                UiKit.StretchFill(ic.rectTransform, 10f, 10f, 8f, 10f);
                ic.preserveAspect = true;
            }
        }

        public void BindRuntime(LudoVibeApp app)
        {
            _app = app;

            if (_particles != null && _particles.PoolSize == 0 && _pfxHost != null)
                _particles.Initialize(_pfxHost, 48);

            UiKit.BindTopBar(
                _topBar,
                onBack: () => _app.OpenPauseSettings(),
                onProfileClick: null,
                onCoinClick: () => _app.ShowToast(_engine.LastIsPractice
                    ? "Practice match: no coins won or lost."
                    : $"Snake & Ladder Pot: {_engine.PotPrize:N0} Coins!"),
                onSettingsClick: () => _app.OpenPauseSettings());

            if (_diceBtn != null)
            {
                _diceBtn.onClick.RemoveAllListeners();
                _diceBtn.onClick.AddListener(OnDiceClicked);
            }

            // Disable UiButtonJuice on DiceButton at runtime so it never fights dice pulse/shuffle scale
            if (_diceWrapImg != null)
            {
                var juice = _diceWrapImg.GetComponent<UiButtonJuice>();
                if (juice != null) juice.enabled = false;
            }

            EnsureFourSeatDiceLayout();
            ApplyUpgradedBoardVisuals();

            _turnTimer.OnTurnExpired -= OnHumanTurnTimedOut;
            _turnTimer.OnTurnExpired += OnHumanTurnTimedOut;

            if (_quickSkinButtons != null)
            {
                for (int i = 0; i < _quickSkinButtons.Length && i < _quickSkinIds.Length; i++)
                {
                    string capturedSkin = _quickSkinIds[i];
                    UiKit.BindButton(_quickSkinButtons[i], () => SwitchQuickSkin(capturedSkin));
                }
            }
        }

        private void BuildSeat(RectTransform parent, int idx, Vector2 anchor, Vector2 pos)
        {
            var seatRt = UiKit.CreateRect($"SnakeSeat_{idx}", parent);
            UiKit.SetAnchor(seatRt, anchor, anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(160f, 160f));
            _seatGroups[idx] = seatRt.gameObject.AddComponent<CanvasGroup>();

            var ring = UiKit.CreateImage("TurnRing", seatRt, LudoArtFactory.GetTurnRingSprite(), Palette.GoldBright);
            UiKit.StretchFill(ring.rectTransform, -14f, -14f, -14f, -14f);
            ring.gameObject.SetActive(false);
            _seatRings[idx] = ring.rectTransform;

            var av = UiKit.CreateImage("Avatar", seatRt, LudoArtFactory.GetAvatarSprite(idx, true), Color.white);
            UiKit.StretchFill(av.rectTransform, 6f, 6f, 6f, 6f);
            _seatAvatars[idx] = av;
        }

        private static readonly Color[] RoyalTilePalette =
        {
            Palette.Hex("#FFFDF4"), // Warm Sunlit Ivory
            Palette.Hex("#D8EEFF"), // Soft Sky Mist
            Palette.Hex("#FFF0C4"), // Warm Honey Cream
            Palette.Hex("#D7F5DF"), // Soft Meadow Mint
            Palette.Hex("#FFE2DE")  // Soft Coral Blush
        };

        private static Color GetRoyalBoardTileColor(int tileNum, int gridRow, int gridCol)
        {
            if (tileNum == 100) return Palette.Hex("#FFD43B");
            if (tileNum == 1)   return Palette.Hex("#D2F7DF");
            // Harmonious stepped 5-color jewel-pastel board pattern (keeps snakes, ladders & pawns crisp!)
            int bandIdx = (gridRow * 2 + gridCol) % RoyalTilePalette.Length;
            return RoyalTilePalette[bandIdx];
        }

        private void Build10x10Grid(RectTransform parent)
        {
            var gridRt = UiKit.CreateRect("Grid10x10", parent);
            UiKit.StretchFill(gridRt);
            var glg = gridRt.gameObject.AddComponent<UnityEngine.UI.GridLayoutGroup>();
            glg.constraint = UnityEngine.UI.GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 10;
            glg.cellSize = new Vector2(98.8f, 98.8f);
            glg.spacing = Vector2.zero;

            for (int r = 0; r < 10; r++)
            {
                int rowFromBot = 9 - r;
                for (int c = 0; c < 10; c++)
                {
                    int num = (rowFromBot % 2 == 0) ? (rowFromBot * 10 + c + 1) : (rowFromBot * 10 + (10 - c));

                    var border = UiKit.CreateImage($"SC_{num}", gridRt, null, Palette.Hex("#9B6B38", 0.36f));
                    Color bgCol = GetRoyalBoardTileColor(num, r, c);
                    var fill = UiKit.CreateImage("Fill", border.transform, null, bgCol);
                    UiKit.StretchFill(fill.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);

                    StyleBoardCellContents(fill.transform, num, rowFromBot, c);
                }
            }
        }

        /// <summary>
        /// Upgrades the baked Snake &amp; Ladder board frame, 10x10 royal pastel-jewel tiles, readable top-left numbers,
        /// Start/Finish highlights, subtle flow arrows, and 1024px illustrated overlay at runtime with zero Main.unity edits.
        /// </summary>
        private void ApplyUpgradedBoardVisuals()
        {
            var frameImg = transform.Find("SnakeBoardFrame")?.GetComponent<UnityEngine.UI.Image>();
            if (frameImg != null)
            {
                frameImg.sprite = LudoArtFactory.GetSnakeBoardFrameSprite();
                frameImg.type = UnityEngine.UI.Image.Type.Sliced;
            }

            var artImg = transform.Find("SnakeBoardFrame/SnakeBoardInner/SnakeLadderArt")?.GetComponent<UnityEngine.UI.Image>();
            if (artImg != null)
            {
                artImg.sprite = LudoArtFactory.GetSnakeBoardOverlaySprite();
                artImg.color = Color.white;
            }

            var grid = transform.Find("SnakeBoardFrame/SnakeBoardInner/Grid10x10");
            if (grid == null) return;

            for (int tile = 1; tile <= 100; tile++)
            {
                var cell = grid.Find($"SC_{tile}");
                if (cell == null) continue;

                Vector2Int rc = SnakeLadderEngine.TileToRowCol(tile);
                int rowFromBot = rc.x;
                int col = rc.y;
                int gridRow = 9 - rowFromBot;

                var borderImg = cell.GetComponent<UnityEngine.UI.Image>();
                if (borderImg != null)
                    borderImg.color = tile == 100
                        ? Palette.Hex("#C98200", 0.85f)
                        : (tile == 1 ? Palette.Hex("#1A8A45", 0.75f) : Palette.Hex("#9B6B38", 0.36f));

                var fill = cell.Find("Fill");
                if (fill == null) continue;
                var fillImg = fill.GetComponent<UnityEngine.UI.Image>();
                if (fillImg != null)
                    fillImg.color = GetRoyalBoardTileColor(tile, gridRow, col);

                StyleBoardCellContents(fill, tile, rowFromBot, col);
            }
        }

        private static void StyleBoardCellContents(Transform fill, int num, int rowFromBot, int col)
        {
            if (num == 100)
            {
                var crown = fill.Find("Crown")?.GetComponent<UnityEngine.UI.Image>();
                if (crown == null)
                    crown = UiKit.CreateImage("Crown", fill, LudoArtFactory.GetCrownSprite(), Color.white);
                UiKit.SetAnchor(crown.rectTransform, new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52f, 52f));

                var fin = fill.Find("Fin")?.GetComponent<TextMeshProUGUI>();
                if (fin == null)
                    fin = UiKit.CreateText("Fin", fill, "FINISH", 19f, Palette.Hex("#6B2A00"), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
                fin.text = "FINISH";
                fin.fontSize = 18f;
                fin.color = Palette.Hex("#5C2200");
                UiKit.SetAnchor(fin.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.38f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

                var topNum = fill.Find("FinishNum")?.GetComponent<TextMeshProUGUI>();
                if (topNum == null)
                    topNum = UiKit.CreateText("FinishNum", fill, "100", 17f, Palette.Hex("#7A3400"), TextAlignmentOptions.TopLeft, FontStyles.Bold, TextStroke.None);
                UiKit.StretchFill(topNum.rectTransform, 6f, 4f, 4f, 4f);
                return;
            }

            if (num == 1)
            {
                var st = fill.Find("Num")?.GetComponent<TextMeshProUGUI>();
                if (st == null)
                    st = UiKit.CreateText("Num", fill, "1 <size=14>START</size>", 22f, Palette.Hex("#0E5C2C"), TextAlignmentOptions.TopLeft, FontStyles.Bold, TextStroke.None);
                st.text = "1 <size=13>START</size>";
                st.fontSize = 21f;
                st.color = Palette.Hex("#0B5427");
                st.alignment = TextAlignmentOptions.TopLeft;
                st.lineSpacing = 0f;
                UiKit.StretchFill(st.rectTransform, 6f, 4f, 5f, 4f);
                return;
            }

            var tmp = fill.Find("Num")?.GetComponent<TextMeshProUGUI>();
            if (tmp == null)
                tmp = UiKit.CreateText("Num", fill, num.ToString(), 24f, Palette.Hex("#3B2314"), TextAlignmentOptions.TopLeft, FontStyles.Bold, TextStroke.None);

            // Top-left crisp readable number so ladders, snakes & pawns never hide the tile number!
            tmp.text = num.ToString();
            tmp.fontSize = 24f;
            tmp.color = Palette.Hex("#3B2314", 0.90f);
            tmp.alignment = TextAlignmentOptions.TopLeft;
            UiKit.StretchFill(tmp.rectTransform, 8f, 4f, 5f, 4f);

            // Subtle boustrophedon direction arrow on row turn tiles (10, 20, ..., 90) & row starts
            string arrowChar = null;
            if (num % 10 == 0 && num < 100)
                arrowChar = "^";
            else if (num == 2 || num == 21 || num == 41 || num == 61 || num == 81)
                arrowChar = ">";
            else if (num == 11 || num == 31 || num == 51 || num == 71 || num == 91)
                arrowChar = "<";

            if (!string.IsNullOrEmpty(arrowChar))
            {
                var arr = fill.Find("FlowArrow")?.GetComponent<TextMeshProUGUI>();
                if (arr == null)
                    arr = UiKit.CreateText("FlowArrow", fill, arrowChar, 16f, Palette.Hex("#9C6932", 0.38f), TextAlignmentOptions.BottomRight, FontStyles.Bold, TextStroke.None);
                else
                {
                    arr.text = arrowChar;
                    arr.fontSize = 16f;
                    arr.color = Palette.Hex("#9C6932", 0.38f);
                }
                UiKit.StretchFill(arr.rectTransform, 4f, 6f, 4f, 4f);
            }
        }

        public void StartMatch(int playerCount, bool vsAi, int entryFee, PlayerColor humanColor = PlayerColor.Red, string matchId = null, SnakeLadderRuleSet ruleSet = null, bool isPractice = false)
        {
            StopAllCoroutines();
            _turnRoutine = null;
            _isAnimating = false;
            _diceTumbling = false;
            _dicePulsing = false;
            _animatingPlayerIdx = -1;
            _validator.Reset();
            _turnTimer.Stop();

            _engine.StartMatch(playerCount, vsAi, entryFee, _app.State.Data.PlayerName, _app.State.Data.AvatarIndex, humanColor, ruleSet, matchId, isPractice);

            for (int i = 0; i < 4; i++)
            {
                bool used = i < _engine.Players.Count;
                _seatGroups[i].alpha = used ? 1f : 0.28f;
                _seatAvatars[i].sprite = LudoArtFactory.GetAvatarSprite(used ? _engine.Players[i].AvatarIndex : i, true);
            }

            RebuildTokens();
            RefreshVisuals(instant: true);
            BeginTurnControl();
        }

        /// <summary>
        /// Restores an interrupted active Snake &amp; Ladder match from a validated snapshot without deducting an entry fee.
        /// </summary>
        public bool RestoreMatch(SnakeMatchSnapshot snap)
        {
            StopAllCoroutines();
            _turnRoutine = null;
            _isAnimating = false;
            _diceTumbling = false;
            _dicePulsing = false;
            _animatingPlayerIdx = -1;
            _validator.Reset();
            _turnTimer.Stop();

            if (!_engine.ApplySnapshot(snap)) return false;

            for (int i = 0; i < 4; i++)
            {
                bool used = i < _engine.Players.Count;
                _seatGroups[i].alpha = used ? 1f : 0.28f;
                _seatAvatars[i].sprite = LudoArtFactory.GetAvatarSprite(used ? _engine.Players[i].AvatarIndex : i, true);
            }

            RebuildTokens();
            RefreshVisuals(instant: true);
            _app.Events?.Publish(MatchEventType.StateReconciled, _engine.MatchId, _engine.CurrentPlayer.Color);
            BeginTurnControl();
            return true;
        }

        /// <summary>
        /// Safely interrupts any in-flight hop, ladder climb, or snake slide and immediately snaps all visual
        /// tokens to the authoritative SnakeLadderEngine tiles with zero stuck locks or coroutines.
        /// </summary>
        public void ForceReconstructVisuals()
        {
            StopAllCoroutines();
            _turnRoutine = null;
            _isAnimating = false;
            _diceTumbling = false;
            _dicePulsing = false;
            _animatingPlayerIdx = -1;
            _engine.IsBusy = false;
            _turnTimer.Stop();

            for (int i = 0; i < _playerTokens.Count; i++)
            {
                if (_playerTokens[i] != null)
                    _playerTokens[i].localRotation = Quaternion.identity;
            }
            if (_diceFaceImg != null)
            {
                _diceFaceImg.rectTransform.anchoredPosition = Vector2.zero;
                _diceFaceImg.rectTransform.localRotation = Quaternion.identity;
                _diceFaceImg.rectTransform.localScale = Vector3.one;
            }
            if (_diceRect != null) _diceRect.localScale = Vector3.one;

            RefreshVisuals(instant: true);
            if (_engine.IsActive)
                BeginTurnControl();
        }

        public Vector2 GetPlayerTokenVisualPosition(int playerIdx)
        {
            return playerIdx >= 0 && playerIdx < _playerTokens.Count && _playerTokens[playerIdx] != null
                ? _playerTokens[playerIdx].anchoredPosition
                : Vector2.zero;
        }

        public Vector2 GetExpectedPlayerLocalPos(int playerIdx)
        {
            return playerIdx >= 0 && playerIdx < _playerTargetPositions.Count
                ? _playerTargetPositions[playerIdx]
                : Vector2.zero;
        }

        public bool IsAnimating => _isAnimating;

        public void RestartMatch()
        {
            StartMatch(_engine.LastPlayerCount, _engine.LastVsAi, _engine.LastEntryFee, _engine.LastHumanColor, null, null, _engine.LastIsPractice);
        }

        public void StopMatch()
        {
            StopAllCoroutines();
            _turnRoutine = null;
            _isAnimating = false;
            _dicePulsing = false;
            _diceTumbling = false;
            _animatingPlayerIdx = -1;
            _turnTimer.Stop();
            if (_diceFaceImg != null)
            {
                _diceFaceImg.rectTransform.anchoredPosition = Vector2.zero;
                _diceFaceImg.rectTransform.localRotation = Quaternion.identity;
                _diceFaceImg.rectTransform.localScale = Vector3.one;
            }
            if (_diceRect != null) _diceRect.localScale = Vector3.one;
            _engine.Stop();
        }

        private void RebuildTokens()
        {
            for (int i = _tokensLayer.childCount - 1; i >= 0; i--)
                Destroy(_tokensLayer.GetChild(i).gameObject);
            _playerTokens.Clear();
            _playerTokenImgs.Clear();
            _playerTargetPositions.Clear();
            _playerTargetScales.Clear();

            string skin = _app.State.Data.EquippedToken;
            for (int i = 0; i < _engine.Players.Count; i++)
            {
                var p = _engine.Players[i];
                var img = UiKit.CreateImage($"STok_{i}", _tokensLayer, LudoArtFactory.GetTokenSprite(skin, p.Color), Color.white);
                img.preserveAspect = true;
                img.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                img.rectTransform.sizeDelta = new Vector2(82f, 82f);
                _playerTokens.Add(img.rectTransform);
                _playerTokenImgs.Add(img);
                _playerTargetPositions.Add(GetPlayerLocalPos(i, p.Tile, out float sc));
                _playerTargetScales.Add(sc);
            }
        }

        private void SwitchQuickSkin(string skinId)
        {
            // Enforce ownership: never permanently unlock paid/ad-gated skins for free!
            if (_app.State.OwnsToken(skinId))
            {
                _app.State.EquipToken(skinId);
                SfxManager.Instance?.Play(SfxId.Click);
                RefreshVisuals();
            }
            else
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                _app.OpenItemPreview(false, skinId);
            }
        }

        private Vector2 GetTileCenterLocalPos(int tile)
        {
            float sz = _tokensLayer.rect.width > 10f ? _tokensLayer.rect.width : 988f;
            float half = sz * 0.5f;
            Vector2 n = SnakeLadderEngine.TileToNormalizedCenter(tile);
            return new Vector2(n.x * sz - half, n.y * sz - half);
        }

        /// <summary>
        /// Places a solo token dead-center inside its 10x10 square (matching reference), and fans tokens cleanly
        /// inside the square bounds ONLY when 2 or more players occupy the exact same tile.
        /// </summary>
        private Vector2 GetPlayerLocalPos(int playerIdx, int tile, out float targetScale)
        {
            Vector2 center = GetTileCenterLocalPos(tile);
            int rank = 0;
            int count = 0;
            for (int i = 0; i < _engine.Players.Count; i++)
            {
                if (_engine.Players[i].Tile == tile)
                {
                    if (i == playerIdx) rank = count;
                    count++;
                }
            }

            if (count <= 1)
            {
                targetScale = 1.0f;
                return center;
            }

            if (count == 2)
            {
                targetScale = 0.72f;
                return center + new Vector2(rank == 0 ? -20f : 20f, 0f);
            }

            if (count == 3)
            {
                targetScale = 0.65f;
                if (rank == 0) return center + new Vector2(-19f, 15f);
                if (rank == 1) return center + new Vector2(19f, 15f);
                return center + new Vector2(0f, -18f);
            }

            targetScale = 0.60f;
            float ox = (rank % 2 == 0) ? -19f : 19f;
            float oy = (rank < 2) ? 17f : -17f;
            return center + new Vector2(ox, oy);
        }

        private Vector2 GetPlayerLocalPos(int playerIdx, int tile) => GetPlayerLocalPos(playerIdx, tile, out _);

        public void RefreshVisuals() => RefreshVisuals(false);

        public void RefreshVisuals(bool instant)
        {
            if (_app == null || _app.State == null) return;
            if (_topBar != null && _topBar.CoinText != null)
                _topBar.CoinText.text = _app.State.Data.Coins.ToString("N0");

            string skin = _app.State.Data.EquippedToken;
            if (_quickSkinHighlights != null)
            {
                for (int i = 0; i < _quickSkinHighlights.Length && i < _quickSkinIds.Length; i++)
                {
                    if (_quickSkinHighlights[i] != null)
                        _quickSkinHighlights[i].sprite = LudoArtFactory.GetButtonSprite(_quickSkinIds[i] == skin ? "dice_slot_ready" : "dark");
                }
            }

            if (_engine.Players.Count == 0) return;

            bool matchActive = _engine.IsActive;
            var cur = matchActive ? _engine.CurrentPlayer : null;
            int activeIdx = (matchActive && _engine.Players.Count > 0) ? (_engine.TurnIndex % _engine.Players.Count) : 0;
            for (int i = 0; i < 4; i++)
            {
                bool inMatch = i < _engine.Players.Count;
                bool activeTurn = matchActive && inMatch && i == activeIdx;
                _seatRings[i].gameObject.SetActive(activeTurn);
                if (instant)
                    _seatAvatars[i].rectTransform.localScale = activeTurn ? Vector3.one * 1.1f : Vector3.one;
                if (_seatDiceDocks[i] != null)
                    _seatDiceDocks[i].gameObject.SetActive(inMatch);
                if (_seatDiceIdleIcons[i] != null)
                    _seatDiceIdleIcons[i].SetActive(inMatch && !activeTurn);
            }

            if (matchActive)
                PositionDiceForSeat(activeIdx);

            if (!_diceTumbling)
                _diceFaceImg.sprite = LudoArtFactory.GetDiceSprite(_app.State.Data.EquippedDice, _engine.DiceValue);

            _dicePulsing = matchActive && !_isAnimating && !_diceTumbling && !_engine.IsBusy && cur != null && !cur.IsBot;
            _diceBtn.interactable = CanAcceptRollInput;
            if (_diceWrapImg != null)
                _diceWrapImg.sprite = LudoArtFactory.GetButtonSprite(_dicePulsing ? "dice_slot_ready" : "dice_slot");

            if (cur != null)
                _statusPill.text = cur.IsBot
                    ? LocalizationManager.TF("game.rolling", "{0} rolling...", cur.Name)
                    : LocalizationManager.TF("game.snake_tap", "{0}: Tap Dice! (Tile {1})", cur.Name, cur.Tile);

            // Always sync token target positions & sprites even after match end (IsActive == false)
            // so the winning token stays firmly anchored on Tile 100 instead of lerping back to its previous tile!
            for (int i = 0; i < _engine.Players.Count && i < _playerTokens.Count; i++)
            {
                var p = _engine.Players[i];
                _playerTokenImgs[i].sprite = LudoArtFactory.GetTokenSprite(skin, p.Color);
                Vector2 target = GetPlayerLocalPos(i, p.Tile, out float targetSc);
                if (i < _playerTargetPositions.Count) _playerTargetPositions[i] = target;
                if (i < _playerTargetScales.Count) _playerTargetScales[i] = targetSc;
                if (instant && i != _animatingPlayerIdx)
                {
                    _playerTokens[i].anchoredPosition = target;
                    _playerTokens[i].localScale = Vector3.one * targetSc;
                }
            }
        }

        private void OnDiceClicked()
        {
            if (!CanAcceptRollInput)
            {
                if (_engine.IsActive && _app.RunState == GameRunState.Playing && _app.Modals.ActiveModal == ModalId.None)
                    SfxManager.Instance?.Play(SfxId.Invalid);
                return;
            }
            var cur = _engine.CurrentPlayer;
            var cmd = GameCommand.CreateRoll(_engine.MatchId, _engine.TurnNumber, _engine.StateVersion, cur.Color);
            TryDispatchRoll(cmd, enforceHumanOnly: true);
        }

        public void TriggerHumanRoll(int? forcedValue = null)
        {
            if (!_engine.IsActive || _app == null || _app.RunState != GameRunState.Playing || _app.Modals.ActiveModal != ModalId.None) return;
            var cur = _engine.CurrentPlayer;
            if (cur == null || cur.IsBot || _isAnimating || _diceTumbling || _engine.IsBusy) return;
            var cmd = GameCommand.CreateRoll(_engine.MatchId, _engine.TurnNumber, _engine.StateVersion, cur.Color, forcedValue);
            TryDispatchRoll(cmd, enforceHumanOnly: true);
        }

        private bool TryDispatchRoll(GameCommand cmd, bool enforceHumanOnly)
        {
            var check = _validator.ValidateSnakeCommand(
                _engine, cmd, _app.RunState, _app.Modals.ActiveModal, _isAnimating || _diceTumbling, enforceHumanOnly);
            if (!check.IsValid)
            {
                _app.Events?.Publish(MatchEventType.InvalidAction, _engine.MatchId, cmd.ActorColor, 0, check.Reason);
                return false;
            }
            _validator.MarkProcessed(cmd.CommandId);
            if (_turnRoutine != null) StopCoroutine(_turnRoutine);
            _turnRoutine = StartCoroutine(RollAndMoveRoutine(cmd));
            return true;
        }

        private IEnumerator RollAndMoveRoutine(GameCommand cmd)
        {
            _isAnimating = true;
            _engine.IsBusy = true;
            _turnTimer.Stop();
            _dicePulsing = false;
            _diceTumbling = true;
            _diceBtn.interactable = false;
            if (_diceWrapImg != null) _diceWrapImg.sprite = LudoArtFactory.GetButtonSprite("dice_slot");

            int actorIdx = _engine.TurnIndex % _engine.Players.Count;
            var actor = _engine.Players[actorIdx];
            PositionDiceForSeat(actorIdx);

            // Execute roll, exact-100 check, and single ladder/snake warp atomically BEFORE animation runs
            var turnRes = _engine.ExecuteRollAndResolve(cmd.ForcedDiceValue);
            if (!turnRes.Valid)
            {
                _isAnimating = false;
                _engine.IsBusy = false;
                _diceTumbling = false;
                RefreshVisuals(false);
                yield break;
            }

            _app.Events?.Publish(MatchEventType.DiceRolled, _engine.MatchId, turnRes.ActorColor, turnRes.DiceValue);
            _app.PersistActiveMatchSnapshot();

            SfxManager.Instance?.Play(SfxId.Dice);
            string diceSkin = _app.State.Data.EquippedDice;

            // Silky 60fps physical dice shuffle with continuous decelerating tumble & landing settle
            yield return Ease.AnimateDiceShuffle(_diceRect, _diceFaceImg, diceSkin, turnRes.DiceValue);
            _diceTumbling = false;

            if (turnRes.DiceValue == 6)
                SfxManager.Instance?.Play(SfxId.Six);

            if (turnRes.ThreeSixesForfeited)
            {
                SfxManager.Instance?.Play(SfxId.Forfeit);
                _app.ShowToast($"{actor.Name} rolled three 6s — Turn skipped!");
                yield return new WaitForSeconds(0.65f);
                CompleteAnimatedTurn();
                yield break;
            }

            if (turnRes.OvershotFinish)
            {
                SfxManager.Instance?.Play(SfxId.Forfeit);
                _app.ShowToast($"{actor.Name} needs exact {_engine.RuleSet.BoardSize - turnRes.StartTile} to finish!");
                yield return new WaitForSeconds(0.55f);
                CompleteAnimatedTurn();
                yield break;
            }

            _animatingPlayerIdx = turnRes.PlayerIndex;
            RectTransform tokRt = _playerTokens[turnRes.PlayerIndex];
            tokRt.SetAsLastSibling();

            // Hop smoothly across each pre-validated step tile
            int stepCount = turnRes.StepTiles != null ? turnRes.StepTiles.Count : 0;
            for (int s = 0; s < stepCount; s++)
            {
                int stepTile = turnRes.StepTiles[s];
                bool isFinalStep = s == stepCount - 1 && !turnRes.HitLadder && !turnRes.HitSnake;
                Vector2 fromPos = tokRt.anchoredPosition;
                Vector3 fromScale = tokRt.localScale;
                float finalSc = 1.0f;
                Vector2 toPos = isFinalStep
                    ? GetPlayerLocalPos(turnRes.PlayerIndex, stepTile, out finalSc)
                    : GetTileCenterLocalPos(stepTile);
                float toSc = isFinalStep ? finalSc : 1.0f;

                SfxManager.Instance?.Play(SfxId.Step, 0.08f);
                yield return Ease.AnimateTokenHop(tokRt, fromPos, toPos, fromScale, Vector3.one * toSc, 0.165f, 34f, 9f);
                if (turnRes.PlayerIndex < _playerTargetPositions.Count)
                    _playerTargetPositions[turnRes.PlayerIndex] = toPos;
                if (turnRes.PlayerIndex < _playerTargetScales.Count)
                    _playerTargetScales[turnRes.PlayerIndex] = toSc;
            }

            if (turnRes.HitLadder)
            {
                _app.Events?.Publish(MatchEventType.LadderClimbed, _engine.MatchId, turnRes.ActorColor, turnRes.WarpToTile);
                SfxManager.Instance?.Play(SfxId.Ladder);
                _app.ShowToast($"{actor.Name} climbed Ladder {turnRes.WarpFromTile} -> {turnRes.WarpToTile}!");
                yield return ClimbLadderRoutine(turnRes.PlayerIndex, turnRes.WarpToTile);
                _particles.EmitNormalized(SnakeLadderEngine.TileToNormalizedCenter(turnRes.WarpToTile), Palette.GoldBright, 20);
            }
            else if (turnRes.HitSnake)
            {
                _app.Events?.Publish(MatchEventType.SnakeSlid, _engine.MatchId, turnRes.ActorColor, turnRes.WarpToTile);
                SfxManager.Instance?.Play(SfxId.Snake);
                _app.ShowToast($"Oops! {actor.Name} slid Snake {turnRes.WarpFromTile} -> {turnRes.WarpToTile}!");
                yield return SlideSnakeRoutine(turnRes.PlayerIndex, turnRes.WarpFromTile, turnRes.WarpToTile);
            }

            // Lock final logical target position BEFORE clearing _animatingPlayerIdx so Update() never pulls the token backward
            Vector2 finalTargetPos = GetPlayerLocalPos(turnRes.PlayerIndex, turnRes.FinalTile, out float finalTargetSc);
            if (turnRes.PlayerIndex < _playerTargetPositions.Count) _playerTargetPositions[turnRes.PlayerIndex] = finalTargetPos;
            if (turnRes.PlayerIndex < _playerTargetScales.Count) _playerTargetScales[turnRes.PlayerIndex] = finalTargetSc;
            tokRt.anchoredPosition = finalTargetPos;
            tokRt.localScale = Vector3.one * finalTargetSc;

            _animatingPlayerIdx = -1;

            if (turnRes.WonMatch)
            {
                _isAnimating = false;
                _engine.IsBusy = false;
                if (_statusPill != null) _statusPill.text = $"{actor.Name} reached 100 — Winner!";
                RefreshVisuals(instant: true);
                _particles.EmitNormalized(SnakeLadderEngine.TileToNormalizedCenter(_engine.RuleSet.BoardSize), Palette.GoldBright, 44);
                _app.FlashAccent(Palette.GoldBright);
                yield return new WaitForSeconds(0.45f);
                var ranks = _engine.BuildFinalRankings();
                _app.OnMatchFinished(_engine.MatchId, GameMode.SnakeLadder, ranks);
                yield break;
            }

            CompleteAnimatedTurn();
        }

        private void CompleteAnimatedTurn()
        {
            _isAnimating = false;
            _engine.IsBusy = false;
            RefreshVisuals(false);
            BeginTurnControl();
        }

        private void BeginTurnControl()
        {
            if (!_engine.IsActive) return;
            var cur = _engine.CurrentPlayer;
            if (cur == null) return;
            if (cur.IsBot)
            {
                _turnTimer.Stop();
                if (_turnRoutine != null) StopCoroutine(_turnRoutine);
                _turnRoutine = StartCoroutine(BotWaitRoll(cur));
            }
            else
            {
                _lastWarnSec = -1;
                _turnTimer.StartTurn();
                SfxManager.Instance?.Play(SfxId.TurnStart, 0.02f);
            }
        }

        private void OnHumanTurnTimedOut()
        {
            if (!_engine.IsActive || _isAnimating || _diceTumbling || _engine.IsBusy) return;
            if (_app == null || _app.RunState != GameRunState.Playing || _app.Modals.ActiveModal != ModalId.None) return;
            var cur = _engine.CurrentPlayer;
            if (cur == null || cur.IsBot) return;
            _app.ShowToast($"{cur.Name} timed out — Auto Roll!");
            var cmd = GameCommand.CreateRoll(_engine.MatchId, _engine.TurnNumber, _engine.StateVersion, cur.Color);
            TryDispatchRoll(cmd, enforceHumanOnly: false);
        }

        private IEnumerator ClimbLadderRoutine(int pIdx, int destTile)
        {
            RectTransform rt = _playerTokens[pIdx];
            Vector2 from = rt.anchoredPosition;
            Vector2 to = GetPlayerLocalPos(pIdx, destTile);
            if (pIdx < _playerTargetPositions.Count) _playerTargetPositions[pIdx] = to;

            const float dur = 0.52f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float climbT = Ease.InOutSine(u);
                float rungHop = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 5f)) * 12f;
                float sway = Mathf.Sin(u * Mathf.PI * 5f) * 7f;
                float sc = 1f + Mathf.Sin(u * Mathf.PI) * 0.14f;

                rt.anchoredPosition = Vector2.Lerp(from, to, climbT) + new Vector2(0f, rungHop);
                rt.localRotation = Quaternion.Euler(0f, 0f, sway);
                rt.localScale = Vector3.one * sc;
                yield return null;
            }

            rt.anchoredPosition = to;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
            yield return Ease.ScalePop(rt, Vector3.one, 1.22f, 0.16f, false);
        }

        private IEnumerator SlideSnakeRoutine(int pIdx, int headTile, int tailTile)
        {
            RectTransform rt = _playerTokens[pIdx];
            Vector2 p0 = rt.anchoredPosition;
            Vector2 p3 = GetPlayerLocalPos(pIdx, tailTile);
            if (pIdx < _playerTargetPositions.Count) _playerTargetPositions[pIdx] = p3;

            // Follow the exact single-source S-slither snake curve painted on the Snake & Ladder board overlay!
            const float dur = 0.62f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Ease.InOutSine(Mathf.Clamp01(t / dur));
                Vector2 cur = SnakeLadderEngine.EvaluateSnakePoint(headTile, tailTile, p0, p3, u);
                float wiggle = Mathf.Sin(u * Mathf.PI * 4f) * 16f;
                float sc = 1f - Mathf.Sin(u * Mathf.PI) * 0.10f;

                rt.anchoredPosition = cur;
                rt.localRotation = Quaternion.Euler(0f, 0f, wiggle);
                rt.localScale = Vector3.one * sc;
                yield return null;
            }

            rt.anchoredPosition = p3;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
        }

        private IEnumerator BotWaitRoll(SnakePlayerState bot)
        {
            yield return new WaitForSeconds(0.62f);
            if (_engine.IsActive && !_engine.IsBusy && !_isAnimating && _engine.CurrentPlayer == bot)
            {
                var cmd = GameCommand.CreateRoll(_engine.MatchId, _engine.TurnNumber, _engine.StateVersion, bot.Color);
                TryDispatchRoll(cmd, enforceHumanOnly: false);
            }
        }

        private void Update()
        {
            bool paused = _app != null && (_app.RunState == GameRunState.Paused || _app.Modals.ActiveModal != ModalId.None);
            if (paused) return;

            float t = Time.time;
            float dt = Time.deltaTime;
            float seatDamp = Ease.Damp(12f, dt);
            float tokDamp = Ease.Damp(16f, dt);

            var cur = _engine.IsActive ? _engine.CurrentPlayer : null;
            if (_engine.IsActive && cur != null && !cur.IsBot && !_isAnimating && !_diceTumbling && !_engine.IsBusy)
            {
                _turnTimer.Tick(dt, paused: false);
                if (_turnTimer.IsWarning)
                {
                    int sec = Mathf.CeilToInt(_turnTimer.RemainingSeconds);
                    if (sec != _lastWarnSec && sec > 0 && sec <= 3)
                    {
                        _lastWarnSec = sec;
                        SfxManager.Instance?.Play(SfxId.TimerWarn, 0.02f);
                    }
                }
            }

            for (int i = 0; i < 4; i++)
            {
                if (_seatRings[i] != null && _seatRings[i].gameObject.activeSelf)
                {
                    float ringSpeed = (i == _engine.TurnIndex && _turnTimer.IsWarning) ? -170f : -85f;
                    _seatRings[i].Rotate(0f, 0f, ringSpeed * dt);
                }

                if (_seatAvatars[i] != null)
                {
                    bool activeTurn = _engine.IsActive && i == _engine.TurnIndex;
                    _seatAvatars[i].rectTransform.localScale = Vector3.Lerp(
                        _seatAvatars[i].rectTransform.localScale,
                        activeTurn ? Vector3.one * 1.1f : Vector3.one,
                        seatDamp);
                }
            }

            if (_dicePulsing && _diceRect != null)
            {
                float s = 1f + Mathf.Sin(t * 5.2f) * 0.065f;
                _diceRect.localScale = Vector3.Lerp(_diceRect.localScale, Vector3.one * s, Ease.Damp(18f, dt));
            }
            else if (!_diceTumbling && _diceRect != null)
            {
                _diceRect.localScale = Vector3.Lerp(_diceRect.localScale, Vector3.one, Ease.Damp(12f, dt));
            }

            for (int i = 0; i < _playerTokens.Count && i < _playerTargetPositions.Count; i++)
            {
                if (i == _animatingPlayerIdx || _playerTokens[i] == null) continue;
                _playerTokens[i].anchoredPosition = Vector2.Lerp(_playerTokens[i].anchoredPosition, _playerTargetPositions[i], tokDamp);
                if (i < _playerTargetScales.Count)
                    _playerTokens[i].localScale = Vector3.Lerp(_playerTokens[i].localScale, Vector3.one * _playerTargetScales[i], tokDamp);
            }

            SyncDiceDockPosition();
        }

        private void LateUpdate()
        {
            SyncDiceDockPosition();
        }

        public RectTransform GetSeatDiceDock(int seatIndex) =>
            (seatIndex >= 0 && seatIndex < _seatDiceDocks.Length) ? _seatDiceDocks[seatIndex] : null;

        public int ActiveDiceSeatIndex => _activeDiceSeatIdx;

        private void EnsureFourSeatDiceLayout()
        {
            if (_fourSeatDiceLayoutReady) return;
            _fourSeatDiceLayoutReady = true;

            var boardOuter = transform.Find("SnakeBoardFrame") as RectTransform;
            var topRow = transform.Find("TopAvatarsRow") as RectTransform;
            var botRow = transform.Find("BottomAvatarsRow") as RectTransform;
            var quickBar = transform.Find("QuickSkinBar") as RectTransform;
            var statusPillRt = topRow != null ? topRow.Find("StatusPill") as RectTransform : transform.Find("StatusPill") as RectTransform;

            if (boardOuter != null)
                UiKit.SetAnchor(boardOuter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(1012f, 1012f));

            if (topRow != null)
                UiKit.SetAnchor(topRow, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 618f), new Vector2(1024f, 164f));

            if (statusPillRt != null)
            {
                statusPillRt.SetParent(transform, false);
                UiKit.SetAnchor(statusPillRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 764f), new Vector2(580f, 66f));
            }

            if (botRow != null)
            {
                UiKit.SetAnchor(botRow, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -594f), new Vector2(1024f, 164f));
                botRow.SetAsLastSibling();
            }

            if (quickBar != null)
            {
                UiKit.SetAnchor(quickBar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 48f), new Vector2(468f, 106f));
                quickBar.SetAsLastSibling();
            }

            // Seat 0 = Bottom-Left, Seat 1 = Top-Left, Seat 2 = Top-Right, Seat 3 = Bottom-Right
            if (botRow != null)
            {
                CreateSeatDiceDock(botRow, 0, isLeftSide: true);
                CreateSeatDiceDock(botRow, 3, isLeftSide: false);
            }
            if (topRow != null)
            {
                CreateSeatDiceDock(topRow, 1, isLeftSide: true);
                CreateSeatDiceDock(topRow, 2, isLeftSide: false);
            }

            if (_diceRect != null)
            {
                _diceRect.sizeDelta = new Vector2(142f, 142f);
                _diceRect.SetAsLastSibling();
            }
            PositionDiceForSeat(_activeDiceSeatIdx);
        }

        private void CreateSeatDiceDock(RectTransform row, int seatIdx, bool isLeftSide)
        {
            string dockName = $"SnakeDiceDock_{seatIdx}";
            var existing = row.Find(dockName) as RectTransform;
            RectTransform dockRt;
            if (existing != null)
            {
                dockRt = existing;
            }
            else
            {
                var panel = UiKit.CreatePanel(dockName, row, "dice_slot", false);
                panel.color = new Color(1f, 1f, 1f, 0.62f);
                dockRt = panel.rectTransform;
                var idleDie = UiKit.CreateImage("IdleDieIcon", dockRt, LudoArtFactory.GetDiceSprite("white", 6), new Color(1f, 1f, 1f, 0.24f), false);
                UiKit.StretchFill(idleDie.rectTransform, 18f, 18f, 18f, 18f);
            }

            Vector2 anchor = new Vector2(isLeftSide ? 0f : 1f, 0.5f);
            float offsetX = isLeftSide ? 246f : -246f;
            UiKit.SetAnchor(dockRt, anchor, anchor, new Vector2(0.5f, 0.5f), new Vector2(offsetX, 0f), new Vector2(142f, 142f));
            _seatDiceDocks[seatIdx] = dockRt;
            var iconTf = dockRt.Find("IdleDieIcon");
            if (iconTf != null)
                _seatDiceIdleIcons[seatIdx] = iconTf.gameObject;
        }

        private void PositionDiceForSeat(int seatIdx)
        {
            _activeDiceSeatIdx = Mathf.Clamp(seatIdx, 0, 3);
            for (int i = 0; i < 4; i++)
            {
                if (_seatDiceIdleIcons[i] != null)
                    _seatDiceIdleIcons[i].SetActive(i != _activeDiceSeatIdx && _seatDiceDocks[i] != null && _seatDiceDocks[i].gameObject.activeSelf);
            }
            SyncDiceDockPosition();
        }

        private void SyncDiceDockPosition()
        {
            if (_diceRect == null) return;
            var dockRt = GetSeatDiceDock(_activeDiceSeatIdx);
            if (dockRt != null)
            {
                _diceRect.position = dockRt.position;
            }
        }
    }
}
