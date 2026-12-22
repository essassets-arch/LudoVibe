using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Shop Screen matching ludo.html 1:1: scalloped red/white awning, Starter Pack with circular SAVE 14% badge
    /// and strikethrough pricing, rounded sunburst Remove Ads cards, Free Coins with '!' badges and flush green CTA,
    /// Coin Packs with circular BEST VALUE badge, and Diwali / 50K Chest special offer banners.
    /// Serializes child UI references so the screen can be baked into Main.unity and edited in Edit Mode.
    /// </summary>
    public sealed class ShopScreenView : MonoBehaviour
    {
        private LudoVibeApp _app;

        [SerializeField] private TopBarRefs _topBar;
        [SerializeField] private BottomNavRefs _bottomNav;
        [SerializeField] private TextMeshProUGUI _watchNoAdsBtnText;
        [SerializeField] private UnityEngine.UI.Button _buyStarterBtn;
        [SerializeField] private UnityEngine.UI.Button _sun16hBtn;
        [SerializeField] private UnityEngine.UI.Button _sun5dBtn;
        [SerializeField] private UnityEngine.UI.Button _sun15dBtn;
        [SerializeField] private UnityEngine.UI.Button _free200Btn;
        [SerializeField] private UnityEngine.UI.Button _free500Btn;
        [SerializeField] private UnityEngine.UI.Button _free600Btn;
        [SerializeField] private UnityEngine.UI.Button _pack6kBtn;
        [SerializeField] private UnityEngine.UI.Button _pack15kBtn;
        [SerializeField] private UnityEngine.UI.Button _pack50kBtn;
        [SerializeField] private UnityEngine.UI.Button _offerDiwaliBtn;
        [SerializeField] private UnityEngine.UI.Button _offerChestBtn;

        public void Build(RectTransform parent)
        {
            var (c, m, e) = Palette.LobbyGradient;
            var bg = UiKit.CreateImage("ShopBg", parent, LudoArtFactory.GetRadialBgSprite("bg_lobby", c, m, e), Color.white);
            UiKit.StretchFill(bg.rectTransform);
            UiKit.CreatePatternBackground(parent);

            // Scalloped red/white awning at top
            var awning = UiKit.CreateImage("ShopAwning", parent, LudoArtFactory.GetAwningSprite(), Color.white);
            UiKit.SetAnchor(awning.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0f, 76f));

            // Top bar just below awning
            _topBar = UiKit.CreateTopBar(parent, showBack: true, showSettings: false);
            _topBar.Root.anchoredPosition = new Vector2(0f, -82f);

            // Scroll Area
            var (scroll, content) = UiKit.CreateVerticalScroll("ShopScroll", parent);
            UiKit.StretchFill(scroll.GetComponent<RectTransform>(), 24f, 24f, 188f, 250f);

            var vlg = content.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.spacing = 30f;
            vlg.padding = new RectOffset(14, 24, 16, 44);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            BuildStarterPack(content);
            AddSectionHeader(content, "REMOVE ADS", "Remove Annoying Forced Ads");
            BuildRemoveAdsRow(content);
            AddSectionHeader(content, "FREE COINS", "Watch Quick Rewards for Bonus Coins");
            BuildFreeCoinsRow(content);
            AddSectionHeader(content, "COIN PACKS", null);
            BuildCoinPacksRow(content);
            AddSectionHeader(content, "SPECIAL OFFERS", null);
            BuildSpecialOffersRow(content);

            _bottomNav = UiKit.CreateBottomNavBar(parent, ScreenId.Shop);
        }

        public void BindRuntime(LudoVibeApp app)
        {
            _app = app;
            UiKit.BindTopBar(_topBar, onBack: () => _app.GoScreen(ScreenId.Lobby), onProfileClick: null, onCoinClick: null, onSettingsClick: null);

            UiKit.BindButton(_buyStarterBtn, () =>
            {
                if (_app.IsIapEnabled) _app.BuyPack("Starter Pack", 20000, 3, "20K + 3D NO ADS");
                else _app.WatchStarterPackProgress();
            });
            UiKit.BindButton(_sun16hBtn,      () => _app.WatchNoAdsProgress());
            UiKit.BindButton(_sun5dBtn,       () =>
            {
                if (_app.IsIapEnabled) _app.BuyPack("No Ads 5 Days", 0, 5, "5 DAYS");
                else _app.WatchNoAds5DaysProgress();
            });
            UiKit.BindButton(_sun15dBtn,      () =>
            {
                if (_app.IsIapEnabled) _app.BuyPack("No Ads 15 Days", 0, 15, "15 DAYS");
                else _app.WatchNoAds15DaysProgress();
            });

            UiKit.BindButton(_free200Btn,     () => _app.ClaimFreeShopCoins(200));
            UiKit.BindButton(_free500Btn,     () => _app.ClaimFreeShopCoins(500));
            UiKit.BindButton(_free600Btn,     () => _app.ClaimFreeShopCoins(600));

            UiKit.BindButton(_pack6kBtn,      () =>
            {
                if (_app.IsIapEnabled) _app.BuyPack("6K Coin Pack", 9000, 0, "6K (+3K)");
                else _app.WatchCoinPack6kProgress();
            });
            UiKit.BindButton(_pack15kBtn,     () =>
            {
                if (_app.IsIapEnabled) _app.BuyPack("15K Coin Pack", 22500, 0, "15K (+7.5K)");
                else _app.WatchCoinPack15kProgress();
            });
            UiKit.BindButton(_pack50kBtn,     () =>
            {
                if (_app.IsIapEnabled) _app.BuyPack("50K Coin Pack", 75000, 0, "50K (+25K)");
                else _app.WatchCoinPack50kProgress();
            });

            UiKit.BindButton(_offerDiwaliBtn, () => _app.OpenModal(ModalId.DiwaliSpecial));
            UiKit.BindButton(_offerChestBtn,  () => _app.OpenModal(ModalId.CoinOffer));

            UiKit.BindBottomNavBar(_bottomNav, id => _app.GoScreen(id), mId => _app.OpenModal(mId),
                () => { if ((_app.IsAdsEnabled || _app.IsIapEnabled) && _app.State.LiveOpsEnabled) _app.OpenModal(ModalId.DiwaliSpecial); else _app.ShowToast("More events coming soon!"); });

            ApplyGetButtonLabels();
        }

        /// <summary>
        /// Replaces any baked currency price labels on Shop buttons with clean "GET" labels at runtime
        /// without requiring edits to Main.unity.
        /// </summary>
        private void ApplyGetButtonLabels()
        {
            if (_buyStarterBtn != null)
            {
                var bannerTr = _buyStarterBtn.transform.parent;
                if (bannerTr != null)
                {
                    var plusTxt = bannerTr.Find("Plus")?.GetComponent<TextMeshProUGUI>();
                    if (plusTxt != null)
                    {
                        plusTxt.overflowMode = TextOverflowModes.Overflow;
                        UiKit.SetAnchor(plusTxt.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(238f, 0f), new Vector2(76f, 84f));
                    }
                }
                var oldP = _buyStarterBtn.transform.Find("OldPrice");
                if (oldP != null)
                {
                    var oldTxt = oldP.GetComponent<TextMeshProUGUI>();
                    if (oldTxt != null) oldTxt.text = string.Empty;
                    oldP.gameObject.SetActive(false);
                }
                var priceTxt = _buyStarterBtn.transform.Find("Price")?.GetComponent<TextMeshProUGUI>();
                if (priceTxt != null)
                {
                    priceTxt.text = "GET";
                    priceTxt.fontSize = 42f;
                    UiKit.StretchFill(priceTxt.rectTransform, 14f, 14f, 4f, 10f);
                }
            }

            SetChildText(_sun5dBtn,   "ActionBar/Lbl", "GET");
            SetChildText(_sun15dBtn,  "ActionBar/Lbl", "GET");
            SetChildText(_pack6kBtn,  "CtaStrip/Txt",  "GET");
            SetChildText(_pack15kBtn, "CtaStrip/Txt",  "GET");
            SetChildText(_pack50kBtn, "CtaStrip/Txt",  "GET");

            if (_offerDiwaliBtn != null)
            {
                var img = _offerDiwaliBtn.GetComponent<UnityEngine.UI.Image>();
                if (img != null) img.sprite = LudoArtFactory.GetButtonSprite("diwali");
                var txt = _offerDiwaliBtn.GetComponentInChildren<TextMeshProUGUI>(true);
                if (txt != null) txt.text = "Christmas Sale\n<size=24><color=#FFE8A3>Dice + 2 Skins + 6K</color></size>";
            }
        }

        private static void SetChildText(UnityEngine.UI.Button btn, string childPath, string label)
        {
            if (btn == null) return;
            var txt = btn.transform.Find(childPath)?.GetComponent<TextMeshProUGUI>();
            if (txt != null) txt.text = label;
        }

        private void AddSectionHeader(RectTransform parent, string title, string subtitle)
        {
            bool hasSub = !string.IsNullOrEmpty(subtitle);
            var box = UiKit.CreateRect($"Hdr_{title}", parent);
            box.sizeDelta = new Vector2(0f, hasSub ? 76f : 44f);

            // Flanking subtle gradient lines + centered title (exact .shop-div-row)
            var leftLine = UiKit.CreateImage("LeftLine", box, null, Palette.Hex("#82C8FF", 0.55f));
            UiKit.SetAnchor(leftLine.rectTransform, new Vector2(0, 1), new Vector2(0.30f, 1), new Vector2(0, 0.5f), new Vector2(10f, -21f), new Vector2(-20f, 3f));
            var rightLine = UiKit.CreateImage("RightLine", box, null, Palette.Hex("#82C8FF", 0.55f));
            UiKit.SetAnchor(rightLine.rectTransform, new Vector2(0.70f, 1), new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(-10f, -21f), new Vector2(-20f, 3f));

            var t = UiKit.CreateText("Title", box, title, 34f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.SetAnchor(t.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0, 44f));

            if (hasSub)
            {
                var s = UiKit.CreateText("Sub", box, subtitle, 23f, Palette.Hex("#D2E8FF", 0.85f), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
                UiKit.SetAnchor(s.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, 32f));
            }
        }

        private void BuildStarterPack(RectTransform parent)
        {
            var banner = UiKit.CreatePanel("StarterPackBanner", parent, "starter", false);
            banner.rectTransform.sizeDelta = new Vector2(0f, 236f);

            var box1 = UiKit.CreatePanel("ItemNoAds", banner.transform, "cream", false);
            UiKit.SetAnchor(box1.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24f, 0f), new Vector2(182f, 174f));
            var i1 = UiKit.CreateImage("Ic", box1.transform, LudoArtFactory.GetNoAdsSprite(), Color.white);
            UiKit.SetAnchor(i1.rectTransform, new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(94f, 94f));
            var l1 = UiKit.CreateText("Txt", box1.transform, "3 DAYS", 25f, Palette.WarmBrownText, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.SetAnchor(l1.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 14f), new Vector2(0, 42f));

            var plus = UiKit.CreateText("Plus", banner.transform, "+", 52f, Palette.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            plus.overflowMode = TextOverflowModes.Overflow;
            UiKit.SetAnchor(plus.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(238f, 0f), new Vector2(76f, 84f));

            var box2 = UiKit.CreatePanel("ItemCoins", banner.transform, "cream", false);
            UiKit.SetAnchor(box2.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(272f, 0f), new Vector2(196f, 174f));
            var i2 = UiKit.CreateImage("Ic", box2.transform, LudoArtFactory.GetCoinStackSprite(), Color.white);
            UiKit.SetAnchor(i2.rectTransform, new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(98f, 98f));
            var l2 = UiKit.CreateText("Txt", box2.transform, "20,000", 26f, Palette.WarmBrownText, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.SetAnchor(l2.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 14f), new Vector2(0, 42f));

            var tag = UiKit.CreatePanel("Tag", banner.transform, "pill", false);
            UiKit.SetAnchor(tag.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-26f, -24f), new Vector2(260f, 50f));
            var tTxt = UiKit.CreateText("Txt", tag.transform, "STARTER PACK", 23f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.StretchFill(tTxt.rectTransform);

            _buyStarterBtn = UiKit.CreateGlossyButton("BuyStarter", banner.transform, string.Empty, "green", 30f, null);
            UiKit.SetAnchor(_buyStarterBtn.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-26f, 24f), new Vector2(246f, 108f));
            var priceTop = UiKit.CreateText("Price", _buyStarterBtn.transform, "GET", 42f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            UiKit.StretchFill(priceTop.rectTransform, 14f, 14f, 4f, 10f);

            var saveBadge = UiKit.CreateCircularBadge("Save14Badge", _buyStarterBtn.transform, "SAVE\n14%", 76f, true, 17f);
            UiKit.SetAnchor(saveBadge.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(-4f, -10f), new Vector2(76f, 76f));
        }

        private RectTransform CreateRow3(RectTransform parent, string name, float height)
        {
            var row = UiKit.CreateRect(name, parent);
            row.sizeDelta = new Vector2(0f, height);
            var hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 22f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row;
        }

        private void BuildRemoveAdsRow(RectTransform parent)
        {
            var row = CreateRow3(parent, "RemoveAdsRow", 330f);
            Sprite sunSpr = LudoArtFactory.GetRoundedSunburstSprite("sun_remove_ads", Palette.Hex("#FFE42B"), Palette.Hex("#FFB80A"), Palette.Hex("#FFE873"), Palette.Hex("#B86500"));

            UnityEngine.UI.Button AddSunCard(string title, string btnLabel, bool hasPlayIcon, bool bestValue, out TextMeshProUGUI labelRef)
            {
                var card = UiKit.CreateImage($"Sun_{title}", row, sunSpr, Color.white, true);
                var cardBtn = card.gameObject.AddComponent<UnityEngine.UI.Button>();
                cardBtn.targetGraphic = card;
                card.gameObject.AddComponent<UiButtonJuice>();

                var t = UiKit.CreateText("Title", card.transform, title, 28f, Palette.Hex("#5C2200"), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
                UiKit.SetAnchor(t.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -18f), new Vector2(-12f, 44f));

                var ic = UiKit.CreateImage("NoAdsIc", card.transform, LudoArtFactory.GetNoAdsSprite(), Color.white);
                UiKit.SetAnchor(ic.rectTransform, new Vector2(0.5f, 0.54f), new Vector2(0.5f, 0.54f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130f, 130f));

                var ctaPanel = UiKit.CreatePanel("ActionBar", card.transform, "red", false);
                UiKit.SetAnchor(ctaPanel.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22f), new Vector2(268f, 66f));

                if (hasPlayIcon)
                {
                    var playIc = UiKit.CreateImage("Play", ctaPanel.transform, LudoArtFactory.GetPlayTriangleSprite(), Color.white);
                    UiKit.SetAnchor(playIc.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(16f, 2f), new Vector2(24f, 24f));
                    labelRef = UiKit.CreateText("Lbl", ctaPanel.transform, btnLabel, 23f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
                    UiKit.SetAnchor(labelRef.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(14f, 2f), new Vector2(-40f, -6f));
                }
                else
                {
                    labelRef = UiKit.CreateText("Lbl", ctaPanel.transform, btnLabel, 30f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
                    UiKit.StretchFill(labelRef.rectTransform, 6, 6, 2, 6);
                }

                if (bestValue)
                {
                    var badge = UiKit.CreateCircularBadge("BestBadge", card.transform, "BEST\nVALUE", 84f, true, 15f);
                    UiKit.SetAnchor(badge.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-24f, -22f), new Vector2(84f, 84f));
                }

                return cardBtn;
            }

            _sun16hBtn = AddSunCard("16 HOURS", "Watch (0/5)", true,  false, out _watchNoAdsBtnText);
            _sun5dBtn  = AddSunCard("5 DAYS",   "GET",         false, false, out _);
            _sun15dBtn = AddSunCard("15 DAYS",  "GET",         false, true,  out _);
        }

        private void BuildFreeCoinsRow(RectTransform parent)
        {
            var row = CreateRow3(parent, "FreeCoinsRow", 292f);
            _free200Btn = BuildCoinShopCard(row, "200", "FREE!", "CLAIM", true, true, false);
            _free500Btn = BuildCoinShopCard(row, "500", "FREE!", "CLAIM", true, true, false);
            _free600Btn = BuildCoinShopCard(row, "600", "FREE!", "CLAIM", true, true, false);
        }

        private void BuildCoinPacksRow(RectTransform parent)
        {
            var row = CreateRow3(parent, "CoinPacksRow", 304f);
            _pack6kBtn  = BuildCoinShopCard(row, "6K",  "+3K\n<size=18>Extra</size>",   "GET", false, false, false);
            _pack15kBtn = BuildCoinShopCard(row, "15K", "+7.5K\n<size=18>Extra</size>", "GET", false, false, false);
            _pack50kBtn = BuildCoinShopCard(row, "50K", "+25K\n<size=18>Extra</size>",  "GET", false, false, true);
        }

        private UnityEngine.UI.Button BuildCoinShopCard(
            RectTransform parent,
            string topLabel,
            string midLabel,
            string ctaLabel,
            bool showPlayIcon,
            bool showNotifDot,
            bool bestValue)
        {
            var card = UiKit.CreatePanel($"CoinCard_{topLabel}", parent, "cream", true);
            var cardBtn = card.gameObject.AddComponent<UnityEngine.UI.Button>();
            cardBtn.targetGraphic = card;
            card.gameObject.AddComponent<UiButtonJuice>();

            // Top coin + amount row
            var ic = UiKit.CreateImage("CoinIc", card.transform, LudoArtFactory.GetCoinSprite(), Color.white);
            UiKit.SetAnchor(ic.rectTransform, new Vector2(0.24f, 0.83f), new Vector2(0.24f, 0.83f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54f, 54f));
            var amtTxt = UiKit.CreateText("Amt", card.transform, topLabel, 42f, Palette.Hex("#6B2A00"), TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.None);
            UiKit.SetAnchor(amtTxt.rectTransform, new Vector2(0.42f, 0.83f), new Vector2(0.95f, 0.83f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0, 58f));

            // Middle purple bonus band
            var band = UiKit.CreateImage("PurpleBand", card.transform,
                LudoArtFactory.GetRadialBgSprite("shop_purple_band", Palette.Hex("#C74BFF"), Palette.Hex("#9B26F2"), Palette.Hex("#8214E0")), Color.white);
            UiKit.SetAnchor(band.rectTransform, new Vector2(0, 0.31f), new Vector2(1, 0.66f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-12f, 0f));
            var bTxt = UiKit.CreateText("MidTxt", band.transform, midLabel, 24f, Palette.TextLight, TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.Small);
            bTxt.lineSpacing = -8f;
            UiKit.SetAnchor(bTxt.rectTransform, new Vector2(0, 0), new Vector2(0.62f, 1), new Vector2(0.5f, 0.5f), new Vector2(14f, 0f), Vector2.zero);
            var stIc = UiKit.CreateImage("StackIc", band.transform, LudoArtFactory.GetCoinStackSprite(), Color.white);
            UiKit.SetAnchor(stIc.rectTransform, new Vector2(0.79f, 0.5f), new Vector2(0.79f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(82f, 82f));

            // Bottom green CTA strip
            var cta = UiKit.CreatePanel("CtaStrip", card.transform, "green", false);
            UiKit.SetAnchor(cta.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 10f), new Vector2(-14f, 74f));

            if (showPlayIcon)
            {
                var pIc = UiKit.CreateImage("Play", cta.transform, LudoArtFactory.GetPlayTriangleSprite(), Color.white);
                UiKit.SetAnchor(pIc.rectTransform, new Vector2(0.24f, 0.52f), new Vector2(0.24f, 0.52f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 24f));
                var cTxt = UiKit.CreateText("Txt", cta.transform, ctaLabel, 28f, Color.white, TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.Small);
                UiKit.SetAnchor(cTxt.rectTransform, new Vector2(0.36f, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(0, 2f), new Vector2(0, -6f));
            }
            else
            {
                var cTxt = UiKit.CreateText("Txt", cta.transform, ctaLabel, 32f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
                UiKit.StretchFill(cTxt.rectTransform, 4, 4, 2, 6);
            }

            if (showNotifDot)
            {
                var dot = UiKit.CreateCircularBadge("NotifDot", card.transform, "!", 42f, false, 23f);
                UiKit.SetAnchor(dot.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-14f, -14f), new Vector2(42f, 42f));
            }
            if (bestValue)
            {
                var badge = UiKit.CreateCircularBadge("BestBadge", card.transform, "BEST\nVALUE", 84f, true, 15f);
                UiKit.SetAnchor(badge.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-24f, -22f), new Vector2(84f, 84f));
            }

            return cardBtn;
        }

        private void BuildSpecialOffersRow(RectTransform parent)
        {
            var row = UiKit.CreateRect("SpecialOffersRow", parent);
            row.sizeDelta = new Vector2(0f, 168f);
            var hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 24f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _offerDiwaliBtn = UiKit.CreateGlossyButton("OfferDiwali", row, "Christmas Sale\n<size=24><color=#FFE8A3>Dice + 2 Skins + 6K</color></size>", "diwali", 38f, null, Palette.TextGold);
            _offerChestBtn  = UiKit.CreateGlossyButton("OfferChest",  row, "50,000 Coins\n<size=24><color=#E5CCFF>Save 54% Chest!</color></size>",  "chest_card", 38f, null, Palette.TextGold);
        }

        private GameObject _freePlayCard;

        public void Refresh(GameStateManager state)
        {
            if (state == null || state.Data == null) return;
            bool adsEnabled = _app == null || _app.IsAdsEnabled;
            bool iapEnabled = _app == null || _app.IsIapEnabled;

            if (_topBar != null && _topBar.CoinText != null) _topBar.CoinText.text = state.Data.Coins.ToString("N0");
            if (_watchNoAdsBtnText != null)
                _watchNoAdsBtnText.text = LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", state.Data.NoAdsAdProgress, 5);
            UpdateStarterPackButton(
                _buyStarterBtn,
                useRewardedAds: !iapEnabled && adsEnabled,
                watchLabel: LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", state.GetAdProgress(LudoVibeApp.StarterPackProgressKey), LudoVibeApp.StarterPackRequiredAds));
            UpdateSunCardActionBar(
                _sun5dBtn,
                useRewardedAds: !iapEnabled && adsEnabled,
                watchLabel: LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", state.GetAdProgress(LudoVibeApp.NoAds5DaysProgressKey), LudoVibeApp.NoAds5DaysRequiredAds));
            UpdateSunCardActionBar(
                _sun15dBtn,
                useRewardedAds: !iapEnabled && adsEnabled,
                watchLabel: LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", state.GetAdProgress(LudoVibeApp.NoAds15DaysProgressKey), LudoVibeApp.NoAds15DaysRequiredAds));
            UpdateCoinPackCtaStrip(
                _pack6kBtn,
                useRewardedAds: !iapEnabled && adsEnabled,
                watchLabel: LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", state.GetAdProgress(LudoVibeApp.CoinPack6kProgressKey), LudoVibeApp.CoinPack6kRequiredAds));
            UpdateCoinPackCtaStrip(
                _pack15kBtn,
                useRewardedAds: !iapEnabled && adsEnabled,
                watchLabel: LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", state.GetAdProgress(LudoVibeApp.CoinPack15kProgressKey), LudoVibeApp.CoinPack15kRequiredAds));
            UpdateCoinPackCtaStrip(
                _pack50kBtn,
                useRewardedAds: !iapEnabled && adsEnabled,
                watchLabel: LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", state.GetAdProgress(LudoVibeApp.CoinPack50kProgressKey), LudoVibeApp.CoinPack50kRequiredAds));
            if (_offerDiwaliBtn != null) _offerDiwaliBtn.gameObject.SetActive(state.LiveOpsEnabled && (adsEnabled || iapEnabled));
            if (_offerChestBtn != null) _offerChestBtn.gameObject.SetActive(adsEnabled || iapEnabled);
            bool reserveBanner = _app != null && _app.ShouldReserveNativeBannerSpace;
            UiKit.RefreshBottomNavBadges(_bottomNav, adsEnabled, reserveBanner);

            var shopScroll = transform.Find("ShopScroll") as RectTransform;
            if (shopScroll != null)
            {
                float safeBottom = _bottomNav?.Root != null ? Mathf.Max(0f, _bottomNav.Root.anchoredPosition.y) : 0f;
                shopScroll.offsetMin = new Vector2(shopScroll.offsetMin.x, (reserveBanner ? 260f : 192f) + safeBottom);
            }

            Transform content = transform.Find("ShopScroll/Viewport/Content");
            if (content != null)
            {
                SetChildActive(content, "StarterPackBanner", adsEnabled || iapEnabled);
                SetChildActive(content, "Hdr_REMOVE ADS", adsEnabled || iapEnabled);
                SetChildActive(content, "RemoveAdsRow", adsEnabled || iapEnabled);
                if (_sun16hBtn != null) _sun16hBtn.gameObject.SetActive(adsEnabled);
                if (_sun5dBtn != null) _sun5dBtn.gameObject.SetActive(adsEnabled || iapEnabled);
                if (_sun15dBtn != null) _sun15dBtn.gameObject.SetActive(adsEnabled || iapEnabled);

                SetChildActive(content, "Hdr_FREE COINS", adsEnabled);
                SetChildActive(content, "FreeCoinsRow", adsEnabled);

                SetChildActive(content, "Hdr_COIN PACKS", adsEnabled || iapEnabled);
                SetChildActive(content, "CoinPacksRow", adsEnabled || iapEnabled);

                bool anySpecial = (state.LiveOpsEnabled && (adsEnabled || iapEnabled)) || adsEnabled || iapEnabled;
                SetChildActive(content, "Hdr_SPECIAL OFFERS", anySpecial);
                SetChildActive(content, "SpecialOffersRow", anySpecial);

                bool freeOnlyMode = !adsEnabled && !iapEnabled;
                if (freeOnlyMode)
                    EnsureFreePlayNoticeCard(content as RectTransform, state.LiveOpsEnabled);
                if (_freePlayCard != null)
                    _freePlayCard.SetActive(freeOnlyMode);

                ApplyLocalizedShopHeaders(content);
            }
        }

        private void ApplyLocalizedShopHeaders(Transform content)
        {
            if (content == null) return;
            SetHeaderText(content, "Hdr_REMOVE ADS",     LocalizationManager.T("shop.remove_ads", "REMOVE ADS"),         LocalizationManager.T("shop.remove_ads_sub", "Remove Annoying Forced Ads"));
            SetHeaderText(content, "Hdr_FREE COINS",     LocalizationManager.T("shop.free_coins", "FREE COINS"),         LocalizationManager.T("shop.free_coins_sub", "Watch Quick Rewards for Bonus Coins"));
            SetHeaderText(content, "Hdr_COIN PACKS",     LocalizationManager.T("shop.coin_packs", "COIN PACKS"),         null);
            SetHeaderText(content, "Hdr_SPECIAL OFFERS", LocalizationManager.T("shop.special_offers", "SPECIAL OFFERS"), null);

            string claimLbl = LocalizationManager.T("shop.claim", "CLAIM");
            SetChildText(_free200Btn, "CtaStrip/Txt", claimLbl);
            SetChildText(_free500Btn, "CtaStrip/Txt", claimLbl);
            SetChildText(_free600Btn, "CtaStrip/Txt", claimLbl);

            if (_freePlayCard != null)
            {
                var fpTitle = _freePlayCard.transform.Find("Title")?.GetComponent<TextMeshProUGUI>();
                if (fpTitle != null) fpTitle.text = LocalizationManager.T("shop.free_play_title", "FREE PLAY EDITION");
                var fpDaily = _freePlayCard.transform.Find("FreePlayActions/DailyRewardsBtn/Label")?.GetComponent<TextMeshProUGUI>();
                if (fpDaily != null) fpDaily.text = LocalizationManager.T("modal.daily_rewards", "DAILY REWARDS");
                var fpPlay = _freePlayCard.transform.Find("FreePlayActions/BackToLobbyBtn/Label")?.GetComponent<TextMeshProUGUI>();
                if (fpPlay != null) fpPlay.text = LocalizationManager.T("shop.play_match", "PLAY A MATCH");
            }
        }

        private static void SetHeaderText(Transform content, string headerName, string title, string sub)
        {
            var hdr = content.Find(headerName);
            if (hdr == null) return;
            var t = hdr.Find("Title")?.GetComponent<TextMeshProUGUI>();
            if (t != null) t.text = title;
            if (!string.IsNullOrEmpty(sub))
            {
                var s = hdr.Find("Sub")?.GetComponent<TextMeshProUGUI>();
                if (s != null) s.text = sub;
            }
        }

        private static void UpdateStarterPackButton(UnityEngine.UI.Button btn, bool useRewardedAds, string watchLabel)
        {
            if (btn == null) return;
            var priceTxt = btn.transform.Find("Price")?.GetComponent<TextMeshProUGUI>();
            Transform playTr = btn.transform.Find("Play");
            var saveBadgeRt = btn.transform.Find("Save14Badge") as RectTransform;

            if (useRewardedAds)
            {
                if (saveBadgeRt != null)
                    UiKit.SetAnchor(saveBadgeRt, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(-20f, 6f), new Vector2(68f, 68f));
                if (playTr == null)
                {
                    var playIc = UiKit.CreateImage("Play", btn.transform, LudoArtFactory.GetPlayTriangleSprite(), Color.white);
                    UiKit.SetAnchor(playIc.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(22f, 2f), new Vector2(22f, 22f));
                    playTr = playIc.transform;
                }
                else
                {
                    UiKit.SetAnchor(playTr as RectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(22f, 2f), new Vector2(22f, 22f));
                }
                playTr.gameObject.SetActive(true);
                if (priceTxt != null)
                {
                    priceTxt.text = watchLabel;
                    priceTxt.enableAutoSizing = true;
                    priceTxt.fontSizeMin = 17f;
                    priceTxt.fontSizeMax = 26f;
                    priceTxt.textWrappingMode = TextWrappingModes.NoWrap;
                    UiKit.SetAnchor(priceTxt.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(18f, 2f), new Vector2(-48f, -8f));
                }
            }
            else
            {
                if (saveBadgeRt != null)
                    UiKit.SetAnchor(saveBadgeRt, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(-4f, -10f), new Vector2(76f, 76f));
                if (playTr != null) playTr.gameObject.SetActive(false);
                if (priceTxt != null)
                {
                    priceTxt.enableAutoSizing = false;
                    priceTxt.text = LocalizationManager.T("shop.get", "GET");
                    priceTxt.fontSize = 42f;
                    UiKit.StretchFill(priceTxt.rectTransform, 14f, 14f, 4f, 10f);
                }
            }
        }

        private static void UpdateSunCardActionBar(UnityEngine.UI.Button btn, bool useRewardedAds, string watchLabel)
        {
            if (btn == null) return;
            Transform actionBar = btn.transform.Find("ActionBar");
            if (actionBar == null) return;

            var lbl = actionBar.Find("Lbl")?.GetComponent<TextMeshProUGUI>();
            Transform playTr = actionBar.Find("Play");

            if (useRewardedAds)
            {
                if (playTr == null)
                {
                    var playIc = UiKit.CreateImage("Play", actionBar, LudoArtFactory.GetPlayTriangleSprite(), Color.white);
                    UiKit.SetAnchor(playIc.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14f, 2f), new Vector2(22f, 22f));
                    playTr = playIc.transform;
                }
                playTr.gameObject.SetActive(true);
                if (lbl != null)
                {
                    lbl.text = watchLabel;
                    lbl.fontSize = 21f;
                    UiKit.SetAnchor(lbl.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(14f, 2f), new Vector2(-36f, -6f));
                }
            }
            else
            {
                if (playTr != null) playTr.gameObject.SetActive(false);
                if (lbl != null)
                {
                    lbl.text = LocalizationManager.T("shop.get", "GET");
                    lbl.fontSize = 30f;
                    UiKit.StretchFill(lbl.rectTransform, 6, 6, 2, 6);
                }
            }
        }

        private static void UpdateCoinPackCtaStrip(UnityEngine.UI.Button btn, bool useRewardedAds, string watchLabel)
        {
            if (btn == null) return;
            Transform ctaStrip = btn.transform.Find("CtaStrip");
            if (ctaStrip == null) return;

            var lbl = ctaStrip.Find("Txt")?.GetComponent<TextMeshProUGUI>();
            Transform playTr = ctaStrip.Find("Play");

            if (useRewardedAds)
            {
                if (playTr == null)
                {
                    var playIc = UiKit.CreateImage("Play", ctaStrip, LudoArtFactory.GetPlayTriangleSprite(), Color.white);
                    UiKit.SetAnchor(playIc.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14f, 2f), new Vector2(20f, 20f));
                    playTr = playIc.transform;
                }
                playTr.gameObject.SetActive(true);
                if (lbl != null)
                {
                    lbl.text = watchLabel;
                    lbl.fontSize = 21f;
                    lbl.alignment = TextAlignmentOptions.Center;
                    UiKit.SetAnchor(lbl.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(12f, 2f), new Vector2(-34f, -6f));
                }
            }
            else
            {
                if (playTr != null) playTr.gameObject.SetActive(false);
                if (lbl != null)
                {
                    lbl.text = LocalizationManager.T("shop.get", "GET");
                    lbl.fontSize = 32f;
                    lbl.alignment = TextAlignmentOptions.Center;
                    UiKit.StretchFill(lbl.rectTransform, 4, 4, 2, 6);
                }
            }
        }

        private static void SetChildActive(Transform parent, string childName, bool active)
        {
            var child = parent.Find(childName);
            if (child != null) child.gameObject.SetActive(active);
        }

        private void EnsureFreePlayNoticeCard(RectTransform content, bool liveOpsEnabled)
        {
            if (content == null) return;
            if (_freePlayCard == null)
            {
                var panel = UiKit.CreatePanel("FreePlayNoticeCard", content, "navy", false);
                panel.rectTransform.sizeDelta = new Vector2(0f, 540f);
                _freePlayCard = panel.gameObject;

                var icon = UiKit.CreateImage("CoinHero", panel.transform, LudoArtFactory.GetCoinStackSprite(), Color.white);
                UiKit.SetAnchor(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(144f, 144f));
                icon.preserveAspect = true;

                var title = UiKit.CreateText("Title", panel.transform, "FREE PLAY EDITION", 44f, Palette.TextGold, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Medium);
                UiKit.SetAnchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(-48f, 58f));

                var desc = UiKit.CreateText("Desc", panel.transform,
                    "Enjoy LUDORA completely free — no forced ads and no paid packs. Win matches, spin the Daily Wheel, and claim Daily Rewards to grow your coin stash!",
                    27f, Palette.TextSoftBlue, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
                desc.textWrappingMode = TextWrappingModes.Normal;
                UiKit.SetAnchor(desc.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -260f), new Vector2(-84f, 146f));

                var btnRow = UiKit.CreateRect("FreePlayActions", panel.transform);
                UiKit.SetAnchor(btnRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(780f, 102f));
                var hlg = btnRow.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
                hlg.spacing = 22f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                UiKit.CreateGlossyButton("DailyRewardsBtn", btnRow, "DAILY REWARDS", "gold", 30f, () => _app?.OpenModal(ModalId.DailyRewards));
                UiKit.CreateGlossyButton("BackToLobbyBtn", btnRow, "PLAY A MATCH", "green", 30f, () => _app?.GoScreen(ScreenId.Lobby));
            }

            var dailyBtn = _freePlayCard.transform.Find("FreePlayActions/DailyRewardsBtn");
            if (dailyBtn != null) dailyBtn.gameObject.SetActive(liveOpsEnabled);
        }
    }
}
