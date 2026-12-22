using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Runtime Welcome & Account Sign-In Overlay ("Continue with Google" / "Play as Guest",
    /// plus Guest-to-Google conflict confirmation and safe Sign-Out / Delete Account prompts).
    /// Created dynamically inside portraitViewport so Assets/Scenes/Main.unity stays untouched.
    /// </summary>
    public sealed class AuthLoginOverlay : MonoBehaviour
    {
        private LudoVibeApp _app;
        private UgsAuthenticationService _auth;

        private GameObject _backdropGo;
        private RectTransform _panelBox;
        private TextMeshProUGUI _statusText;
        private Button _googleBtn;
        private Button _guestBtn;
        private Button _cancelBtn;

        private bool _isWelcomeMode;
        private bool _isBusy;
        private CancellationTokenSource _activeCts;

        public bool IsOpen => _backdropGo != null && _backdropGo.activeSelf;
        public bool IsBusy => _isBusy;
        public string StatusMessage => _statusText != null ? _statusText.text : string.Empty;

        public void Build(RectTransform portraitViewport)
        {
            var bg = UiKit.CreateImage("AuthOverlayBackdrop", portraitViewport, null, new Color(0.02f, 0.06f, 0.18f, 0.90f), true);
            UiKit.StretchFill(bg.rectTransform);
            _backdropGo = bg.gameObject;

            _panelBox = UiKit.CreateRect("AuthPanelHost", bg.transform);
            UiKit.SetAnchor(_panelBox, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(920f, 1120f));
            _backdropGo.SetActive(false);
        }

        public void BindRuntime(LudoVibeApp app, UgsAuthenticationService auth)
        {
            _app = app;
            _auth = auth;
        }

        public void Open(bool isWelcomeMode)
        {
            if (_backdropGo == null) return;
            _isWelcomeMode = isWelcomeMode;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildSignInCard();
        }

        public void ShowAccountAlreadyLinkedPrompt(string pendingIdToken, string suggestedName, string email)
        {
            if (_backdropGo == null) return;
            _isWelcomeMode = false;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildConflictCard(pendingIdToken, suggestedName, email);
        }

        public void ShowConfirmSignOutGuestPrompt()
        {
            if (_backdropGo == null) return;
            _isWelcomeMode = false;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildGuestSignOutWarningCard();
        }

        public void ShowConfirmDeleteAccountPrompt()
        {
            if (_backdropGo == null) return;
            _isWelcomeMode = false;
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
            RebuildDeleteAccountCard();
        }

        public void Close()
        {
            CancelPendingRequest();
            if (_backdropGo != null) _backdropGo.SetActive(false);
        }

        public void HandleBackPress()
        {
            if (!IsOpen) return;
            if (_isBusy)
            {
                CancelPendingRequest();
                return;
            }
            if (!_isWelcomeMode)
                Close();
        }

        private void CancelPendingRequest()
        {
            if (_activeCts != null)
            {
                try { _activeCts.Cancel(); } catch { }
                _activeCts.Dispose();
                _activeCts = null;
            }
        }

        private void ClearHost()
        {
            for (int i = _panelBox.childCount - 1; i >= 0; i--)
                Destroy(_panelBox.GetChild(i).gameObject);
            _googleBtn = null;
            _guestBtn = null;
            _cancelBtn = null;
            _statusText = null;
        }

        private void SetBusy(bool busy, string message = null, Color? msgColor = null)
        {
            _isBusy = busy;
            if (_googleBtn != null) _googleBtn.interactable = !busy;
            if (_guestBtn != null) _guestBtn.interactable = !busy;
            if (_cancelBtn != null) _cancelBtn.gameObject.SetActive(busy);
            if (_statusText != null && message != null)
            {
                _statusText.text = message;
                _statusText.color = msgColor ?? Palette.GoldBright;
            }
        }

        private void RebuildSignInCard()
        {
            ClearHost();
            var card = UiKit.CreatePanel("AuthSignInCard", _panelBox, "navy", false);
            UiKit.StretchFill(card.rectTransform, 0f, 0f, 44f, 44f);

            if (!_isWelcomeMode)
                UiKit.CreateCloseButton(_panelBox, () => Close(), new Vector2(-12f, -46f));

            var ribbon = UiKit.CreateRedRibbon("AuthRibbon", _panelBox, _isWelcomeMode ? "WELCOME!" : "SIGN IN", 720f, 132f, 48f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -54f), new Vector2(720f, 132f));

            var logo = UiKit.CreateImage("AuthHeroLogo", card.transform, LudoArtFactory.GetHeroLogoSprite(), Color.white);
            UiKit.SetAnchor(logo.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(400f, 286f));
            logo.preserveAspect = true;

            // Keep AuthBrandMain component with "LUDORA" text for branding tests while hiding duplicate flat text
            // since hero_logo_v2.png already renders the full 3D golden LUDORA crest.
            var brandMain = UiKit.CreateText("AuthBrandMain", logo.transform, "LUDORA", 66f, Palette.Hex("#FFE43B"), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Warm);
            brandMain.enabled = false;
            UiKit.SetAnchor(brandMain.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(340f, 98f));

            var headline = UiKit.CreateText("Headline", card.transform,
                "Save your coins, unlocked skins, and wins across every device.",
                31f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(headline.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -384f), new Vector2(-84f, 92f));

            // Primary CTA: Continue with Google (clean white button with bold Google 'G' emblem)
            var googleImg = UiKit.CreateImage("ContinueWithGoogleBtn", card.transform,
                LudoArtFactory.GetRoundedPanelSprite("google_btn_white", Color.white, Palette.Hex("#EEF3FA"), Palette.Hex("#CBD5E1"), 26f, 3f, 0f, default, false),
                Color.white, true, Image.Type.Sliced);
            UiKit.SetAnchor(googleImg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -516f), new Vector2(740f, 132f));
            _googleBtn = googleImg.gameObject.AddComponent<Button>();
            _googleBtn.targetGraphic = googleImg;
            googleImg.gameObject.AddComponent<UiButtonJuice>();
            _googleBtn.onClick.AddListener(OnContinueWithGoogleClicked);

            var gCircle = UiKit.CreateImage("GBadge", googleImg.transform, LudoArtFactory.GetCircleSprite(), Palette.Hex("#4285F4"));
            UiKit.SetAnchor(gCircle.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(76f, 0f), new Vector2(72f, 72f));
            var gLetter = UiKit.CreateText("GLetter", gCircle.transform, "G", 42f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.StretchFill(gLetter.rectTransform);

            var googleTxt = UiKit.CreateText("GoogleTxt", googleImg.transform, "CONTINUE WITH GOOGLE", 34f, Palette.Hex("#1E293B"), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.StretchFill(googleTxt.rectTransform, 118f, 34f, 0f, 0f);

            // Secondary CTA: Play as Guest
            _guestBtn = UiKit.CreateGlossyButton("PlayAsGuestBtn", card.transform, "PLAY AS GUEST", "blue", 38f, OnPlayAsGuestClicked);
            UiKit.SetAnchor(_guestBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -678f), new Vector2(740f, 126f));

            var guestHint = UiKit.CreateText("GuestHint", card.transform,
                "Jump right in — link Google anytime from Profile.",
                22f, Palette.TextSoftBlue, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            guestHint.textWrappingMode = TextWrappingModes.Normal;
            UiKit.SetAnchor(guestHint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -818f), new Vector2(-128f, 52f));

#if UNITY_IOS && !UNITY_EDITOR
            // Apple App Review Guideline 4.8 compliance: never expose Android Google Sign-In on iOS without an active
            // Apple Sign-In backend link; let iOS players enter cleanly via Play as Guest.
            googleImg.gameObject.SetActive(false);
            UiKit.SetAnchor(_guestBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -560f), new Vector2(740f, 132f));
            guestHint.text = "Play offline anytime or jump right into Online rooms as Guest.";
            UiKit.SetAnchor(guestHint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -714f), new Vector2(-128f, 64f));
