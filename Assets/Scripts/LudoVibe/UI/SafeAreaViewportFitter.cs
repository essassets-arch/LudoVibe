using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    public readonly struct SafeAreaViewportLayout
    {
        public readonly Vector2 AnchoredPosition;
        public readonly float UniformScale;
        public readonly Vector2 SizeDelta;
        public readonly float TopInset;
        public readonly float BottomInset;
        public readonly bool IsFullScreenPortrait;

        public SafeAreaViewportLayout(
            Vector2 anchoredPosition,
            float uniformScale,
            Vector2 sizeDelta,
            float topInset,
            float bottomInset,
            bool isFullScreenPortrait)
        {
            AnchoredPosition = anchoredPosition;
            UniformScale = uniformScale;
            SizeDelta = sizeDelta;
            TopInset = topInset;
            BottomInset = bottomInset;
            IsFullScreenPortrait = isFullScreenPortrait;
        }
    }

    /// <summary>
    /// Pure mathematical full-screen &amp; safe-area layout solver for LUDORA's 1080x1920 Expand-scaled UI.
    /// - On portrait mobile phones (16:9, 18:9, 19.5:9, 20:9, 21:9), expands PortraitViewport edge-to-edge
    ///   (zero black bars) while computing exact top (notch/punch-hole) and bottom (gesture bar) HUD insets.
    /// - On short notched displays where safe height &lt; 1920, uniformly scales inside safe bounds so nothing clips.
    /// - On desktop/landscape screens (16:9 PC), preserves the centered 1080x1920 framed portrait chassis.
    /// </summary>
    public static class SafeAreaViewportMath
    {
        public const float ReferenceWidth = 1080f;
        public const float ReferenceHeight = 1920f;
        private const float MaxPhonePortraitAspect = 0.65f;

        public static SafeAreaViewportLayout ComputeLayout(int screenWidth, int screenHeight, Rect safeArea)
        {
            var identitySize = new Vector2(ReferenceWidth, ReferenceHeight);
            if (screenWidth <= 0 || screenHeight <= 0 || safeArea.width <= 0f || safeArea.height <= 0f)
                return new SafeAreaViewportLayout(Vector2.zero, 1f, identitySize, 0f, 0f, false);

            // CanvasScaler (ScaleWithScreenSize / Expand) scale factor
            float canvasScale = Mathf.Min(screenWidth / ReferenceWidth, screenHeight / ReferenceHeight);
            if (canvasScale <= 0.0001f)
                return new SafeAreaViewportLayout(Vector2.zero, 1f, identitySize, 0f, 0f, false);

            float canvasW = screenWidth / canvasScale;
            float canvasH = screenHeight / canvasScale;

            float topInset = Mathf.Max(0f, (screenHeight - safeArea.yMax) / canvasScale);
            float bottomInset = Mathf.Max(0f, safeArea.yMin / canvasScale);
            float safeCanvasH = canvasH - topInset - bottomInset;

            float aspect = (float)screenWidth / screenHeight;
            bool isPhonePortrait = screenHeight > screenWidth && aspect <= MaxPhonePortraitAspect;

            // Modern tall portrait phones (18:9, 19.5:9, 20:9, 21:9) & full-screen 9:16 phones:
            // Fill 100% edge-to-edge with zero black bars; HUD anchors pad cleanly by TopInset / BottomInset.
            if (isPhonePortrait && safeCanvasH >= ReferenceHeight - 0.5f)
            {
                return new SafeAreaViewportLayout(
                    anchoredPosition: Vector2.zero,
                    uniformScale: 1f,
                    sizeDelta: new Vector2(canvasW, canvasH),
                    topInset: topInset,
                    bottomInset: bottomInset,
                    isFullScreenPortrait: true);
            }

            // Convert pixel safeArea into centered canvas reference coordinates
            float safeLeft = safeArea.xMin / canvasScale - canvasW * 0.5f;
            float safeRight = safeArea.xMax / canvasScale - canvasW * 0.5f;
            float safeBottom = safeArea.yMin / canvasScale - canvasH * 0.5f;
            float safeTop = safeArea.yMax / canvasScale - canvasH * 0.5f;

            // Intersect with default centered 1080x1920 portrait box [-540..+540, -960..+960]
            float halfW = ReferenceWidth * 0.5f;
            float halfH = ReferenceHeight * 0.5f;

            float availLeft = Mathf.Max(-halfW, safeLeft);
            float availRight = Mathf.Min(halfW, safeRight);
            float availBottom = Mathf.Max(-halfH, safeBottom);
            float availTop = Mathf.Min(halfH, safeTop);

            float availW = Mathf.Max(1f, availRight - availLeft);
            float availH = Mathf.Max(1f, availTop - availBottom);

            if (availW >= ReferenceWidth - 0.5f && availH >= ReferenceHeight - 0.5f)
                return new SafeAreaViewportLayout(Vector2.zero, 1f, identitySize, 0f, 0f, isPhonePortrait);

            float fitScale = Mathf.Clamp(Mathf.Min(availW / ReferenceWidth, availH / ReferenceHeight), 0.5f, 1f);
            float centerX = (availLeft + availRight) * 0.5f;
            float centerY = (availBottom + availTop) * 0.5f;

            return new SafeAreaViewportLayout(new Vector2(centerX, centerY), fitScale, identitySize, 0f, 0f, false);
        }
    }

    /// <summary>
    /// Runtime-only MonoBehaviour attached dynamically to PortraitViewport by LudoVibeApp (zero scene edits).
    /// Expands PortraitViewport edge-to-edge full screen on portrait Android/iOS phones while padding top/bottom
    /// HUD chrome cleanly inside Screen.safeArea and preserving centered 9:16 framing on desktop/landscape displays.
    /// </summary>
    public sealed class SafeAreaViewportFitter : MonoBehaviour
    {
        private RectTransform _viewport;
        private RectTransform _frameShadow;
        private Rect _lastSafeArea = new Rect(-1f, -1f, -1f, -1f);
        private int _lastScreenW = -1;
        private int _lastScreenH = -1;

        private readonly Dictionary<RectTransform, Vector2> _baseAnchoredPos = new Dictionary<RectTransform, Vector2>();
        private readonly Dictionary<RectTransform, Vector2> _baseOffsetMin = new Dictionary<RectTransform, Vector2>();
        private readonly Dictionary<RectTransform, Vector2> _baseOffsetMax = new Dictionary<RectTransform, Vector2>();

        public SafeAreaViewportLayout CurrentLayout { get; private set; }

        public void Bind(RectTransform portraitViewport, RectTransform frameShadow = null)
        {
            _viewport = portraitViewport;
            _frameShadow = frameShadow;
            Apply(force: true);
        }

        private void Update()
        {
            Apply(force: false);
        }

        public void Apply(bool force)
        {
            if (_viewport == null) return;
            ApplyForResolution(Screen.width, Screen.height, Screen.safeArea, force);
        }

        public void ApplyForResolution(int w, int h, Rect safe, bool force = true)
        {
            if (_viewport == null) return;
            if (!force && w == _lastScreenW && h == _lastScreenH && safe == _lastSafeArea)
                return;

            _lastScreenW = w;
            _lastScreenH = h;
            _lastSafeArea = safe;

            var layout = SafeAreaViewportMath.ComputeLayout(w, h, safe);
            CurrentLayout = layout;

            _viewport.anchoredPosition = layout.AnchoredPosition;
            _viewport.sizeDelta = layout.SizeDelta;
            _viewport.localScale = new Vector3(layout.UniformScale, layout.UniformScale, 1f);

            if (_frameShadow != null)
            {
                bool showDesktopFrame = !layout.IsFullScreenPortrait;
                if (_frameShadow.gameObject.activeSelf != showDesktopFrame)
                    _frameShadow.gameObject.SetActive(showDesktopFrame);
                if (showDesktopFrame)
                {
                    _frameShadow.anchoredPosition = layout.AnchoredPosition;
                    _frameShadow.localScale = new Vector3(layout.UniformScale, layout.UniformScale, 1f);
                }
            }

            ApplyHudSafeInsets(layout.TopInset, layout.BottomInset);
        }

        private void ApplyHudSafeInsets(float topInset, float bottomInset)
        {
            if (_viewport == null) return;

            // Screen_Lobby
            var lobby = _viewport.Find("Screen_Lobby");
            if (lobby != null)
            {
                ShiftY(lobby.Find("TopBar") as RectTransform, -topInset);
                ShiftY(lobby.Find("HeroRow") as RectTransform, -topInset);
                ApplyBottomNavInset(lobby.Find("BottomNavWrap") as RectTransform, bottomInset);
            }

            // Screen_Shop
            var shop = _viewport.Find("Screen_Shop");
            if (shop != null)
            {
                ShiftY(shop.Find("ShopAwning") as RectTransform, -topInset);
                ApplyTopBleed(shop as RectTransform, "ShopNotchBleed", topInset, Palette.Hex("#B81422"));
                ShiftY(shop.Find("TopBar") as RectTransform, -topInset);
                PadStretchVertical(shop.Find("ShopScroll") as RectTransform, topInset, bottomInset);
                ApplyBottomNavInset(shop.Find("BottomNavWrap") as RectTransform, bottomInset);
            }

            // Screen_Inventory
            var inv = _viewport.Find("Screen_Inventory");
            if (inv != null)
            {
                ShiftY(inv.Find("TopBar") as RectTransform, -topInset);
                ShiftY(inv.Find("TabsRow") as RectTransform, -topInset);
                PadStretchVertical(inv.Find("InvPanel") as RectTransform, topInset, bottomInset);
                ApplyBottomNavInset(inv.Find("BottomNavWrap") as RectTransform, bottomInset);
            }

            // Screen_Ludo
            var ludo = _viewport.Find("Screen_Ludo");
            if (ludo != null)
            {
                ShiftY(ludo.Find("TopBar") as RectTransform, -topInset);
                ShiftY(ludo.Find("QuickReactionsBar") as RectTransform, bottomInset);
            }

            // Screen_SnakeLadder
            var snake = _viewport.Find("Screen_SnakeLadder");
            if (snake != null)
            {
                ShiftY(snake.Find("TopBar") as RectTransform, -topInset);
                ShiftY(snake.Find("QuickSkinBar") as RectTransform, bottomInset);
            }

            // Dev diagnostics pill (if present in Dev/Editor builds)
            ShiftY(_viewport.Find("OnlineDiagToggle") as RectTransform, -topInset);
            ShiftY(_viewport.Find("OnlineDiagPanel") as RectTransform, -topInset);
        }

        private void ShiftY(RectTransform rt, float deltaY)
        {
            if (rt == null) return;
            if (!_baseAnchoredPos.TryGetValue(rt, out Vector2 basePos))
            {
                basePos = rt.anchoredPosition;
                _baseAnchoredPos[rt] = basePos;
            }
            rt.anchoredPosition = new Vector2(basePos.x, basePos.y + deltaY);
        }

        private void PadStretchVertical(RectTransform rt, float topPad, float bottomPad)
        {
            if (rt == null) return;
            if (!_baseOffsetMin.TryGetValue(rt, out Vector2 baseMin))
            {
                baseMin = rt.offsetMin;
                _baseOffsetMin[rt] = baseMin;
            }
            if (!_baseOffsetMax.TryGetValue(rt, out Vector2 baseMax))
            {
                baseMax = rt.offsetMax;
                _baseOffsetMax[rt] = baseMax;
            }
            rt.offsetMin = new Vector2(baseMin.x, baseMin.y + bottomPad);
            rt.offsetMax = new Vector2(baseMax.x, baseMax.y - topPad);
        }

        private void ApplyBottomNavInset(RectTransform navWrap, float bottomInset)
        {
            if (navWrap == null) return;
            ShiftY(navWrap, bottomInset);

            var existing = navWrap.parent != null ? navWrap.parent.Find("NavBottomSafeBleed") : null;
            if (bottomInset <= 0.5f)
            {
                if (existing != null) existing.gameObject.SetActive(false);
                return;
            }

            Image bleedImg;
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                bleedImg = existing.GetComponent<Image>();
            }
            else
            {
                bleedImg = UiKit.CreateImage("NavBottomSafeBleed", navWrap.parent, null, Palette.Hex("#0F5CD1"), false);
                bleedImg.transform.SetSiblingIndex(navWrap.GetSiblingIndex());
            }
            if (bleedImg != null)
            {
                UiKit.SetAnchor(bleedImg.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, bottomInset + 6f));
            }
        }

        private static void ApplyTopBleed(RectTransform screenRoot, string name, float topInset, Color color)
        {
            if (screenRoot == null) return;
            var existing = screenRoot.Find(name);
            if (topInset <= 0.5f)
            {
                if (existing != null) existing.gameObject.SetActive(false);
                return;
            }
            Image img;
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                img = existing.GetComponent<Image>();
            }
            else
            {
                img = UiKit.CreateImage(name, screenRoot, null, color, false);
                var awning = screenRoot.Find("ShopAwning");
                if (awning != null) img.transform.SetSiblingIndex(awning.GetSiblingIndex());
            }
            if (img != null)
                UiKit.SetAnchor(img.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, topInset + 4f));
        }
    }
}
