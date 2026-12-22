using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Full-screen non-dismissible mandatory update prompt.
    /// Has NO close button and ignores Back / backdrop taps.
    /// Only offers:
    /// - UPDATE NOW: opens the Google Play Store app page.
    /// - CANCEL / EXIT: closes the app immediately.
    /// Created dynamically inside portraitViewport so Main.unity stays untouched.
    /// </summary>
    public sealed class ForceUpdateOverlay : MonoBehaviour
    {
        private GameObject _backdropGo;
        private RectTransform _panelBox;
        private TextMeshProUGUI _messageText;
        private TextMeshProUGUI _versionText;
        private TextMeshProUGUI _statusText;
        private Button _updateNowBtn;
        private Button _exitBtn;

        private ForceUpdateEvaluation _activeEval;
        private Action<ForceUpdateEvaluation> _onUpdateNow;
        private Action _onExit;

        public bool IsOpen => _backdropGo != null && _backdropGo.activeSelf;
        public Button UpdateNowButton => _updateNowBtn;
        public Button ExitButton => _exitBtn;
        public string DisplayedMessage => _messageText != null ? _messageText.text : string.Empty;

        public void Build(RectTransform portraitViewport)
        {
            var bg = UiKit.CreateImage("ForceUpdateBackdrop", portraitViewport, null, new Color(0.02f, 0.06f, 0.18f, 0.96f), true);
            UiKit.StretchFill(bg.rectTransform);
            _backdropGo = bg.gameObject;

            _panelBox = UiKit.CreateRect("ForceUpdatePanelHost", bg.transform);
            UiKit.SetAnchor(_panelBox, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880f, 820f));

            var card = UiKit.CreatePanel("ForceUpdateCard", _panelBox, "navy", true);
            UiKit.StretchFill(card.rectTransform, 0f, 0f, 44f, 0f);

            var ribbon = UiKit.CreateRedRibbon("ForceUpdateRibbon", _panelBox, "UPDATE REQUIRED", 740f, 130f, 44f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -52f), new Vector2(740f, 130f));

            var logo = UiKit.CreateImage("ForceUpdateLogo", card.transform, LudoArtFactory.GetHeroLogoSprite(), Color.white);
            UiKit.SetAnchor(logo.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(220f, 168f));
            logo.preserveAspect = true;

            var headline = UiKit.CreateText("ForceUpdateHeadline", card.transform,
                "NEW VERSION AVAILABLE",
                40f, Palette.TextGold, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Medium);
            UiKit.SetAnchor(headline.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -276f), new Vector2(-64f, 58f));

            _messageText = UiKit.CreateText("ForceUpdateMessage", card.transform,
                ForceUpdateService.DefaultMessage,
                29f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            _messageText.textWrappingMode = TextWrappingModes.Normal;
            _messageText.lineSpacing = 6f;
            UiKit.SetAnchor(_messageText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -352f), new Vector2(-84f, 148f));

            _versionText = UiKit.CreateText("ForceUpdateVersion", card.transform,
                string.Empty,
                24f, Palette.TextSoftBlue, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.SetAnchor(_versionText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -504f), new Vector2(-64f, 44f));

            _statusText = UiKit.CreateText("ForceUpdateStatus", card.transform,
                "Please update on Google Play to continue playing.",
                22f, Palette.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            _statusText.textWrappingMode = TextWrappingModes.Normal;
            UiKit.SetAnchor(_statusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 186f), new Vector2(-64f, 48f));

            var btnRow = UiKit.CreateRect("ForceUpdateBtns", card.transform);
            UiKit.SetAnchor(btnRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(760f, 122f));
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 24f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _exitBtn = UiKit.CreateGlossyButton("ForceUpdateExitBtn", btnRow, LocalizationManager.T("update.exit", "CANCEL / EXIT"), "red", 32f, HandleExitClicked);
            var exitLbl = _exitBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (exitLbl != null)
            {
                exitLbl.enableAutoSizing = true;
                exitLbl.fontSizeMin = 20f;
                exitLbl.fontSizeMax = 32f;
                exitLbl.textWrappingMode = TextWrappingModes.NoWrap;
            }

            _updateNowBtn = UiKit.CreateGlossyButton("ForceUpdateNowBtn", btnRow, LocalizationManager.T("update.now", "UPDATE NOW"), "green", 34f, HandleUpdateNowClicked);
            var updLbl = _updateNowBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (updLbl != null)
            {
                updLbl.enableAutoSizing = true;
                updLbl.fontSizeMin = 22f;
                updLbl.fontSizeMax = 34f;
                updLbl.textWrappingMode = TextWrappingModes.NoWrap;
            }

            _backdropGo.SetActive(false);
        }

        public void BindCallbacks(Action<ForceUpdateEvaluation> onUpdateNow, Action onExit)
        {
            _onUpdateNow = onUpdateNow;
            _onExit = onExit;
        }

        public void Show(ForceUpdateEvaluation eval)
        {
            if (_backdropGo == null || eval == null) return;
            _activeEval = eval;

            if (_messageText != null)
            {
                _messageText.text = !string.IsNullOrWhiteSpace(eval.Message)
                    ? eval.Message
                    : ForceUpdateService.DefaultMessage;
            }

            if (_versionText != null)
            {
                if (!string.IsNullOrWhiteSpace(eval.LatestVersionName) && !string.IsNullOrWhiteSpace(eval.CurrentVersionName))
                    _versionText.text = $"Current: {eval.CurrentVersionName}   •   Latest: {eval.LatestVersionName}";
                else if (eval.FromPlayStore && !string.IsNullOrWhiteSpace(eval.CurrentVersionName))
                    _versionText.text = $"Installed: {eval.CurrentVersionName}   •   New Update on Google Play";
                else if (!string.IsNullOrWhiteSpace(eval.LatestVersionName))
                    _versionText.text = $"Latest Version: {eval.LatestVersionName}";
                else if (!string.IsNullOrWhiteSpace(eval.CurrentVersionName))
                    _versionText.text = $"Current Version: {eval.CurrentVersionName}";
                else
                    _versionText.text = string.Empty;
            }

            if (_statusText != null)
                _statusText.text = "Please update on Google Play to continue playing.";

            _backdropGo.SetActive(true);
            EnsureOnTop();
        }

        public void Hide()
        {
            _activeEval = null;
            if (_backdropGo != null) _backdropGo.SetActive(false);
        }

        public void EnsureOnTop()
        {
            if (!IsOpen) return;
            transform.SetAsLastSibling();
            if (_backdropGo != null) _backdropGo.transform.SetAsLastSibling();
        }

        /// <summary>
        /// Intentionally ignores Android/hardware Back so users cannot dismiss or skip a mandatory update.
        /// </summary>
        public void HandleBackPress()
        {
            EnsureOnTop();
        }

        private void HandleUpdateNowClicked()
        {
            SfxManager.Instance?.Play(SfxId.Click);
            if (_statusText != null)
                _statusText.text = "Opening Google Play Store. Restart the app after updating.";

            if (_onUpdateNow != null)
                _onUpdateNow(_activeEval);
            else if (_activeEval != null)
                ForceUpdateService.OpenPlayStore(_activeEval.PlayStoreMarketUrl, _activeEval.PlayStoreHttpsUrl);

            // Keep the popup firmly locked so returning without updating cannot bypass it.
            EnsureOnTop();
        }

        private void HandleExitClicked()
        {
            if (_onExit != null)
                _onExit();
            else
                ForceUpdateService.ExitAppImmediately();
        }
    }
}
