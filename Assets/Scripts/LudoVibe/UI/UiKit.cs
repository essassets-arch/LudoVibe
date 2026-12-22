using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace LudoVibe
{
    public enum TextStroke
    {
        None,
        Small,
        Medium,
        Warm
    }

    [Serializable]
    public sealed class TopBarRefs
    {
        public RectTransform Root;
        public UnityEngine.UI.Button BackButton;
        public UnityEngine.UI.Button ProfileButton;
        public UnityEngine.UI.Button CoinButton;
        public UnityEngine.UI.Button SettingsButton;
        public TextMeshProUGUI CoinText;
        public TextMeshProUGUI NameText;
        public UnityEngine.UI.Image AvatarImage;
    }

    [Serializable]
    public sealed class BottomNavRefs
    {
        public RectTransform Root;
        public UnityEngine.UI.Button TabSoonLeft;
        public UnityEngine.UI.Button TabInventory;
        public UnityEngine.UI.Button TabHome;
        public UnityEngine.UI.Button TabShop;
        public UnityEngine.UI.Button TabSoonRight;
        public GameObject AdBanner;
    }

    /// <summary>
    /// Reusable uGUI + TextMeshPro creation utilities matching ludo.html 1:1:
    /// rounded Fredoka-style SDF typography with smooth SDF strokes, folded red ribbons,
    /// circular close buttons, gold-bordered coin pills, and protruding-active bottom nav bar.
    /// </summary>
    public static class UiKit
    {
        private static TMP_FontAsset _displayFont;
        private static Material _strokeSmMat;
        private static Material _strokeMdMat;
        private static Material _warmStrokeMat;
        private static bool _fallbacksInstalled;
        private static readonly List<TMP_FontAsset> _runtimeFallbackAssets = new List<TMP_FontAsset>();
        private static readonly List<Font> _runtimeOsFonts = new List<Font>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFontCache()
        {
            CleanupRuntimeFontFallbacks();
            _displayFont = null;
            _strokeSmMat = null;
            _strokeMdMat = null;
            _warmStrokeMat = null;
            _fallbacksInstalled = false;
        }

        private static void CleanupRuntimeFontFallbacks()
        {
            if (_displayFont != null && _displayFont.fallbackFontAssetTable != null && _runtimeFallbackAssets.Count > 0)
            {
                for (int i = 0; i < _runtimeFallbackAssets.Count; i++)
                    _displayFont.fallbackFontAssetTable.Remove(_runtimeFallbackAssets[i]);
            }
            for (int i = 0; i < _runtimeFallbackAssets.Count; i++)
            {
                if (_runtimeFallbackAssets[i] != null) SafeDestroy(_runtimeFallbackAssets[i]);
            }
            _runtimeFallbackAssets.Clear();
            for (int i = 0; i < _runtimeOsFonts.Count; i++)
            {
                if (_runtimeOsFonts[i] != null) SafeDestroy(_runtimeOsFonts[i]);
            }
            _runtimeOsFonts.Clear();
            _fallbacksInstalled = false;
        }

#if UNITY_EDITOR
        private static bool _editorPlayModeHooked;
        private static void EnsureEditorPlayModeCleanupHook()
        {
            if (_editorPlayModeHooked) return;
            _editorPlayModeHooked = true;
            UnityEditor.EditorApplication.playModeStateChanged += state =>
            {
                if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
                    CleanupRuntimeFontFallbacks();
            };
        }
#endif

        public static void EnsureMultiScriptFallbacksLoaded()
        {
            EnsureFontsLoaded();
        }

        private static void EnsureFontsLoaded()
        {
            if (_displayFont == null)
                _displayFont = Resources.Load<TMP_FontAsset>("Fonts/LudoDisplay SDF");
            if (_strokeSmMat == null)
                _strokeSmMat = Resources.Load<Material>("Fonts/LudoDisplay_StrokeSM");
            if (_strokeMdMat == null)
                _strokeMdMat = Resources.Load<Material>("Fonts/LudoDisplay_StrokeMD");
            if (_warmStrokeMat == null)
                _warmStrokeMat = Resources.Load<Material>("Fonts/LudoDisplay_WarmStroke");

            if (!_fallbacksInstalled && _displayFont != null && Application.isPlaying)
            {
                _fallbacksInstalled = true;
#if UNITY_EDITOR
                EnsureEditorPlayModeCleanupHook();
#endif
                InstallRuntimeMultiScriptFallbacks();
            }
        }

        private static void InstallRuntimeMultiScriptFallbacks()
        {
            try
            {
                string[] osPaths = Font.GetPathsToOSFonts();
                if (osPaths == null || osPaths.Length == 0) return;

                var byFileName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < osPaths.Length; i++)
                {
                    string p = osPaths[i];
                    if (string.IsNullOrEmpty(p)) continue;
                    string fn = System.IO.Path.GetFileName(p);
                    if (!string.IsNullOrEmpty(fn) && !byFileName.ContainsKey(fn))
                        byFileName[fn] = p;
                }

                string FindFontPath(string[] exactNames, string substringFallback)
                {
                    for (int c = 0; c < exactNames.Length; c++)
                    {
                        if (byFileName.TryGetValue(exactNames[c], out var fullPath))
                            return fullPath;
                    }
                    if (!string.IsNullOrEmpty(substringFallback))
                    {
                        string regularMatch = null;
                        for (int i = 0; i < osPaths.Length; i++)
                        {
                            string p = osPaths[i];
                            if (string.IsNullOrEmpty(p)) continue;
                            string fn = System.IO.Path.GetFileName(p);
                            if (fn.IndexOf(substringFallback, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            if (fn.IndexOf("bold", StringComparison.OrdinalIgnoreCase) >= 0) return p;
                            regularMatch ??= p;
                        }
                        return regularMatch;
                    }
                    return null;
                }

                // Cross-platform OS TTF/TTC file candidates per script family (Windows, Android /system/fonts, iOS).
                // TMP FreeType requires a real font file path (Font.GetPathsToOSFonts) rather than CreateDynamicFontFromOSFont.
                // Note: Tahoma/NotoNaskhArabic MUST precede SegoeUI so Arabic/Urdu Reh (U+FEAD/FEAE) avoids SegoeUI GPOS drift.
                (string[] files, string sub, int preferredFace)[] scriptGroups =
                {
                    // Arabic & Urdu (also covers Latin Extended, Cyrillic, Turkish, Vietnamese cleanly on Windows)
                    (new[] { "tahomabd.ttf", "tahoma.ttf", "NotoNaskhArabicUI-Bold.ttf", "NotoNaskhArabic-Bold.ttf", "NotoNaskhArabicUI-Regular.ttf", "NotoNaskhArabic-Regular.ttf", "NotoSansArabic-Bold.ttf", "NotoSansArabic-Regular.ttf", "GeezaPro.ttc" }, "arabic", 0),
                    // Latin Extended, Vietnamese, Turkish, Cyrillic, Greek (Android Roboto / iOS Helvetica / Windows Arial)
                    (new[] { "arialbd.ttf", "arial.ttf", "Roboto-Bold.ttf", "Roboto-Regular.ttf", "segoeuib.ttf", "segoeui.ttf", "NotoSans-Bold.ttf", "NotoSans-Regular.ttf", "HelveticaNeue.ttc" }, "roboto", 0),
                    // Indic — Windows all-in-one Nirmala Bold (face 1), Android Devanagari, iOS Kohinoor Devanagari
                    (new[] { "NirmalaB.ttf", "Nirmala.ttc", "Nirmala.ttf", "NotoSansDevanagariUI-Bold.ttf", "NotoSansDevanagari-Bold.ttf", "NotoSansDevanagariUI-Regular.ttf", "NotoSansDevanagari-Regular.ttf", "KohinoorDevanagari.ttc" }, "devanagari", 1),
                    // Indic — Android/iOS Gujarati (deduplicated automatically on Windows via Nirmala.ttc)
                    (new[] { "Nirmala.ttc", "NotoSansGujaratiUI-Bold.ttf", "NotoSansGujarati-Bold.ttf", "NotoSansGujaratiUI-Regular.ttf", "NotoSansGujarati-Regular.ttf", "KohinoorGujarati.ttc" }, "gujarati", 1),
                    // Indic — Android/iOS Bengali
                    (new[] { "Nirmala.ttc", "NotoSansBengaliUI-Bold.ttf", "NotoSansBengali-Bold.ttf", "NotoSansBengaliUI-Regular.ttf", "NotoSansBengali-Regular.ttf", "KohinoorBangla.ttc" }, "bengali", 1),
                    // Indic — Android/iOS Tamil
                    (new[] { "Nirmala.ttc", "NotoSansTamilUI-Bold.ttf", "NotoSansTamil-Bold.ttf", "NotoSansTamilUI-Regular.ttf", "NotoSansTamil-Regular.ttf", "TamilSangamMN.ttc" }, "tamil", 1),
                    // Indic — Android/iOS Telugu
                    (new[] { "Nirmala.ttc", "NotoSansTeluguUI-Bold.ttf", "NotoSansTelugu-Bold.ttf", "NotoSansTeluguUI-Regular.ttf", "NotoSansTelugu-Regular.ttf", "KohinoorTelugu.ttc" }, "telugu", 1),
                    // Thai
                    (new[] { "LeelaUIb.ttf", "LEELAWDB.TTF", "LeelawUI.ttf", "LEELAWAD.TTF", "NotoSansThaiUI-Bold.ttf", "NotoSansThai-Bold.ttf", "NotoSansThaiUI-Regular.ttf", "NotoSansThai-Regular.ttf", "Thonburi.ttc" }, "thai", 0),
                    // Japanese
                    (new[] { "YuGothB.ttc", "YuGothM.ttc", "meiryob.ttc", "NotoSansCJK-Bold.ttc", "NotoSansCJK-Regular.ttc", "Hiragino Sans GB.ttc" }, "cjk", 0),
                    // Korean
                    (new[] { "malgunbd.ttf", "malgun.ttf", "NotoSansCJK-Bold.ttc", "NotoSansCJK-Regular.ttc", "AppleSDGothicNeo.ttc" }, "malgun", 0),
                    // Simplified Chinese & universal fallback
                    (new[] { "msyhbd.ttc", "msyh.ttc", "NotoSansCJK-Bold.ttc", "NotoSansCJK-Regular.ttc", "PingFang.ttc", "DroidSansFallback.ttf" }, "droidsansfallback", 0)
                };

                var addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _displayFont.fallbackFontAssetTable ??= new List<TMP_FontAsset>();

                for (int g = 0; g < scriptGroups.Length; g++)
                {
                    string pickedPath = FindFontPath(scriptGroups[g].files, scriptGroups[g].sub);
                    if (string.IsNullOrEmpty(pickedPath) || !addedPaths.Add(pickedPath)) continue;

                    int face = scriptGroups[g].preferredFace;
                    var fallbackAsset = TMP_FontAsset.CreateFontAsset(pickedPath, face, 56, 6, GlyphRenderMode.SDFAA, 1024, 1024);
                    if (fallbackAsset == null && face != 0)
                        fallbackAsset = TMP_FontAsset.CreateFontAsset(pickedPath, 0, 56, 6, GlyphRenderMode.SDFAA, 1024, 1024);
                    if (fallbackAsset == null) continue;

                    fallbackAsset.name = $"RuntimeFallback_{System.IO.Path.GetFileNameWithoutExtension(pickedPath)}";
                    fallbackAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                    fallbackAsset.isMultiAtlasTexturesEnabled = true;
                    fallbackAsset.hideFlags = HideFlags.DontSave;
                    if (fallbackAsset.material != null) fallbackAsset.material.hideFlags = HideFlags.DontSave;
                    if (fallbackAsset.atlasTexture != null) fallbackAsset.atlasTexture.hideFlags = HideFlags.DontSave;

                    _runtimeFallbackAssets.Add(fallbackAsset);
                    _displayFont.fallbackFontAssetTable.Add(fallbackAsset);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe] Multi-script font fallback setup skipped: {e.Message}");
            }
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static RectTransform StretchFill(RectTransform rt, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static RectTransform SetAnchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static UnityEngine.UI.Image CreateImage(
            string name,
            Transform parent,
            Sprite sprite,
            Color color,
            bool raycast = false,
            UnityEngine.UI.Image.Type imgType = UnityEngine.UI.Image.Type.Simple)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = imgType;
            img.raycastTarget = raycast;
            return img;
        }

        public static UnityEngine.UI.Image CreatePanel(string name, Transform parent, string style, bool raycast = false)
        {
            var spr = LudoArtFactory.GetButtonSprite(style);
            return CreateImage(name, parent, spr, Color.white, raycast, UnityEngine.UI.Image.Type.Sliced);
        }

        public static TextMeshProUGUI CreateText(
            string name,
            Transform parent,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center,
            FontStyles style = FontStyles.Bold,
            bool addOutline = true)
        {
            return CreateText(name, parent, text, fontSize, color, align, style, addOutline ? TextStroke.Small : TextStroke.None);
        }

        public static TextMeshProUGUI CreateText(
            string name,
            Transform parent,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions align,
            FontStyles style,
            TextStroke stroke)
        {
            EnsureFontsLoaded();
            var rt = CreateRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (_displayFont != null)
            {
                tmp.font = _displayFont;
                tmp.fontSharedMaterial = stroke switch
                {
                    TextStroke.Small  => _strokeSmMat ?? _displayFont.material,
                    TextStroke.Medium => _strokeMdMat ?? _displayFont.material,
                    TextStroke.Warm   => _warmStrokeMat ?? _displayFont.material,
                    _                 => _displayFont.material
                };
            }
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Truncate;
            return tmp;
        }

        public static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        public static void BindButton(UnityEngine.UI.Button btn, Action onClick)
        {
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            if (onClick == null) return;
            btn.onClick.AddListener(() =>
            {
                SfxManager.Instance?.Play(SfxId.Click);
                onClick.Invoke();
            });
        }

        public static UnityEngine.UI.Button CreateGlossyButton(
            string name,
            Transform parent,
            string label,
            string style,
            float fontSize,
            Action onClick,
            Color? textColor = null)
        {
            var img = CreatePanel(name, parent, style, true);
            var btn = img.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            colors.pressedColor = new Color(0.90f, 0.90f, 0.90f, 1f);
            colors.disabledColor = new Color(0.68f, 0.68f, 0.68f, 0.78f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            img.gameObject.AddComponent<UiButtonJuice>();

            if (!string.IsNullOrEmpty(label))
            {
                bool isWarmGold = style == "gold";
                bool isGoldWhite = style == "gold_white";
                Color tc = textColor ?? (isWarmGold ? Palette.WarmBrownText : Palette.TextLight);
                TextStroke st = isGoldWhite ? TextStroke.Warm : (isWarmGold ? TextStroke.None : TextStroke.Small);
                var tmp = CreateText("Label", img.transform, label, fontSize, tc, TextAlignmentOptions.Center, FontStyles.Bold, st);
                StretchFill(tmp.rectTransform, 12f, 12f, 4f, 10f);
            }

            if (onClick != null)
                BindButton(btn, onClick);
            return btn;
        }

        public static UnityEngine.UI.Button CreateCloseButton(Transform parent, Action onClick, Vector2 offsetFromTopRight)
        {
            var img = CreateImage("CloseX", parent, LudoArtFactory.GetCloseCircleSprite(), Color.white, true);
            SetAnchor(img.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0.5f, 0.5f), offsetFromTopRight, new Vector2(82f, 82f));
            var btn = img.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = img;
            img.gameObject.AddComponent<UiButtonJuice>();
            btn.onClick.AddListener(() =>
            {
                SfxManager.Instance?.Play(SfxId.Click);
                onClick?.Invoke();
            });
            return btn;
        }

        public static UnityEngine.UI.Image CreateCircularBadge(
            string name,
            Transform parent,
            string text,
            float size,
            bool goldRim,
            float fontSize)
        {
            var img = CreateImage(name, parent, LudoArtFactory.GetBadgeCircleSprite(goldRim), Color.white);
            img.rectTransform.sizeDelta = new Vector2(size, size);
            var txt = CreateText("Txt", img.transform, text, fontSize, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            txt.lineSpacing = -12f;
            StretchFill(txt.rectTransform, 4f, 4f, 4f, 6f);
            return img;
        }

        public static UnityEngine.UI.RawImage CreatePatternBackground(Transform parent)
        {
            var rt = CreateRect("TilePattern", parent);
            StretchFill(rt, -460f, -460f, -460f, -460f);
            rt.localRotation = Quaternion.Euler(0f, 0f, -28f);
            var raw = rt.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            raw.texture = LudoArtFactory.GetTilePatternTexture();
            raw.uvRect = new Rect(0f, 0f, 9.5f, 13.5f);
            raw.color = Color.white;
            raw.raycastTarget = false;
            return raw;
        }

        public static (UnityEngine.UI.ScrollRect scroll, RectTransform content) CreateVerticalScroll(string name, Transform parent)
        {
            var rt = CreateRect(name, parent);
            var scroll = rt.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 36f;

            var viewport = CreateRect("Viewport", rt);
            StretchFill(viewport);
            var vpImg = viewport.gameObject.AddComponent<UnityEngine.UI.Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.01f);
            vpImg.raycastTarget = true;
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();

            var content = CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var csf = content.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            csf.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            return (scroll, content);
        }

        public static RectTransform CreateRedRibbon(string name, Transform parent, string title, float width = 840f, float height = 132f, float fontSize = 44f)
        {
            var img = CreateImage(name, parent, LudoArtFactory.GetFoldedRibbonSprite(), Color.white);
            img.rectTransform.sizeDelta = new Vector2(width, height);
            var tmp = CreateText("Title", img.transform, title, fontSize, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Medium);
            StretchFill(tmp.rectTransform, 88f, 88f, 12f, 22f);
            return img.rectTransform;
        }

        public static TopBarRefs CreateTopBar(
            Transform parent,
            bool showBack,
            bool showSettings)
        {
            var refs = new TopBarRefs();
            var bar = CreateRect("TopBar", parent);
            SetAnchor(bar, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -18f), new Vector2(-48f, 96f));
            refs.Root = bar;

            if (showBack)
            {
                var backBtn = CreateGlossyButton("BackButton", bar, string.Empty, "dark", 32f, null);
                SetAnchor(backBtn.GetComponent<RectTransform>(), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(88f, 88f));
                var arrow = CreateImage("Arrow", backBtn.transform, LudoArtFactory.GetBackArrowSprite(), Color.white);
                SetAnchor(arrow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
                refs.BackButton = backBtn;
            }
            else
            {
                var pill = CreatePanel("ProfilePill", bar, "pill", true);
                SetAnchor(pill.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(448f, 84f));
                var pillBtn = pill.gameObject.AddComponent<UnityEngine.UI.Button>();
                pillBtn.targetGraphic = pill;
                pill.gameObject.AddComponent<UiButtonJuice>();
                refs.ProfileButton = pillBtn;

                var avFrame = CreatePanel("AvatarBox", pill.transform, "blue", false);
                SetAnchor(avFrame.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(8f, 0f), new Vector2(72f, 72f));
                refs.AvatarImage = CreateImage("AvatarImg", avFrame.transform, LudoArtFactory.GetAvatarSprite(0, false), Color.white);
                StretchFill(refs.AvatarImage.rectTransform, 6f, 6f, 6f, 8f);

                refs.NameText = CreateText("PlayerName", pill.transform, "SUPER PLAYER", 26f, Palette.TextLight, TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.Small);
                SetAnchor(refs.NameText.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0.5f), new Vector2(92f, 0f), new Vector2(-148f, 58f));

                var editIc = CreateImage("EditPencil", pill.transform, LudoArtFactory.GetEditPencilSprite(), Color.white);
                SetAnchor(editIc.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-18f, 0f), new Vector2(34f, 34f));
            }

            // Coin Pill: centered on gameplay bars (showBack && showSettings), right-aligned otherwise
            bool centerCoins = showBack && showSettings;
            var coinPill = CreatePanel("CoinPill", bar, "coin_pill", true);
            if (centerCoins)
                SetAnchor(coinPill.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(304f, 80f));
            else
                SetAnchor(coinPill.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(showSettings ? -108f : 0f, 0f), new Vector2(304f, 80f));

            var coinBtn = coinPill.gameObject.AddComponent<UnityEngine.UI.Button>();
            coinBtn.targetGraphic = coinPill;
            coinPill.gameObject.AddComponent<UiButtonJuice>();
            refs.CoinButton = coinBtn;

            var coinIc = CreateImage("CoinIcon", coinPill.transform, LudoArtFactory.GetCoinSprite(), Color.white);
            SetAnchor(coinIc.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12f, 0f), new Vector2(58f, 58f));

            refs.CoinText = CreateText("CoinValue", coinPill.transform, "5,000", 33f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
            SetAnchor(refs.CoinText.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-2f, 0f), new Vector2(-148f, 58f));

            var plusBox = CreatePanel("PlusBox", coinPill.transform, "gold_white", false);
            SetAnchor(plusBox.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-9f, 0f), new Vector2(62f, 62f));
            var plusTxt = CreateText("Plus", plusBox.transform, "+", 40f, Palette.TextLight, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Warm);
            StretchFill(plusTxt.rectTransform, 0, 0, 0, 6);

            if (showSettings)
            {
                if (showBack)
                {
                    // Clean floating white gear button on gameplay screens (exact ludo.html)
                    var gearImg = CreateImage("SettingsButton", bar, LudoArtFactory.GetGearSprite(), Color.white, true);
                    SetAnchor(gearImg.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-8f, 0f), new Vector2(66f, 66f));
                    var gb = gearImg.gameObject.AddComponent<UnityEngine.UI.Button>();
                    gb.targetGraphic = gearImg;
                    gearImg.gameObject.AddComponent<UiButtonJuice>();
                    refs.SettingsButton = gb;
                }
                else
                {
                    var gearBtn = CreateGlossyButton("SettingsButton", bar, string.Empty, "blue", 28f, null);
                    SetAnchor(gearBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(90f, 90f));
                    var gearIc = CreateImage("GearIcon", gearBtn.transform, LudoArtFactory.GetGearSprite(), Color.white);
                    SetAnchor(gearIc.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 3f), new Vector2(52f, 52f));
                    refs.SettingsButton = gearBtn;
                }
            }

            return refs;
        }

        public static void BindTopBar(TopBarRefs refs, Action onBack, Action onProfileClick, Action onCoinClick, Action onSettingsClick)
        {
            if (refs == null) return;
            ApplyRedesignedTopBar(refs, onBack != null);
            BindButton(refs.BackButton, onBack);
            BindButton(refs.ProfileButton, onProfileClick);
            BindButton(refs.CoinButton, onCoinClick);
            if (refs.CoinButton != null)
            {
                bool clickable = onCoinClick != null;
                refs.CoinButton.interactable = clickable;
                var plusBox = refs.CoinButton.transform.Find("PlusBox");
                if (plusBox != null) plusBox.gameObject.SetActive(clickable);
            }
            BindButton(refs.SettingsButton, onSettingsClick);
        }

        private static void ApplyRedesignedTopBar(TopBarRefs refs, bool hasBackButton)
        {
            if (refs == null) return;
            Sprite capSpr = LudoArtFactory.GetButtonSprite("top_capsule");

            if (refs.ProfileButton != null)
            {
                var pImg = refs.ProfileButton.GetComponent<UnityEngine.UI.Image>();
                if (pImg != null) { pImg.sprite = capSpr; pImg.type = UnityEngine.UI.Image.Type.Sliced; }

                // Give the left avatar frame a sleek circular royal badge + tiny golden crown on top
                var avBox = refs.ProfileButton.transform.Find("AvatarBox")?.GetComponent<UnityEngine.UI.Image>();
                if (avBox != null)
                {
                    avBox.sprite = LudoArtFactory.GetCircleSprite();
                    avBox.type = UnityEngine.UI.Image.Type.Simple;
                    avBox.color = Palette.Hex("#1A78FF");
                    SetAnchor(avBox.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(4f, 0f), new Vector2(78f, 78f));

                    if (avBox.transform.Find("MiniCrown") == null)
                    {
                        var cr = CreateImage("MiniCrown", avBox.transform, LudoArtFactory.GetCrownSprite(), Color.white, false);
                        SetAnchor(cr.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.42f), new Vector2(0f, 4f), new Vector2(36f, 28f));
                        cr.preserveAspect = true;
                    }
                }
            }

            if (refs.CoinButton != null)
            {
                var cImg = refs.CoinButton.GetComponent<UnityEngine.UI.Image>();
                if (cImg != null) { cImg.sprite = capSpr; cImg.type = UnityEngine.UI.Image.Type.Sliced; }
            }

            if (!hasBackButton && refs.SettingsButton != null)
            {
                var sImg = refs.SettingsButton.GetComponent<UnityEngine.UI.Image>();
                if (sImg != null)
                {
                    sImg.sprite = LudoArtFactory.GetButtonSprite("meta_tile");
                    sImg.type = UnityEngine.UI.Image.Type.Sliced;
                }
            }
        }

        public static BottomNavRefs CreateBottomNavBar(Transform parent, ScreenId activeScreen)
        {
            var refs = new BottomNavRefs();
            var wrap = CreateRect("BottomNavWrap", parent);
            SetAnchor(wrap, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0f, 248f));
            refs.Root = wrap;

            // Ad Banner Strip at very bottom
            var adBg = CreateImage("AdBanner", wrap, null, Palette.Hex("#061A46"));
            SetAnchor(adBg.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0f, 74f));
            var adBorder = CreateImage("AdTopLine", adBg.transform, null, Palette.Hex("#48C2FF", 0.25f));
            SetAnchor(adBorder.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0f, 2f));
            var adTxt = CreateText("AdText", adBg.transform, "BANNER AD SPACE", 22f, Palette.Hex("#B4D4FF", 0.58f), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            StretchFill(adTxt.rectTransform);
            refs.AdBanner = adBg.gameObject;

            // Unified Continuous Royal-Sapphire Bottom Nav Bar with 5 flush tabs (active tab protrudes taller in royal gold!)
            var navBg = CreateImage("NavBarBg", wrap, null, Palette.Hex("#0B3587"));
            SetAnchor(navBg.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 74f), new Vector2(0f, 174f));

            var topLine = CreateImage("NavTopLine", wrap, null, Palette.Hex("#FFE27A"));
            SetAnchor(topLine.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 244f), new Vector2(0f, 5f));

            var tabsHost = CreateRect("NavTabs", wrap);
            SetAnchor(tabsHost, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 74f), new Vector2(0f, 174f));

            RectTransform activeTabRt = null;

            UnityEngine.UI.Button AddTab(int index, string id, string label, bool isActive, Sprite iconSpr, string topBadgeKind)
            {
                float xMin = index * 0.2f;
                float xMax = (index + 1) * 0.2f;

                var tabImg = CreatePanel($"Tab_{id}", tabsHost, isActive ? "nav_active" : "nav_idle", true);
                var rt = tabImg.rectTransform;
                rt.anchorMin = new Vector2(xMin, 0f);
                rt.anchorMax = new Vector2(xMax, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = Vector2.zero;
                // Active tab pops taller (+32px above the blue bar) exactly matching ludo.html .nav-tab.active!
                rt.sizeDelta = new Vector2(isActive ? 4f : 0f, isActive ? 204f : 170f);

                var btn = tabImg.gameObject.AddComponent<UnityEngine.UI.Button>();
                btn.targetGraphic = tabImg;
                tabImg.gameObject.AddComponent<UiButtonJuice>();

                float iconSz = isActive ? 116f : 92f;
                var ic = CreateImage("Icon", rt, iconSpr, Color.white);
                SetAnchor(ic.rectTransform, new Vector2(0.5f, isActive ? 0.61f : 0.62f), new Vector2(0.5f, isActive ? 0.61f : 0.62f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(iconSz, iconSz));
                ic.preserveAspect = true;

                var txt = CreateText("Label", rt, label, isActive ? 24f : 19f, isActive ? Color.white : Palette.Hex("#DDF0FF"), TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
                SetAnchor(txt.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, 10f), new Vector2(-8f, 38f));

                if (topBadgeKind == "NEW")
                {
                    var badge = CreatePanel("BadgeNew", rt, "tag_red", false);
                    SetAnchor(badge.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(114f, 44f));
                    var bt = CreateText("Txt", badge.transform, "NEW!", 21f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.Small);
                    StretchFill(bt.rectTransform, 4, 4, 2, 4);
                }
                else if (topBadgeKind == "FREE")
                {
                    // Green Free pill with yellow coin dot + red '!' dot top-right (exact ludo.html)
                    var pill = CreatePanel("BadgeFree", rt, "tag_free", false);
                    SetAnchor(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-6f, 12f), new Vector2(118f, 44f));
                    var dot = CreateImage("CoinDot", pill.transform, LudoArtFactory.GetCircleSprite(), Palette.GoldBright);
                    SetAnchor(dot.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12f, 0f), new Vector2(22f, 22f));
                    var bt = CreateText("Txt", pill.transform, "Free", 21f, Color.white, TextAlignmentOptions.Left, FontStyles.Bold, TextStroke.Small);
                    SetAnchor(bt.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(20f, 0f), new Vector2(-38f, -4f));

                    var notif = CreateCircularBadge("ShopNotif", rt, "!", 42f, false, 23f);
                    SetAnchor(notif.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-24f, -24f), new Vector2(42f, 42f));
                }

                if (isActive) activeTabRt = rt;
                return btn;
            }

            refs.TabSoonLeft  = AddTab(0, "SoonLeft",  "REWARDS",   false,                              LudoArtFactory.GetNavRewardsSprite(), null);
            refs.TabInventory = AddTab(1, "Inventory", "INVENTORY", activeScreen == ScreenId.Inventory, LudoArtFactory.GetNavDiceSprite(),    "NEW");
            refs.TabHome      = AddTab(2, "Home",      "HOME",      activeScreen == ScreenId.Lobby,     LudoArtFactory.GetNavHomeSprite(),    null);
            refs.TabShop      = AddTab(3, "Shop",      "SHOP",      activeScreen == ScreenId.Shop,      LudoArtFactory.GetNavShopSprite(),    "FREE");
            refs.TabSoonRight = AddTab(4, "SoonRight", "EVENTS",    false,                              LudoArtFactory.GetNavEventsSprite(),  null);

            // Bring protruding active golden tab to front so its bright gold border overlaps neighbors cleanly
            if (activeTabRt != null) activeTabRt.SetAsLastSibling();

            ApplyRedesignedBottomNav(refs);
            return refs;
        }

        public static void BindBottomNavBar(BottomNavRefs refs, Action<ScreenId> onScreen, Action<ModalId> onModal, Action onComingSoonFallback = null)
        {
            if (refs == null) return;
            ApplyRedesignedBottomNav(refs);
            BindButton(refs.TabSoonLeft,  () => onModal?.Invoke(ModalId.DailyRewards));
            BindButton(refs.TabInventory, () => onScreen?.Invoke(ScreenId.Inventory));
            BindButton(refs.TabHome,      () => onScreen?.Invoke(ScreenId.Lobby));
            BindButton(refs.TabShop,      () => onScreen?.Invoke(ScreenId.Shop));
            BindButton(refs.TabSoonRight, () =>
            {
                if (onComingSoonFallback != null) onComingSoonFallback.Invoke();
                else onModal?.Invoke(ModalId.DiwaliSpecial);
            });
        }

        /// <summary>
        /// Upgrades baked Bottom Navigation Bars across Lobby, Inventory, and Shop at runtime (zero Main.unity edits):
        /// floating rounded royal-blue dock with luminous cyan border, protruding glowing golden rounded-square active
        /// tab, thin tab dividers, capsule NEW/Free badges, and proper REWARDS / INVENTORY / HOME / SHOP / EVENTS labels.
        /// </summary>
        public static void ApplyRedesignedBottomNav(BottomNavRefs refs)
        {
            if (refs == null || refs.Root == null) return;

            var navBg = refs.Root.Find("NavBarBg")?.GetComponent<UnityEngine.UI.Image>();
            if (navBg != null)
            {
                navBg.sprite = LudoArtFactory.GetButtonSprite("nav_dock_bg");
                navBg.type = UnityEngine.UI.Image.Type.Sliced;
                navBg.color = Color.white;
            }

            // Hide legacy straight yellow top bar line — floating dock sprite now has its own cyan-rimmed rounded border
            var topLine = refs.Root.Find("NavTopLine");
            if (topLine != null) topLine.gameObject.SetActive(false);

            // Add subtle translucent vertical dividers between the 5 tab slots inside the floating dock
            var tabsHost = refs.Root.Find("NavTabs");
            if (tabsHost != null && tabsHost.Find("DockDiv_1") == null)
            {
                for (int d = 1; d <= 4; d++)
                {
                    var div = CreateImage($"DockDiv_{d}", tabsHost, null, new Color(0.55f, 0.85f, 1f, 0.24f), false);
                    float xFrac = d * 0.2f;
                    SetAnchor(div.rectTransform, new Vector2(xFrac, 0.5f), new Vector2(xFrac, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 94f));
                    div.transform.SetAsFirstSibling();
                }
            }

            Sprite activePillSpr = LudoArtFactory.GetButtonSprite("nav_active_pill");
            Sprite goldHaloSpr   = LudoArtFactory.GetGoldenGlowHaloSprite();
            RectTransform activeTabRt = null;

            void PolishTab(UnityEngine.UI.Button tabBtn, string properLabel, Sprite iconSpr)
            {
                if (tabBtn == null) return;
                var rt = tabBtn.GetComponent<RectTransform>();
                bool isActive = rt != null && rt.sizeDelta.y > 175f;

                var bg = tabBtn.GetComponent<UnityEngine.UI.Image>();
                if (bg != null)
                {
                    if (isActive)
                    {
                        bg.sprite = activePillSpr;
                        bg.type = UnityEngine.UI.Image.Type.Sliced;
                        bg.color = Color.white;
                        if (rt != null)
                        {
                            rt.anchoredPosition = new Vector2(0f, -6f);
                            rt.sizeDelta = new Vector2(6f, 184f);
                        }
                        if (tabBtn.transform.Find("ActiveGoldGlow") == null)
                        {
                            var halo = CreateImage("ActiveGoldGlow", tabBtn.transform, goldHaloSpr, Color.white, false);
                            SetAnchor(halo.rectTransform, new Vector2(0.5f, 0.56f), new Vector2(0.5f, 0.56f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(268f, 238f));
                            halo.transform.SetAsFirstSibling();
                        }
                        activeTabRt = rt;
                    }
                    else
                    {
                        bg.sprite = null;
                        bg.color = Color.clear;
                        if (rt != null)
                        {
                            rt.anchoredPosition = Vector2.zero;
                            rt.sizeDelta = new Vector2(0f, 152f);
                        }
                    }
                }

                var ic = tabBtn.transform.Find("Icon")?.GetComponent<UnityEngine.UI.Image>();
                if (ic != null)
                {
                    if (iconSpr != null) ic.sprite = iconSpr;
                    ic.preserveAspect = true;
                    float sz = isActive ? 102f : 80f;
                    SetAnchor(ic.rectTransform, new Vector2(0.5f, isActive ? 0.62f : 0.61f), new Vector2(0.5f, isActive ? 0.62f : 0.61f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(sz, sz));
                }

                var lbl = tabBtn.transform.Find("Label")?.GetComponent<TextMeshProUGUI>();
                if (lbl != null)
                {
                    lbl.text = properLabel;
                    lbl.enableAutoSizing = true;
                    lbl.fontSizeMin = 13f;
                    lbl.fontSizeMax = isActive ? 24f : 18f;
                    lbl.textWrappingMode = TextWrappingModes.NoWrap;
                    lbl.color = isActive ? Color.white : Palette.Hex("#EAF6FF");
                    SetAnchor(lbl.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, isActive ? 16f : 14f), new Vector2(-10f, 34f));
                }
            }

            PolishTab(refs.TabSoonLeft,  LocalizationManager.T("nav.rewards",   "REWARDS"),   LudoArtFactory.GetNavRewardsSprite());
            PolishTab(refs.TabInventory, LocalizationManager.T("nav.inventory", "INVENTORY"), LudoArtFactory.GetNavDiceSprite());
            PolishTab(refs.TabHome,      LocalizationManager.T("nav.home",      "HOME"),      LudoArtFactory.GetNavHomeSprite());
            PolishTab(refs.TabShop,      LocalizationManager.T("nav.shop",      "SHOP"),      LudoArtFactory.GetNavShopSprite());
            PolishTab(refs.TabSoonRight, LocalizationManager.T("nav.events",    "EVENTS"),    LudoArtFactory.GetNavEventsSprite());

            if (activeTabRt != null) activeTabRt.SetAsLastSibling();

            // Polish Inventory "NEW" and Shop "Free" capsule pills straddling the top edge of the floating dock
            if (refs.TabInventory != null)
            {
                var newPill = refs.TabInventory.transform.Find("BadgeNew")?.GetComponent<UnityEngine.UI.Image>();
                if (newPill != null)
                {
                    newPill.sprite = LudoArtFactory.GetButtonSprite("tag_red_pill");
                    newPill.type = UnityEngine.UI.Image.Type.Sliced;
                    SetAnchor(newPill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(106f, 40f));
                    var nt = newPill.transform.Find("Txt")?.GetComponent<TextMeshProUGUI>();
                    if (nt != null) nt.text = "NEW";
                }
            }

            if (refs.TabShop != null)
            {
                var freePill = refs.TabShop.transform.Find("BadgeFree")?.GetComponent<UnityEngine.UI.Image>();
                if (freePill != null)
                {
                    freePill.sprite = LudoArtFactory.GetButtonSprite("tag_green_pill");
                    freePill.type = UnityEngine.UI.Image.Type.Sliced;
                    SetAnchor(freePill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(114f, 40f));
                }

                var notif = refs.TabShop.transform.Find("ShopNotif") as RectTransform;
                if (notif != null)
                {
                    SetAnchor(notif, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-24f, -22f), new Vector2(38f, 38f));
                    var nt = notif.Find("Txt")?.GetComponent<TextMeshProUGUI>();
                    if (nt != null) { nt.fontSize = 22f; nt.lineSpacing = 0f; }
                }
            }

            // Keep bottom dock floating cleanly near y = 16 by default (lifted above 74px native mobile Banner Ad when active).
            SyncBottomNavDock(refs, showBannerSlot: false);
        }

        /// <summary>
        /// Docks the floating rounded Bottom Navigation Bar cleanly at y = 16 whenever no native mobile
        /// Banner Ad occupies the bottom strip, or lifts it cleanly above the 74px Banner strip when live mobile
        /// banners are active so ads never overlap navigation tabs.
        /// </summary>
        public static void SyncBottomNavDock(BottomNavRefs refs, bool showBannerSlot)
        {
            if (refs == null || refs.Root == null) return;
            float navBottomY = showBannerSlot ? 80f : 16f;

            if (refs.AdBanner != null)
                refs.AdBanner.SetActive(showBannerSlot);

            var navBg = refs.Root.Find("NavBarBg") as RectTransform;
            if (navBg != null)
                SetAnchor(navBg, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, navBottomY), new Vector2(-32f, 152f));

            var tabsHost = refs.Root.Find("NavTabs") as RectTransform;
            if (tabsHost != null)
                SetAnchor(tabsHost, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0f, navBottomY), new Vector2(-36f, 152f));

            var topLine = refs.Root.Find("NavTopLine");
            if (topLine != null) topLine.gameObject.SetActive(false);
        }

        public static void RefreshBottomNavBadges(BottomNavRefs refs, bool adsEnabled, bool? reserveNativeBannerSlot = null)
        {
            if (refs == null) return;
            UpdateBottomNavLabels(refs);
            if (refs.TabShop != null)
            {
                var freeBadge = refs.TabShop.transform.Find("BadgeFree");
                if (freeBadge != null) freeBadge.gameObject.SetActive(adsEnabled);
                var notifDot = refs.TabShop.transform.Find("ShopNotif");
                if (notifDot != null) notifDot.gameObject.SetActive(adsEnabled);
            }
            bool showSlot = reserveNativeBannerSlot.HasValue
                ? reserveNativeBannerSlot.Value
                : (refs.AdBanner != null && refs.AdBanner.activeSelf);
            SyncBottomNavDock(refs, showSlot);

            // Hide baked "BANNER AD SPACE" placeholder label when live ads are enabled so the clean dark navy
            // backdrop sits behind the native AdMob / Unity Ads adaptive banner without showing placeholder text.
            if (adsEnabled && refs.AdBanner != null)
            {
                var adTxt = refs.AdBanner.transform.Find("AdText")?.GetComponent<TextMeshProUGUI>();
                if (adTxt != null && !string.IsNullOrEmpty(adTxt.text))
                    adTxt.text = string.Empty;
            }
        }

        public static void UpdateBottomNavLabels(BottomNavRefs refs)
        {
            if (refs == null) return;
            void SetTabLabel(UnityEngine.UI.Button tabBtn, string text)
            {
                if (tabBtn == null) return;
                var lbl = tabBtn.transform.Find("Label")?.GetComponent<TextMeshProUGUI>();
                if (lbl != null) lbl.text = text;
            }
            SetTabLabel(refs.TabSoonLeft,  LocalizationManager.T("nav.rewards",   "REWARDS"));
            SetTabLabel(refs.TabInventory, LocalizationManager.T("nav.inventory", "INVENTORY"));
            SetTabLabel(refs.TabHome,      LocalizationManager.T("nav.home",      "HOME"));
            SetTabLabel(refs.TabShop,      LocalizationManager.T("nav.shop",      "SHOP"));
            SetTabLabel(refs.TabSoonRight, LocalizationManager.T("nav.events",    "EVENTS"));
        }
    }
}
