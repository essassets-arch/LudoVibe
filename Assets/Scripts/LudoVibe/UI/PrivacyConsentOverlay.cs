using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Runtime-created first-launch Privacy &amp; Gameplay Analytics consent overlay.
    /// Created dynamically inside portraitViewport so Assets/Scenes/Main.unity stays 100% untouched.
    /// Presents equal-prominence Allow / No Thanks options in plain player-friendly language;
    /// dismissing via Back or Close leaves state as Unknown (Not Decided -> analytics stays disabled).
    /// </summary>
    public sealed class PrivacyConsentOverlay : MonoBehaviour
    {
        private LudoVibeApp _app;
        private PrivacyConsentManager _consent;
        private Action _onClosed;

        private GameObject _backdropGo;
        private RectTransform _panelBox;
        private TextMeshProUGUI _bodyTxt;
        private Button _allowBtn;
        private Button _declineBtn;
        private Button _policyBtn;
        private Button _closeBtn;

        public bool IsOpen => _backdropGo != null && _backdropGo.activeSelf;
        public Button AllowButton => _allowBtn;
        public Button DeclineButton => _declineBtn;
        public Button PolicyLinkButton => _policyBtn;
        public Button CloseButton => _closeBtn;

        public void Build(RectTransform portraitViewport)
        {
            var bg = UiKit.CreateImage("PrivacyConsentBackdrop", portraitViewport, null, new Color(0.02f, 0.06f, 0.18f, 0.92f), true);
            UiKit.StretchFill(bg.rectTransform);
            _backdropGo = bg.gameObject;

            _panelBox = UiKit.CreateRect("PrivacyConsentPanelHost", bg.transform);
            UiKit.SetAnchor(_panelBox, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 1060f));

            var card = UiKit.CreatePanel("PrivacyConsentCard", _panelBox, "navy", true);
            UiKit.StretchFill(card.rectTransform, 0f, 0f, 44f, 0f);

            var ribbon = UiKit.CreateRedRibbon("PrivacyConsentRibbon", _panelBox, "YOUR PRIVACY", 740f, 130f, 44f);
            UiKit.SetAnchor(ribbon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -52f), new Vector2(740f, 130f));

            _closeBtn = UiKit.CreateCloseButton(_panelBox, HandleDismissWithoutDecision, new Vector2(-12f, -46f));

            var headline = UiKit.CreateText("PrivacyHeadline", card.transform,
                "HELP IMPROVE LUDORA",
                40f, Palette.TextGold, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Medium);
            UiKit.SetAnchor(headline.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -112f), new Vector2(-72f, 58f));

            var bodyPanel = UiKit.CreatePanel("PrivacyBodyPanel", card.transform, "pill", false);
            UiKit.SetAnchor(bodyPanel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -186f), new Vector2(812f, 476f));

            _bodyTxt = UiKit.CreateText("PrivacyBodyText", bodyPanel.transform, BuildDisclosureCopy(adsEnabled: false), 25f, Palette.TextSoftBlue, TextAlignmentOptions.TopLeft, FontStyles.Normal, TextStroke.None);
            _bodyTxt.textWrappingMode = TextWrappingModes.Normal;
            _bodyTxt.lineSpacing = 7f;
            UiKit.StretchFill(_bodyTxt.rectTransform, 34f, 34f, 28f, 24f);

            var btnRow = UiKit.CreateRect("PrivacyDecisionRow", card.transform);
            UiKit.SetAnchor(btnRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 174f), new Vector2(780f, 124f));
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 26f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _declineBtn = UiKit.CreateGlossyButton("PrivacyDeclineBtn", btnRow, "NO THANKS", "blue", 34f, HandleDeclineClicked);
            ConfigureSingleLineAutoSize(_declineBtn, 22f, 34f);

            _allowBtn = UiKit.CreateGlossyButton("PrivacyAllowBtn", btnRow, "ALLOW", "green", 34f, HandleAllowClicked);
            ConfigureSingleLineAutoSize(_allowBtn, 22f, 34f);

            _policyBtn = UiKit.CreateGlossyButton("PrivacyPolicyLinkBtn", card.transform, "VIEW PRIVACY POLICY", "dark", 28f, () =>
            {
                Application.OpenURL(ModalManager.PrivacyPolicyUrl);
            });
            UiKit.SetAnchor(_policyBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(580f, 92f));

            _backdropGo.SetActive(false);
        }

        public void BindRuntime(LudoVibeApp app, PrivacyConsentManager consent, Action onClosed)
        {
            _app = app;
            _consent = consent;
            _onClosed = onClosed;
        }

        public static string BuildDisclosureCopy(bool adsEnabled)
        {
            string adLine = adsEnabled
                ? "• Optional gameplay stats are separate from advertising privacy settings."
                : "• Free Play mode runs without third-party ads or ad tracking.";
            return
                "With your permission, LUDORA collects basic gameplay statistics (such as matches played and app stability) so we can fix bugs and improve game balance.\n\n" +
                "• Never sends your name, email, or personal contacts.\n" +
                adLine + "\n" +
                "• All game modes work identically whether you allow or decline.\n" +
                "• Change your choice anytime in <b>Settings → Privacy & Terms</b>.";
        }

        public void Open()
        {
            if (_backdropGo == null) return;
            if (_bodyTxt != null)
            {
                bool adsActive = _app != null && (_app.IsAdsEnabled || (_app.MonetizationConfig != null && _app.MonetizationConfig.EnableAdsInRelease));
                _bodyTxt.text = BuildDisclosureCopy(adsActive);
            }
            _backdropGo.SetActive(true);
            transform.SetAsLastSibling();
            _backdropGo.transform.SetAsLastSibling();
        }

        public void Hide()
        {
            if (_backdropGo != null)
                _backdropGo.SetActive(false);
        }

        /// <summary>
        /// Dismisses the prompt without granting permission (state remains Unknown -> analytics stays disabled).
        /// </summary>
        public void HandleBackPress()
        {
            if (!IsOpen) return;
            HandleDismissWithoutDecision();
        }

        private void HandleAllowClicked()
        {
            if (_app != null)
                _app.SetAnalyticsConsentFromUi(granted: true, showToast: false);
            else
                _consent?.GrantAnalyticsConsent();

            Hide();
            _onClosed?.Invoke();
        }

        private void HandleDeclineClicked()
        {
            if (_app != null)
                _app.SetAnalyticsConsentFromUi(granted: false, showToast: false);
            else
                _consent?.DenyAnalyticsConsent();

            Hide();
            _onClosed?.Invoke();
        }

        private void HandleDismissWithoutDecision()
        {
            // Keep existing state (Unknown stays Unknown -> fail closed, analytics remains disabled).
            Hide();
            _onClosed?.Invoke();
        }

        private static void ConfigureSingleLineAutoSize(Button btn, float minSize, float maxSize)
        {
            if (btn == null) return;
            var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (lbl == null) return;
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = minSize;
            lbl.fontSizeMax = maxSize;
            lbl.textWrappingMode = TextWrappingModes.NoWrap;
        }
    }
}