#endif

            _statusText = UiKit.CreateText("AuthStatusTxt", card.transform, string.Empty, 23f, Palette.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            _statusText.textWrappingMode = TextWrappingModes.Normal;
            UiKit.SetAnchor(_statusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 92f), new Vector2(-128f, 96f));

            _cancelBtn = UiKit.CreateGlossyButton("CancelAuthBtn", card.transform, "CANCEL", "red", 28f, () =>
            {
                CancelPendingRequest();
                SetBusy(false, "Sign-in cancelled.", Palette.TextSoftBlue);
            });
            UiKit.SetAnchor(_cancelBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(320f, 70f));
            _cancelBtn.gameObject.SetActive(false);
        }

        private void RebuildConflictCard(string pendingIdToken, string suggestedName, string email)
        {
            ClearHost();
            var card = UiKit.CreatePanel("AuthConflictCard", _panelBox, "navy", false);
            UiKit.SetAnchor(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840f, 680f));

            var ribbon = UiKit.CreateRedRibbon("ConflictRibbon", card.transform, "ACCOUNT FOUND", 700f, 122f, 42f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 122f));

            var body = UiKit.CreateText("ConflictMsg", card.transform,
                "This Google account already has a saved LUDORA profile.\n\nSwitch to load your saved Google progress?",
                31f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(body.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 42f), new Vector2(-72f, 240f));

            _statusText = UiKit.CreateText("ConflictStatus", card.transform, string.Empty, 25f, Palette.HighlightRed, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(_statusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 184f), new Vector2(-60f, 52f));

            var btnRow = UiKit.CreateRect("ConflictBtns", card.transform);
            UiKit.SetAnchor(btnRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(740f, 118f));
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 24f; hlg.childControlWidth = true; hlg.childControlHeight = true; hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            _guestBtn = UiKit.CreateGlossyButton("KeepGuestBtn", btnRow, "KEEP CURRENT", "blue", 30f, () => Close());
            _googleBtn = UiKit.CreateGlossyButton("SwitchGoogleBtn", btnRow, "SWITCH ACCOUNT", "green", 30f, async () =>
            {
                if (_isBusy || _auth == null) return;
                SetBusy(true, "Switching to your Google account...", Palette.GoldBright);
                var res = await _auth.SwitchToExistingGoogleAccountAsync(pendingIdToken, suggestedName, email);
                SetBusy(false);
                if (res.Succeeded)
                {
                    await ApplySignedInResultAsync(res);
                    Close();
                }
                else
                {
                    SetBusy(false, res.UserMessage, Palette.HighlightRed);
                }
            });
        }

        private void RebuildGuestSignOutWarningCard()
        {
            ClearHost();
            var card = UiKit.CreatePanel("GuestWarnCard", _panelBox, "navy", false);
            UiKit.SetAnchor(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840f, 680f));

            var ribbon = UiKit.CreateRedRibbon("WarnRibbon", card.transform, "GUEST ACCOUNT", 700f, 122f, 42f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 122f));

            var body = UiKit.CreateText("WarnMsg", card.transform,
                "Your Guest progress is not backed up to Google yet.\n\nLink Google first to keep your coins and skins, or sign out now?",
                30f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(body.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 44f), new Vector2(-72f, 240f));

            var btnRow = UiKit.CreateRect("WarnBtns", card.transform);
            UiKit.SetAnchor(btnRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(740f, 118f));
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 24f; hlg.childControlWidth = true; hlg.childControlHeight = true; hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            UiKit.CreateGlossyButton("CancelSignOutBtn", btnRow, "STAY SIGNED IN", "green", 30f, () => Close());
            UiKit.CreateGlossyButton("ConfirmGuestSignOutBtn", btnRow, "SIGN OUT", "red", 30f, () =>
            {
                _auth?.SignOut(allowGuestCredentialClear: true);
                _app?.ShowToast("Signed out.");
                _app?.RefreshAllViews();
                Open(isWelcomeMode: true);
            });
        }

        private void RebuildDeleteAccountCard()
        {
            ClearHost();
            var card = UiKit.CreatePanel("DeleteAccCard", _panelBox, "navy", false);
            UiKit.SetAnchor(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840f, 680f));

            var ribbon = UiKit.CreateRedRibbon("DelRibbon", card.transform, "DELETE ACCOUNT", 700f, 122f, 42f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 122f));

            var body = UiKit.CreateText("DelMsg", card.transform,
                "This permanently removes your account, coins, and unlocked skins.\n\nThis action cannot be undone.",
                30f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(body.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 44f), new Vector2(-72f, 240f));

            _statusText = UiKit.CreateText("DelStatus", card.transform, string.Empty, 25f, Palette.HighlightRed, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(_statusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 184f), new Vector2(-60f, 52f));

            var btnRow = UiKit.CreateRect("DelBtns", card.transform);
            UiKit.SetAnchor(btnRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(740f, 118f));
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 24f; hlg.childControlWidth = true; hlg.childControlHeight = true; hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            _guestBtn = UiKit.CreateGlossyButton("CancelDelBtn", btnRow, "CANCEL", "blue", 30f, () => Close());
            _googleBtn = UiKit.CreateGlossyButton("ConfirmDelBtn", btnRow, "DELETE FOREVER", "red", 30f, async () =>
            {
                if (_isBusy || _auth == null) return;
                SetBusy(true, "Deleting account...", Palette.GoldBright);
                var res = await _auth.DeleteAccountAsync();
                SetBusy(false);
                if (res.Succeeded)
                {
                    _app?.State?.ResetLocalProgressAfterAccountDeletion();
                    _app?.CloudAnalytics?.ResetAnalyticsData();
                    _app?.ShowToast(res.UserMessage);
                    _app?.RefreshAllViews();
                    Open(isWelcomeMode: true);
                }
                else
                {
                    SetBusy(false, res.UserMessage, Palette.HighlightRed);
                }
            });
        }

        private async void OnContinueWithGoogleClicked()
        {
            if (_isBusy || _auth == null) return;
            SfxManager.Instance?.Play(SfxId.Click);
            CancelPendingRequest();
            _activeCts = new CancellationTokenSource();
            SetBusy(true, "Opening Google sign-in...", Palette.GoldBright);

            var res = await _auth.SignInWithGoogleAsync(_activeCts.Token);
            CancelPendingRequest();
            SetBusy(false);

            if (res.Succeeded)
            {
                await ApplySignedInResultAsync(res);
                Close();
            }
            else if (res.AccountAlreadyLinked)
            {
                ShowAccountAlreadyLinkedPrompt(res.PendingGoogleIdToken, res.SuggestedDisplayName, res.Email);
            }
            else if (res.Cancelled)
            {
                SetBusy(false, res.UserMessage, Palette.TextSoftBlue);
            }
            else
            {
                SetBusy(false, res.UserMessage, Palette.HighlightRed);
            }
        }

        private async void OnPlayAsGuestClicked()
        {
            if (_isBusy || _auth == null) return;
            SfxManager.Instance?.Play(SfxId.Click);
            SetBusy(true, "Starting as Guest...", Palette.GoldBright);

            var res = await _auth.SignInAsGuestAsync();
            SetBusy(false);

            if (res.Succeeded)
            {
                await ApplySignedInResultAsync(res);
                Close();
            }
            else
            {
                // Even if offline, let players enjoy offline Ludo & Snake & Ladder as Guest right away!
                PlayerAuthentication.SetSavedAuthChoice("guest");
                _app?.ShowToast("Playing offline as Guest.");
                Close();
            }
        }

        private async System.Threading.Tasks.Task ApplySignedInResultAsync(AuthActionResult res)
        {
            if (_app == null) return;
            if (!string.IsNullOrWhiteSpace(res.SuggestedDisplayName) &&
                string.Equals(_app.State.Data.PlayerName, "SUPER PLAYER", System.StringComparison.OrdinalIgnoreCase))
            {
                _app.State.SetProfile(res.SuggestedDisplayName, _app.State.Data.AvatarIndex);
            }
            if (!LudoVibeApp.SuppressLiveServicesForTests)
            {
                await _app.RefreshAppConfigAndForceUpdateAsync();
                if (_app.IsForceUpdateRequired) return;
                await _app.State.PullAndMergeCloudSaveAsync();
            }
            _app.ShowToast(res.UserMessage);
            _app.RefreshAllViews();
        }
    }
}
