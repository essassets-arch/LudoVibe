using System;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Runtime UI overlay for Online Ludo supporting BOTH:
    /// - Public Quick Match (2P / 4P auto-matchmaking with live search timer &amp; optional AI bot start)
    /// - Private Friend Rooms (Create 2-4P Room / Join with Room Code / Ready / Start)
    /// Created dynamically inside portraitViewport so Assets/Scenes/Main.unity remains 100% untouched.
    /// </summary>
    public sealed class OnlineRoomOverlay : MonoBehaviour
    {
        private LudoVibeApp _app;
        private OnlineMatchCoordinator _online;

        private GameObject _backdropGo;
        private RectTransform _panelBox;
        private GameObject _reconnectBannerGo;
        private TextMeshProUGUI _reconnectBannerTxt;

        private bool _showingLobby;
        private bool _showingQuickMatch;
        private bool _showingAbort;
        private bool _isBusy;
        private int _selectedQuickCapacity = 2;
        private int _selectedCapacity = 4;
        private bool _localReady;
        private string _statusMessage = string.Empty;
        private Color _statusColor = Palette.TextSoftBlue;
        private float _quickUiRefreshAccum;
        private CancellationTokenSource _quickMatchCts;

        private TMP_InputField _codeInput;
        private TextMeshProUGUI _lobbyCodeText;
        private TextMeshProUGUI _lobbyStatusText;
        private TextMeshProUGUI _quickTimerText;
        private UnityEngine.UI.Button _quickMatchBtn;
        private UnityEngine.UI.Button _quickBotsBtn;
        private UnityEngine.UI.Button _createBtn;
        private UnityEngine.UI.Button _joinBtn;
        private UnityEngine.UI.Button _readyBtn;
        private TextMeshProUGUI _readyBtnTxt;
        private UnityEngine.UI.Button _startBtn;
        private UnityEngine.UI.Button _leaveBtn;
        private readonly List<RectTransform> _seatRows = new List<RectTransform>(4);

        public bool IsOpen => _backdropGo != null && _backdropGo.activeSelf;
        public bool IsShowingLobby => _showingLobby;
        public bool IsShowingQuickMatch => _showingQuickMatch;
        public bool IsShowingAbort => _showingAbort;
        public bool IsBusy => _isBusy;

        public void Build(RectTransform portraitViewport)
        {
            var bg = UiKit.CreateImage("OnlineOverlayBackdrop", portraitViewport, null, new Color(0.02f, 0.06f, 0.18f, 0.86f), true);
            UiKit.StretchFill(bg.rectTransform);
            _backdropGo = bg.gameObject;

            _panelBox = UiKit.CreateRect("OnlinePanelHost", bg.transform);
            UiKit.SetAnchor(_panelBox, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 1440f));
            _backdropGo.SetActive(false);

            // Non-blocking in-match reconnect banner (top strip during Reconnecting / SyncingSnapshot)
            var banner = UiKit.CreatePanel("OnlineReconnectBanner", portraitViewport, "red", false);
            UiKit.SetAnchor(banner.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -138f), new Vector2(880f, 76f));
            _reconnectBannerTxt = UiKit.CreateText("Txt", banner.transform, "RECONNECTING TO MATCH... INPUT LOCKED", 28f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.StretchFill(_reconnectBannerTxt.rectTransform, 14f, 14f, 4f, 4f);
            _reconnectBannerGo = banner.gameObject;
            _reconnectBannerGo.SetActive(false);
        }

        public void BindRuntime(LudoVibeApp app, OnlineMatchCoordinator online)
        {
            _app = app;
            _online = online;
            if (_online != null)
            {
                _online.OnStateChanged -= HandleOnlineStateChanged;
                _online.OnStateChanged += HandleOnlineStateChanged;
                _online.OnRosterUpdated -= HandleRosterUpdated;
                _online.OnRosterUpdated += HandleRosterUpdated;
                _online.OnOnlineError -= HandleOnlineError;
                _online.OnOnlineError += HandleOnlineError;
            }
        }

        public void OpenHome()
        {
            if (_backdropGo == null) return;
            CancelPendingQuickMatchSearch();
            _showingLobby = false;
            _showingQuickMatch = false;
            _showingAbort = false;
            _localReady = false;
            _statusMessage = string.Empty;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildHomeView();
        }

        public void OpenQuickMatchWaiting()
        {
            if (_backdropGo == null) return;
            _showingLobby = false;
            _showingQuickMatch = true;
            _showingAbort = false;
            _quickUiRefreshAccum = 0f;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildQuickMatchView();
        }

        public void OpenRoomLobby()
        {
            if (_backdropGo == null) return;
            _showingLobby = true;
            _showingQuickMatch = false;
            _showingAbort = false;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildRoomLobbyView();
        }

        public void ShowAbortModal(string reason)
        {
            if (_backdropGo == null) return;
            CancelPendingQuickMatchSearch();
            if (_reconnectBannerGo != null) _reconnectBannerGo.SetActive(false);
            _showingLobby = false;
            _showingQuickMatch = false;
            _showingAbort = true;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildAbortView(reason);
        }

        public void Close()
        {
            CancelPendingQuickMatchSearch();
            _showingLobby = false;
            _showingQuickMatch = false;
            _showingAbort = false;
            if (_backdropGo != null) _backdropGo.SetActive(false);
            if (_reconnectBannerGo != null) _reconnectBannerGo.SetActive(false);
        }

        public void HandleBackPress()
        {
            if (!IsOpen) return;
            if (_showingQuickMatch)
            {
                OnCancelQuickMatchClicked();
                return;
            }
            if (_isBusy) return;
            if (_showingAbort)
            {
                OnAbortDismissClicked();
            }
            else if (_showingLobby)
            {
                OnLeaveRoomClicked();
            }
            else
            {
                Close();
            }
        }

        private void Update()
        {
            if (!_showingQuickMatch || !IsOpen || _online == null) return;
            _quickUiRefreshAccum += Time.unscaledDeltaTime;
            if (_quickUiRefreshAccum >= 0.4f)
            {
                _quickUiRefreshAccum = 0f;
                RefreshQuickMatchDynamicStatus();
            }
        }

        private void CancelPendingQuickMatchSearch()
        {
            if (_quickMatchCts != null)
            {
                try { _quickMatchCts.Cancel(); } catch { }
                _quickMatchCts.Dispose();
                _quickMatchCts = null;
            }
        }

        private void ClearHost()
        {
            for (int i = _panelBox.childCount - 1; i >= 0; i--)
                Destroy(_panelBox.GetChild(i).gameObject);
            _seatRows.Clear();
            _quickMatchBtn = null;
            _quickBotsBtn = null;
            _quickTimerText = null;
            _createBtn = null;
            _joinBtn = null;
            _readyBtn = null;
            _readyBtnTxt = null;
            _startBtn = null;
            _leaveBtn = null;
            _lobbyCodeText = null;
            _lobbyStatusText = null;
            _codeInput = null;
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            if (_quickMatchBtn != null) _quickMatchBtn.interactable = !busy;
            if (_quickBotsBtn != null) _quickBotsBtn.interactable = !busy;
            if (_createBtn != null) _createBtn.interactable = !busy;
            if (_joinBtn != null) _joinBtn.interactable = !busy;
            if (_readyBtn != null) _readyBtn.interactable = !busy;
            if (_leaveBtn != null) _leaveBtn.interactable = !busy || _showingQuickMatch;
            if (_startBtn != null)
            {
                bool canStart = !busy && _online != null && _online.Sessions.IsHost && _online.Sessions.CanHostStartMatch(out _);
                _startBtn.interactable = canStart;
            }
        }

        private void RebuildHomeView()
        {
            ClearHost();
            var card = UiKit.CreatePanel("OnlineHomeCard", _panelBox, "navy", false);
            UiKit.StretchFill(card.rectTransform, 0f, 0f, 34f, 16f);
            UiKit.CreateCloseButton(_panelBox, () => Close(), new Vector2(-12f, -38f));

            var ribbon = UiKit.CreateRedRibbon("OnlineRibbon", _panelBox, "ONLINE LUDO", 760f, 126f, 46f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0f, -44f), new Vector2(760f, 126f));

            var badge = UiKit.CreatePanel("FriendlyBadge", card.transform, "pill", false);
            UiKit.SetAnchor(badge.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -108f), new Vector2(760f, 56f));
            var badgeTxt = UiKit.CreateText("Txt", badge.transform, "FREE ONLINE PLAY  •  ZERO COINS  •  2-4 PLAYERS", 24f, Palette.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.StretchFill(badgeTxt.rectTransform, 12f, 12f, 2f, 2f);

            // ===== SECTION 1: PUBLIC QUICK MATCH =====
            var quickLbl = UiKit.CreateText("QuickMatchLbl", card.transform, "PUBLIC QUICK MATCH", 30f, Palette.HighlightGreen, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(quickLbl.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0f, -182f), new Vector2(0, 44f));

            var qCapRow = UiKit.CreateRect("QuickCapRow", card.transform);
            UiKit.SetAnchor(qCapRow, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -234f), new Vector2(760f, 86f));
            var qhlg = qCapRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            qhlg.spacing = 24f; qhlg.childControlWidth = true; qhlg.childControlHeight = true; qhlg.childForceExpandWidth = true; qhlg.childForceExpandHeight = true;

            int[] quickCaps = { 2, 4 };
            foreach (int c in quickCaps)
            {
                int cap = c;
                UiKit.CreateGlossyButton($"QuickCap_{c}P", qCapRow, $"{c} PLAYERS", _selectedQuickCapacity == cap ? "orange" : "dark", 30f, () =>
                {
                    _selectedQuickCapacity = cap;
                    RebuildHomeView();
                });
            }

            _quickMatchBtn = UiKit.CreateGlossyButton("QuickMatchBtn", card.transform, "FIND ONLINE MATCH", "gold_white", 38f, () => OnQuickMatchClicked());
            UiKit.SetAnchor(_quickMatchBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -338f), new Vector2(760f, 118f));

            // Divider between Public Quick Match & Private Friend Room
            var div = UiKit.CreateImage("Div", card.transform, null, Palette.Hex("#48C2FF", 0.30f));
            UiKit.SetAnchor(div.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0f, -482f), new Vector2(-80f, 3f));

            // ===== SECTION 2: PRIVATE FRIEND ROOM =====
            var createLbl = UiKit.CreateText("CreateLbl", card.transform, "PRIVATE FRIEND ROOM", 30f, Palette.TextSoftBlue, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(createLbl.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0f, -504f), new Vector2(0, 44f));

            var capRow = UiKit.CreateRect("CapRow", card.transform);
            UiKit.SetAnchor(capRow, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -558f), new Vector2(760f, 84f));
            var hlg = capRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 20f; hlg.childControlWidth = true; hlg.childControlHeight = true; hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            int[] caps = { 2, 3, 4 };
            foreach (int c in caps)
            {
                int cap = c;
                UiKit.CreateGlossyButton($"Cap_{c}P", capRow, $"{c} PLAYERS", _selectedCapacity == cap ? "orange" : "dark", 27f, () =>
                {
                    _selectedCapacity = cap;
                    RebuildHomeView();
                });
            }

            _createBtn = UiKit.CreateGlossyButton("CreateRoomBtn", card.transform, "CREATE PRIVATE ROOM", "green", 34f, () => OnCreateClicked());
            UiKit.SetAnchor(_createBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -660f), new Vector2(760f, 106f));

            var joinLbl = UiKit.CreateText("JoinLbl", card.transform, "OR JOIN WITH ROOM CODE", 26f, Palette.TextSoftBlue, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(joinLbl.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0f, -786f), new Vector2(0, 38f));

            var codeRow = UiKit.CreateRect("CodeRow", card.transform);
            UiKit.SetAnchor(codeRow, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -834f), new Vector2(760f, 98f));

            var inputBg = UiKit.CreatePanel("CodeInputBg", codeRow, "pill", true);
            UiKit.SetAnchor(inputBg.rectTransform, new Vector2(0, 0.5f), new Vector2(0.73f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-12f, 94f));
            _codeInput = inputBg.gameObject.AddComponent<TMP_InputField>();
            _codeInput.characterLimit = OnlineProtocolVersion.MaxRoomCodeLength;
            _codeInput.contentType = TMP_InputField.ContentType.Alphanumeric;

            var textArea = UiKit.CreateRect("TextArea", inputBg.transform);
            UiKit.StretchFill(textArea, 20f, 20f, 10f, 10f);
            var placeholder = UiKit.CreateText("Placeholder", textArea, "ENTER ROOM CODE", 28f, new Color(0.65f, 0.78f, 1f, 0.5f), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.StretchFill(placeholder.rectTransform);
            var inputTxt = UiKit.CreateText("Text", textArea, string.Empty, 38f, Palette.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.StretchFill(inputTxt.rectTransform);
            _codeInput.textViewport = textArea;
            _codeInput.textComponent = inputTxt;
            _codeInput.placeholder = placeholder;

            var pasteBtn = UiKit.CreateGlossyButton("PasteCodeBtn", codeRow, "PASTE", "blue", 26f, () =>
            {
                string clip = (GUIUtility.systemCopyBuffer ?? string.Empty).Trim().ToUpperInvariant();
                if (_codeInput != null && !string.IsNullOrEmpty(clip))
                    _codeInput.text = clip.Length > OnlineProtocolVersion.MaxRoomCodeLength ? clip.Substring(0, OnlineProtocolVersion.MaxRoomCodeLength) : clip;
            });
            UiKit.SetAnchor(pasteBtn.GetComponent<RectTransform>(), new Vector2(0.75f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f, 94f));

            _joinBtn = UiKit.CreateGlossyButton("JoinRoomBtn", card.transform, "JOIN ROOM", "blue", 36f, () => OnJoinClicked());
            UiKit.SetAnchor(_joinBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -952f), new Vector2(760f, 106f));

            _lobbyStatusText = UiKit.CreateText("StatusTxt", card.transform, _statusMessage, 25f, _statusColor, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            _lobbyStatusText.textWrappingMode = TextWrappingModes.Normal;
            UiKit.SetAnchor(_lobbyStatusText.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 24f), new Vector2(-60f, 96f));
        }

        private void RebuildQuickMatchView()
        {
            ClearHost();
            var card = UiKit.CreatePanel("QuickMatchCard", _panelBox, "navy", false);
            UiKit.StretchFill(card.rectTransform, 0f, 0f, 34f, 44f);

            var ribbon = UiKit.CreateRedRibbon("QuickMatchRibbon", _panelBox, "QUICK MATCH", 760f, 128f, 46f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0f, -44f), new Vector2(760f, 128f));

            var timerBanner = UiKit.CreatePanel("QuickSearchBanner", card.transform, "pill", false);
            UiKit.SetAnchor(timerBanner.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -112f), new Vector2(820f, 118f));

            _quickTimerText = UiKit.CreateText("QuickTimerTxt", timerBanner.transform, "SEARCHING FOR ONLINE PLAYERS...", 32f, Palette.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.StretchFill(_quickTimerText.rectTransform, 20f, 20f, 8f, 8f);

            // Live Player Slots (2 or 4 seats)
            var seatsHost = UiKit.CreateRect("QuickSeatsHost", card.transform);
            UiKit.SetAnchor(seatsHost, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -254f), new Vector2(820f, 540f));
            var vlg = seatsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 16f; vlg.childControlWidth = true; vlg.childControlHeight = false; vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false; vlg.childAlignment = TextAnchor.UpperCenter;

            for (int i = 0; i < 4; i++)
            {
                var row = UiKit.CreateRect($"QuickSeatRow_{i}", seatsHost);
                row.sizeDelta = new Vector2(0f, 118f);
                _seatRows.Add(row);
            }

            _lobbyStatusText = UiKit.CreateText("QuickStatusTxt", card.transform,
                "Match starts automatically as soon as players join.",
                26f, Palette.TextSoftBlue, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            _lobbyStatusText.textWrappingMode = TextWrappingModes.Normal;
            UiKit.SetAnchor(_lobbyStatusText.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 286f), new Vector2(-60f, 72f));

            _quickBotsBtn = UiKit.CreateGlossyButton("QuickStartBotsBtn", card.transform, "START NOW WITH AI BOTS", "green", 32f, () => OnQuickStartWithBotsClicked());
            UiKit.SetAnchor(_quickBotsBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0f, 152f), new Vector2(720f, 108f));
            _quickBotsBtn.gameObject.SetActive(false);

            _leaveBtn = UiKit.CreateGlossyButton("CancelQuickMatchBtn", card.transform, "CANCEL SEARCH", "red", 32f, () => OnCancelQuickMatchClicked());
            UiKit.SetAnchor(_leaveBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0f, 28f), new Vector2(560f, 100f));

            RefreshQuickMatchSeats();
            RefreshQuickMatchDynamicStatus();
        }

        private void RebuildRoomLobbyView()
        {
            ClearHost();
            var card = UiKit.CreatePanel("RoomLobbyCard", _panelBox, "navy", false);
            UiKit.StretchFill(card.rectTransform, 0f, 0f, 20f, 20f);

            var ribbon = UiKit.CreateRedRibbon("RoomRibbon", _panelBox, "PRIVATE ROOM", 760f, 130f, 46f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0f, -34f), new Vector2(760f, 130f));

            // Room Code Banner + Copy + Share
            var codePanel = UiKit.CreatePanel("RoomCodePanel", card.transform, "pill", false);
            UiKit.SetAnchor(codePanel.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -112f), new Vector2(820f, 126f));

            string code = _online?.Sessions?.RoomCode ?? "------";
            _lobbyCodeText = UiKit.CreateText("CodeTxt", codePanel.transform, $"CODE:  <color=#FFE629>{code}</color>", 44f, Color.white, TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.Medium);
            UiKit.SetAnchor(_lobbyCodeText.rectTransform, new Vector2(0, 0.5f), new Vector2(0.58f, 0.5f), new Vector2(0, 0.5f), new Vector2(28f, 0f), new Vector2(0, 80f));

            var copyBtn = UiKit.CreateGlossyButton("CopyCodeBtn", codePanel.transform, "COPY", "blue", 26f, () =>
            {
                string rc = _online?.Sessions?.RoomCode ?? string.Empty;
                GUIUtility.systemCopyBuffer = rc;
                _app?.ShowToast($"Copied room code: {rc}");
            });
            UiKit.SetAnchor(copyBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-182f, 0f), new Vector2(146f, 84f));

            var shareBtn = UiKit.CreateGlossyButton("ShareCodeBtn", codePanel.transform, "INVITE", "gold", 26f, () =>
            {
                string rc = _online?.Sessions?.RoomCode ?? string.Empty;
                GUIUtility.systemCopyBuffer = $"Join my LUDORA online match! Room Code: {rc}";
                _app?.ShowToast("Invite link text copied to clipboard!");
            });
            UiKit.SetAnchor(shareBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20f, 0f), new Vector2(146f, 84f));

            // 4 Seat Rows
            var seatsHost = UiKit.CreateRect("SeatsHost", card.transform);
            UiKit.SetAnchor(seatsHost, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0f, -264f), new Vector2(820f, 540f));
            var vlg = seatsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 16f; vlg.childControlWidth = true; vlg.childControlHeight = false; vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false; vlg.childAlignment = TextAnchor.UpperCenter;

            for (int i = 0; i < 4; i++)
            {
                var row = UiKit.CreateRect($"SeatRow_{i}", seatsHost);
                row.sizeDelta = new Vector2(0f, 118f);
                _seatRows.Add(row);
            }

            _lobbyStatusText = UiKit.CreateText("LobbyStatusTxt", card.transform, _statusMessage, 27f, _statusColor, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(_lobbyStatusText.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 296f), new Vector2(-60f, 56f));

            // Ready + Start buttons
            var actionRow = UiKit.CreateRect("ActionRow", card.transform);
            UiKit.SetAnchor(actionRow, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0f, 152f), new Vector2(820f, 120f));
            var ah = actionRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            ah.spacing = 24f; ah.childControlWidth = true; ah.childControlHeight = true; ah.childForceExpandWidth = true; ah.childForceExpandHeight = true;

            _readyBtn = UiKit.CreateGlossyButton("ReadyBtn", actionRow, _localReady ? "READY ✓" : "TAP READY", _localReady ? "green" : "blue", 34f, () => OnToggleReadyClicked());
            _readyBtnTxt = _readyBtn.GetComponentInChildren<TextMeshProUGUI>();

            if (_online != null && _online.Sessions.IsHost)
                _startBtn = UiKit.CreateGlossyButton("StartOnlineBtn", actionRow, "START MATCH", "gold_white", 34f, () => OnStartMatchClicked());

            _leaveBtn = UiKit.CreateGlossyButton("LeaveRoomBtn", card.transform, "LEAVE ROOM", "red", 32f, () => OnLeaveRoomClicked());
            UiKit.SetAnchor(_leaveBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0f, 28f), new Vector2(560f, 98f));

            RefreshRoomLobbySeats();
        }

        private void RebuildAbortView(string reason)
        {
            ClearHost();
            var card = UiKit.CreatePanel("AbortCard", _panelBox, "navy", false);
            UiKit.SetAnchor(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840f, 640f));

            var ribbon = UiKit.CreateRedRibbon("AbortRibbon", card.transform, "MATCH ENDED", 740f, 126f, 44f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(740f, 126f));

            var msg = UiKit.CreateText("AbortMsg", card.transform,
                $"{(string.IsNullOrEmpty(reason) ? "Host disconnected from the match." : reason)}\n\n<size=24><color=#B8DCFF>Friendly match ended cleanly — no coins or stats changed.</color></size>",
                34f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(msg.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 18f), new Vector2(-72f, 260f));

            var okBtn = UiKit.CreateGlossyButton("AbortOkBtn", card.transform, "RETURN TO LOBBY", "green", 36f, () => OnAbortDismissClicked());
            UiKit.SetAnchor(okBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0f, 48f), new Vector2(620f, 114f));
        }

        private void RefreshQuickMatchSeats()
        {
            bool inSession = _online != null && _online.Sessions.IsInSession;
            var roster = inSession ? _online.Sessions.CurrentRoster : null;
            int cap = roster != null && roster.Capacity >= 2 ? Mathf.Clamp(roster.Capacity, 2, 4) : _selectedQuickCapacity;
            PlayerColor[] slotColors = MultiplayerSessionService.GetSeatColors(cap);

            for (int i = 0; i < _seatRows.Count; i++)
            {
                var row = _seatRows[i];
                for (int c = row.childCount - 1; c >= 0; c--)
                    Destroy(row.GetChild(c).gameObject);

                bool withinCap = i < cap;
                row.gameObject.SetActive(withinCap);
                if (!withinCap) continue;

                var seat = roster != null && i < roster.Seats.Count ? roster.Seats[i] : null;
                var panel = UiKit.CreatePanel("Bg", row, seat != null ? "green" : "dark", false);
                UiKit.StretchFill(panel.rectTransform);

                PlayerColor col = i < slotColors.Length ? slotColors[i] : (seat != null ? seat.Color : PlayerColor.Red);
                var tok = UiKit.CreateImage("ColorTok", panel.transform, LudoArtFactory.GetTokenSprite("pin", col), Color.white);
                UiKit.SetAnchor(tok.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(22f, 0f), new Vector2(66f, 66f));
                tok.preserveAspect = true;

                if (seat != null)
                {
                    string safeName = OnlineProtocolVersion.SanitizeDisplayName(seat.DisplayName);
                    var nm = UiKit.CreateText("Name", panel.transform, safeName, 31f, Color.white, TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.Small);
                    UiKit.SetAnchor(nm.rectTransform, new Vector2(0, 0.5f), new Vector2(0.72f, 0.5f), new Vector2(0, 0.5f), new Vector2(106f, 0f), new Vector2(0, 64f));

                    string stateLbl = seat.IsConnected ? "JOINED" : "OFFLINE";
                    Color stateCol = seat.IsConnected ? Palette.HighlightGreen : Palette.HighlightRed;
                    var st = UiKit.CreateText("ReadyState", panel.transform, stateLbl, 26f, stateCol, TextAlignmentOptions.Right, FontStyles.Bold, TextStroke.Small);
                    UiKit.SetAnchor(st.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-26f, 0f), new Vector2(180f, 54f));
                }
                else
                {
                    var empty = UiKit.CreateText("Empty", panel.transform, $"Searching for online player ({col})...", 25f, new Color(0.75f, 0.88f, 1f, 0.72f), TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.None);
                    UiKit.SetAnchor(empty.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0.5f), new Vector2(106f, 0f), new Vector2(-130f, 54f));
                }
            }
        }

        private void RefreshQuickMatchDynamicStatus()
        {
            if (_online == null) return;
            bool inSession = _online.Sessions.IsInSession;
            var roster = inSession ? _online.Sessions.CurrentRoster : null;
            int cap = roster != null && roster.Capacity >= 2 ? roster.Capacity : _selectedQuickCapacity;
            int found = roster != null && roster.Seats != null ? roster.Seats.Count : 0;
            int secs = Mathf.Max(0, Mathf.FloorToInt(_online.QuickMatchElapsedSeconds));

            if (_quickTimerText != null)
            {
                if (_online.State == OnlineMatchState.Matchmaking)
                    _quickTimerText.text = $"FINDING {_selectedQuickCapacity}-PLAYER MATCH...";
                else if (_online.State == OnlineMatchState.Starting)
                    _quickTimerText.text = "MATCH FOUND! STARTING...";
                else
                    _quickTimerText.text = $"PLAYERS FOUND: {found} / {cap}   •   {secs / 60:00}:{secs % 60:00}";
            }

            bool isHostWaiting = _online.State == OnlineMatchState.InRoomLobby && _online.Sessions.IsPublicQuickMatch && _online.Sessions.IsHost;
            bool canOfferBots = isHostWaiting && (found >= 2 || _online.QuickMatchElapsedSeconds >= OnlineMatchCoordinator.QuickMatchBotOfferDelaySeconds);

            if (_quickBotsBtn != null)
            {
                _quickBotsBtn.gameObject.SetActive(canOfferBots);
                if (canOfferBots)
                {
                    var lbl = _quickBotsBtn.GetComponentInChildren<TextMeshProUGUI>();
                    if (lbl != null)
                        lbl.text = found >= 2 ? "START NOW (FILL EMPTY SEATS WITH AI)" : "PLAY NOW WITH AI BOTS";
                }
            }

            if (_lobbyStatusText != null)
            {
                if (_online.State == OnlineMatchState.Starting)
                {
                    _lobbyStatusText.text = "All players ready — loading Ludo board!";
                    _lobbyStatusText.color = Palette.HighlightGreen;
                }
                else if (canOfferBots && found < 2)
                {
                    _lobbyStatusText.text = "Still searching for online opponents — keep waiting or start a quick AI match now.";
                    _lobbyStatusText.color = Palette.GoldBright;
                }
                else if (canOfferBots && found >= 2)
                {
                    _lobbyStatusText.text = $"{found} players joined! Wait for {cap} players or tap Start Now to fill open seats with AI.";
                    _lobbyStatusText.color = Palette.HighlightGreen;
                }
                else
                {
                    _lobbyStatusText.text = "Match starts automatically as soon as all seats fill.";
                    _lobbyStatusText.color = Palette.TextSoftBlue;
                }
            }
        }

        private async void OnAbortDismissClicked()
        {
            if (_isBusy) return;
            SetBusy(true);
            try
            {
                Close();
                if (_online != null) await _online.LeaveOnlineAsync();
                _app?.LeaveActiveMatchToLobby();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void RefreshRoomLobbySeats()
        {
            var roster = _online?.Sessions?.CurrentRoster;
            if (roster == null) return;

            if (_lobbyCodeText != null)
                _lobbyCodeText.text = $"CODE:  <color=#FFE629>{_online.Sessions.RoomCode}</color>";

            int cap = Mathf.Clamp(roster.Capacity, 2, 4);
            PlayerColor[] slotColors = MultiplayerSessionService.GetSeatColors(cap);

            for (int i = 0; i < _seatRows.Count; i++)
            {
                var row = _seatRows[i];
                for (int c = row.childCount - 1; c >= 0; c--)
                    Destroy(row.GetChild(c).gameObject);

                bool withinCap = i < cap;
                row.gameObject.SetActive(withinCap);
                if (!withinCap) continue;

                var seat = i < roster.Seats.Count ? roster.Seats[i] : null;
                var panel = UiKit.CreatePanel("Bg", row, seat != null ? (seat.IsReady ? "green" : "pill") : "dark", false);
                UiKit.StretchFill(panel.rectTransform);

                PlayerColor col = i < slotColors.Length ? slotColors[i] : (seat != null ? seat.Color : PlayerColor.Red);
                var tok = UiKit.CreateImage("ColorTok", panel.transform, LudoArtFactory.GetTokenSprite("pin", col), Color.white);
                UiKit.SetAnchor(tok.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(22f, 0f), new Vector2(66f, 66f));
                tok.preserveAspect = true;

                if (seat != null)
                {
                    string safeName = OnlineProtocolVersion.SanitizeDisplayName(seat.DisplayName);
                    string hostTag = seat.IsHost ? " [HOST]" : string.Empty;
                    var nm = UiKit.CreateText("Name", panel.transform, $"{safeName}{hostTag}", 31f, Color.white, TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.Small);
                    UiKit.SetAnchor(nm.rectTransform, new Vector2(0, 0.5f), new Vector2(0.72f, 0.5f), new Vector2(0, 0.5f), new Vector2(106f, 0f), new Vector2(0, 64f));

                    string stateLbl = !seat.IsConnected ? "OFFLINE" : (seat.IsReady ? "READY" : "WAITING");
                    Color stateCol = !seat.IsConnected ? Palette.HighlightRed : (seat.IsReady ? Palette.HighlightGreen : Palette.GoldBright);
                    var st = UiKit.CreateText("ReadyState", panel.transform, stateLbl, 26f, stateCol, TextAlignmentOptions.Right, FontStyles.Bold, TextStroke.Small);
                    UiKit.SetAnchor(st.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-26f, 0f), new Vector2(180f, 54f));
                }
                else
                {
                    var empty = UiKit.CreateText("Empty", panel.transform, $"Open Seat ({col}) — Waiting for friend...", 25f, new Color(0.75f, 0.85f, 1f, 0.65f), TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.None);
                    UiKit.SetAnchor(empty.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0.5f), new Vector2(106f, 0f), new Vector2(-130f, 54f));
                }
            }

            if (_startBtn != null && _online != null && _online.Sessions.IsHost)
            {
                bool canStart = _online.Sessions.CanHostStartMatch(out string why);
                _startBtn.interactable = canStart;
                if (_lobbyStatusText != null)
                {
                    _lobbyStatusText.text = canStart ? "All players ready — tap START MATCH!" : why;
                    _lobbyStatusText.color = canStart ? Palette.HighlightGreen : Palette.GoldBright;
                }
            }
            else if (_lobbyStatusText != null)
            {
                _lobbyStatusText.text = _localReady ? "Ready! Waiting for host to start..." : "Tap READY when you're set to play.";
                _lobbyStatusText.color = Palette.TextSoftBlue;
            }
        }

        private async void OnQuickMatchClicked()
        {
            if (_isBusy || _online == null) return;
            CancelPendingQuickMatchSearch();
            _quickMatchCts = new CancellationTokenSource();
            var ct = _quickMatchCts.Token;

            SetBusy(true);
            OpenQuickMatchWaiting();
            try
            {
                var res = await _online.StartPublicQuickMatchAsync(_selectedQuickCapacity, ct);
                if (this == null) return;
                if (res.Succeeded)
                {
                    if (_showingQuickMatch && IsOpen)
                    {
                        RefreshQuickMatchSeats();
                        RefreshQuickMatchDynamicStatus();
                    }
                }
                else
                {
                    bool cancelled = ct.IsCancellationRequested || string.Equals(res.Message, "Matchmaking cancelled.", StringComparison.Ordinal);
                    OpenHome();
                    if (!cancelled && !string.IsNullOrEmpty(res.Message))
                        SetInlineStatus(res.Message, Palette.HighlightRed);
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void OnQuickStartWithBotsClicked()
        {
            if (_isBusy || _online == null) return;
            SetBusy(true);
            try
            {
                var res = await _online.LaunchQuickMatchWithBotsAsync();
                if (!res.Succeeded && _showingQuickMatch && IsOpen)
                    SetInlineStatus(res.Message, Palette.HighlightRed);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void OnCancelQuickMatchClicked()
        {
            CancelPendingQuickMatchSearch();
            _showingQuickMatch = false;
            OpenHome();
            if (_online != null && _online.State != OnlineMatchState.Idle)
            {
                await _online.LeaveOnlineAsync();
            }
        }

        private async void OnCreateClicked()
        {
            if (_isBusy || _online == null) return;
            SetBusy(true);
            try
            {
                SetInlineStatus("Creating private room...", Palette.GoldBright);
                var res = await _online.CreatePrivateRoomAsync(_selectedCapacity);
                if (res.Succeeded)
                {
                    _localReady = false;
                    OpenRoomLobby();
                }
                else
                {
                    SetInlineStatus(res.Message, Palette.HighlightRed);
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void OnJoinClicked()
        {
            if (_isBusy || _online == null) return;
            SetBusy(true);
            try
            {
                string code = _codeInput != null ? _codeInput.text : string.Empty;
                SetInlineStatus("Connecting to room...", Palette.GoldBright);
                var res = await _online.JoinPrivateRoomAsync(code);
                if (res.Succeeded)
                {
                    _localReady = false;
                    OpenRoomLobby();
                }
                else
                {
                    SetInlineStatus(res.Message, Palette.HighlightRed);
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void OnToggleReadyClicked()
        {
            if (_isBusy || _online == null) return;
            SetBusy(true);
            try
            {
                _localReady = !_localReady;
                if (_readyBtnTxt != null) _readyBtnTxt.text = _localReady ? "READY ✓" : "TAP READY";
                if (_readyBtn != null)
                    _readyBtn.GetComponent<UnityEngine.UI.Image>().sprite = LudoArtFactory.GetButtonSprite(_localReady ? "green" : "blue");

                var res = await _online.SetReadyAsync(_localReady);
                if (!res.Succeeded)
                {
                    _localReady = !_localReady;
                    if (_readyBtnTxt != null) _readyBtnTxt.text = _localReady ? "READY ✓" : "TAP READY";
                    if (_readyBtn != null)
                        _readyBtn.GetComponent<UnityEngine.UI.Image>().sprite = LudoArtFactory.GetButtonSprite(_localReady ? "green" : "blue");
                    SetInlineStatus(res.Message, Palette.HighlightRed);
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void OnStartMatchClicked()
        {
            if (_isBusy || _online == null) return;
            SetBusy(true);
            try
            {
                SetInlineStatus("Starting match...", Palette.GoldBright);
                var res = await _online.StartOnlineMatchAsync();
                if (!res.Succeeded)
                    SetInlineStatus(res.Message, Palette.HighlightRed);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void OnLeaveRoomClicked()
        {
            if (_isBusy) return;
            SetBusy(true);
            try
            {
                Close();
                if (_online != null) await _online.LeaveOnlineAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetInlineStatus(string msg, Color col)
        {
            _statusMessage = msg ?? string.Empty;
            _statusColor = col;
            if (_lobbyStatusText != null)
            {
                _lobbyStatusText.text = _statusMessage;
                _lobbyStatusText.color = _statusColor;
            }
        }

        private void HandleRosterUpdated(OnlineLobbyRosterPayload roster)
        {
            if (_showingQuickMatch && IsOpen)
            {
                RefreshQuickMatchSeats();
                RefreshQuickMatchDynamicStatus();
            }
            else if (_showingLobby && IsOpen)
            {
                RefreshRoomLobbySeats();
            }
        }

        private void HandleOnlineStateChanged(OnlineMatchState next)
        {
            if (_reconnectBannerGo != null)
                _reconnectBannerGo.SetActive(next == OnlineMatchState.Reconnecting);

            if (next == OnlineMatchState.Playing)
            {
                CancelPendingQuickMatchSearch();
                _showingLobby = false;
                _showingQuickMatch = false;
                _showingAbort = false;
                if (_backdropGo != null) _backdropGo.SetActive(false);
            }
            else if (next == OnlineMatchState.Aborted)
            {
                ShowAbortModal(_online?.LastStatusMessage);
            }
            else if (next == OnlineMatchState.Idle && (_showingLobby || _showingQuickMatch) && IsOpen)
            {
                // Host left room pre-match -> return guest cleanly from dead room lobby to Online Home (MP-007)
                string reason = _online?.LastStatusMessage;
                OpenHome();
                if (!string.IsNullOrEmpty(reason))
                    SetInlineStatus(reason, Palette.HighlightRed);
            }
            else if (_showingQuickMatch && IsOpen)
            {
                RefreshQuickMatchDynamicStatus();
            }
        }

        private void HandleOnlineError(string msg)
        {
            SetInlineStatus(msg, Palette.HighlightRed);
            _app?.ShowToast(msg);
        }
    }
}
