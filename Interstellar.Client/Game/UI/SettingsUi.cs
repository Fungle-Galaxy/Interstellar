using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

internal static partial class SettingsUi
{
    public static readonly Color32 Accent = new(34, 211, 238, 255);
    public static readonly Color32 AccentSoft = new(34, 211, 238, 90);
    public static readonly Color32 AccentFaint = new(34, 211, 238, 28);
    public static readonly Color32 AccentGlow = new(34, 211, 238, 64);
    public static readonly Color32 PanelOuter = new(12, 15, 20, 235);
    public static readonly Color32 PanelInner = new(20, 25, 33, 235);
    public static readonly Color32 PanelTop = new(31, 39, 51, 240);
    public static readonly Color32 PanelBottom = new(15, 19, 26, 240);
    public static readonly Color32 PanelShadow = new(0, 0, 0, 170);
    public static readonly Color32 RailSurface = new(9, 11, 15, 235);
    public static readonly Color32 HeaderSurface = new(16, 20, 27, 245);
    public static readonly Color32 HeaderTop = new(26, 33, 44, 250);
    public static readonly Color32 HeaderBottom = new(14, 18, 25, 250);
    public static readonly Color32 TopHighlight = new(150, 170, 195, 32);
    public static readonly Color32 Divider = new(120, 138, 160, 26);
    public static readonly Color32 TextPrimary = new(228, 235, 245, 255);
    public static readonly Color32 TextBright = new(244, 249, 255, 255);
    public static readonly Color32 TextMuted = new(140, 156, 178, 255);
    public static readonly Color32 TextFaint = new(96, 110, 130, 255);
    public static readonly Color32 TrackBg = new(38, 46, 60, 255);
    public static readonly Color32 ControlBg = new(28, 34, 44, 255);
    public static readonly Color32 ControlHover = new(44, 53, 67, 255);
    public static readonly Color32 RowHover = new(255, 255, 255, 12);
    public static readonly Color32 KnobOff = new(150, 162, 180, 255);
    public static readonly Color32 ToggleOffTrack = new(46, 54, 68, 255);
    public static readonly Color32 CloseHover = new(230, 88, 96, 255);
    public static readonly Color32 Danger = new(230, 88, 96, 255);
    public static readonly Color32 DangerDim = new(70, 34, 38, 255);
    public static readonly Color32 Clear = new(0, 0, 0, 0);

    private static readonly Color32 LevelMeterGreen = new(77, 217, 107, 240);
    private static readonly Color32 LevelMeterYellow = new(242, 214, 64, 240);
    private static readonly Color32 LevelMeterRed = new(245, 64, 56, 240);
    private const float LevelMeterRelease = 1.6f;

    private static readonly Dictionary<uint, Sprite> _solid = new();
    private static Sprite? _rounded;
    private static Sprite? _roundedSoft;
    private static Sprite? _glow;
    private static Sprite? _gradPanel;
    private static Sprite? _gradHeader;
    private static TMP_FontAsset? _font;
    private static GameObject? _canvasRoot;
    private static Canvas? _canvas;
    private static RectTransform? _tooltipRoot;
    private static CanvasGroup? _tooltipGroup;
    private static TextMeshProUGUI? _tooltipText;
    private static bool _tooltipRequested;

    public static readonly Color32 Backdrop = new(0, 0, 0, 150);

    public static bool AnyPanelOpen =>
        VoiceSettingsPanel.IsOpen || InputBlockPatch.IsAnyVoiceWindowOpen;

    private static bool _swallowActive;
    private static bool _swallowSawRelease;
    private static int _swallowFrame = -1000;
    private const int SwallowMaxFrames = 20;
    public static void SwallowClick() { _swallowActive = true; _swallowSawRelease = false; _swallowFrame = Time.frameCount; }
    private static bool SwallowBlocking => _swallowActive && Time.frameCount - _swallowFrame < SwallowMaxFrames;
    public static bool BlockGameInput => AnyPanelOpen || SwallowBlocking;

    internal static bool IsCapturingKey => RebindRow.IsCapturing;

    internal static bool SuppressGlobalHotkeys
        => IsCapturingKey || RebindRow.ShouldSuppressKeybinds;
    private static void UpdateSwallow()
    {
        if (!_swallowActive) return;
        if (Time.frameCount - _swallowFrame >= SwallowMaxFrames) { _swallowActive = false; return; }
        if (Input.GetMouseButton(0)) return;
        if (_swallowSawRelease) _swallowActive = false;
        else _swallowSawRelease = true;
    }

    private static int _tickFrame = -1;
    private static bool _deviceTickError;
    private static bool _panelTickError;

    public static void Tick()
    {
        int frame = Time.frameCount;
        if (frame == _tickFrame) return;
        _tickFrame = frame;
        UpdateSwallow();
        BeginTooltipFrame();

        try { VoiceDeviceTest.Tick(); }
        catch (Exception e)
        {
            if (!_deviceTickError)
            {
                _deviceTickError = true;
                InterstellarPlugin.Logger?.LogWarning("[UI] device tick: " + e.Message);
            }
        }

        try { VoiceSettingsPanel.Tick(); }
        catch (Exception e)
        {
            if (!_panelTickError)
            {
                _panelTickError = true;
                InterstellarPlugin.Logger?.LogWarning("[UI] panel tick: " + e.Message);
            }
        }
        EndTooltipFrame();
    }

    private static void BeginTooltipFrame() => _tooltipRequested = false;

    private static void EndTooltipFrame()
    {
        if (_tooltipRoot == null || _tooltipGroup == null) return;
        if (!_tooltipRequested)
        {
            _tooltipGroup.alpha = 0f;
            _tooltipRoot.gameObject.SetActive(false);
            return;
        }

        _tooltipRoot.SetAsLastSibling();
    }

    internal static void RequestTooltip(
        string title,
        string description,
        bool plainTextDescription = false)
    {
        if (string.IsNullOrWhiteSpace(description)) return;
        EnsureTooltip();
        if (_tooltipRoot == null || _tooltipGroup == null || _tooltipText == null) return;

        _tooltipRequested = true;
        _tooltipRoot.gameObject.SetActive(true);
        _tooltipGroup.alpha = 1f;
        string body = plainTextDescription
            ? $"<noparse>{description}</noparse>"
            : description;
        _tooltipText.text = string.IsNullOrWhiteSpace(title)
            ? body
            : $"<b>{title}</b>\n<size=86%><color=#B5C2D4>{body}</color></size>";

        _tooltipRoot.sizeDelta = new Vector2(420f, 80f);
        _tooltipText.ForceMeshUpdate();
        float height = Mathf.Clamp(_tooltipText.preferredHeight + 28f, 62f, 260f);
        _tooltipRoot.sizeDelta = new Vector2(420f, height);

        if (!LocalPoint(CanvasRect, out var mouse)) return;
        var canvasRect = CanvasRect.rect;
        float halfW = _tooltipRoot.sizeDelta.x * 0.5f;
        float halfH = _tooltipRoot.sizeDelta.y * 0.5f;
        float x = mouse.x + 22f + halfW;
        if (x + halfW > canvasRect.xMax - 12f)
            x = mouse.x - 22f - halfW;
        float y = mouse.y - 18f - halfH;
        x = Mathf.Clamp(x, canvasRect.xMin + halfW + 12f, canvasRect.xMax - halfW - 12f);
        y = Mathf.Clamp(y, canvasRect.yMin + halfH + 12f, canvasRect.yMax - halfH - 12f);
        _tooltipRoot.anchoredPosition = new Vector2(x, y);
    }

    private static void EnsureTooltip()
    {
        EnsureCanvas();
        if (_tooltipRoot != null && _tooltipGroup != null && _tooltipText != null) return;

        _tooltipRoot = Rect("Interstellar_Tooltip", Canvas.transform);
        _tooltipRoot.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        _tooltipRoot.sizeDelta = new Vector2(420f, 80f);

        var shadow = GlowImage("TooltipShadow", _tooltipRoot, new Color32(0, 0, 0, 165));
        shadow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        shadow.rectTransform.offsetMin = new Vector2(-18f, -22f);
        shadow.rectTransform.offsetMax = new Vector2(18f, 14f);

        var backgroundRt = Rect("TooltipBackground", _tooltipRoot);
        backgroundRt.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        backgroundRt.offsetMin = Vector2.zero;
        backgroundRt.offsetMax = Vector2.zero;
        var background = backgroundRt.gameObject.AddComponent<Image>();
        background.sprite = Rounded();
        background.type = Image.Type.Sliced;
        background.color = new Color32(18, 23, 31, 252);
        background.raycastTarget = false;

        var accent = Panel("TooltipAccent", _tooltipRoot, Accent, true);
        accent.rectTransform.Anchor(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f));
        accent.rectTransform.sizeDelta = new Vector2(3f, -20f);
        accent.rectTransform.anchoredPosition = new Vector2(7f, 0f);

        _tooltipText = Text("TooltipText", _tooltipRoot, "", 18f,
            TextPrimary, TextAlignmentOptions.TopLeft);
        _tooltipText.enableWordWrapping = true;
        _tooltipText.overflowMode = TextOverflowModes.Overflow;
        _tooltipText.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        _tooltipText.rectTransform.offsetMin = new Vector2(20f, 14f);
        _tooltipText.rectTransform.offsetMax = new Vector2(-16f, -14f);

        _tooltipGroup = _tooltipRoot.gameObject.AddComponent<CanvasGroup>();
        _tooltipGroup.interactable = false;
        _tooltipGroup.blocksRaycasts = false;
        _tooltipGroup.alpha = 0f;
        _tooltipRoot.gameObject.SetActive(false);
    }

    public static void RaiseAbove(Transform panel, Transform? extra = null)
    {
        panel.SetAsLastSibling();
        if (extra != null) extra.SetAsLastSibling();
    }

    public static Canvas Canvas
    {
        get { EnsureCanvas(); return _canvas!; }
    }

    public static RectTransform CanvasRect
    {
        get { EnsureCanvas(); return _canvas!.GetComponent<RectTransform>(); }
    }

    public static void EnsureCanvas()
    {
        if (_canvasRoot != null && _canvas != null)
        {
            EnsureDriver();
            return;
        }
        _canvas = null;
        _canvasRoot = null;

        _canvasRoot = new GameObject("Interstellar_UICanvas");
        Object.DontDestroyOnLoad(_canvasRoot);
        _canvasRoot.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        _canvasRoot.layer = LayerMask.NameToLayer("UI");

        _canvas = _canvasRoot.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 1000;

        var scaler = _canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        _canvasRoot.AddComponent<GraphicRaycaster>();
        EnsureDriver();
    }

    public static void EnsureDriver()
    {
        if (_canvasRoot == null) return;
        if (!_canvasRoot.activeSelf) _canvasRoot.SetActive(true);
        SettingsUiDriver.Register();
        var driver = _canvasRoot.GetComponent<SettingsUiDriver>();
        if (driver == null)
            driver = _canvasRoot.AddComponent<SettingsUiDriver>();
        if (!driver.enabled) driver.enabled = true;
    }

    public static Sprite Solid(Color32 c)
    {
        uint key = ((uint)c.r << 24) | ((uint)c.g << 16) | ((uint)c.b << 8) | c.a;
        if (_solid.TryGetValue(key, out var cached) && cached != null) return cached;
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        tex.SetPixel(0, 0, c);
        tex.Apply();
        var sprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
        sprite.hideFlags |= HideFlags.HideAndDontSave;
        _solid[key] = sprite;
        return sprite;
    }

    public static Sprite Rounded(bool soft = false)
    {
        if (soft && _roundedSoft != null) return _roundedSoft;
        if (!soft && _rounded != null) return _rounded;

        const int s = 64;
        int rad = soft ? 32 : 16;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float a = 1f;
                int cx = x < rad ? rad : (x > s - 1 - rad ? s - 1 - rad : x);
                int cy = y < rad ? rad : (y > s - 1 - rad ? s - 1 - rad : y);
                if (cx != x || cy != y)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    a = Mathf.Clamp01(rad - d + 0.5f);
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        var sprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s, 0,
            SpriteMeshType.FullRect, new Vector4(rad, rad, rad, rad));
        sprite.hideFlags |= HideFlags.HideAndDontSave;
        if (soft) _roundedSoft = sprite; else _rounded = sprite;
        return sprite;
    }

    public static Sprite Glow()
    {
        if (_glow != null) return _glow;
        const int s = 64;
        float half = (s - 1) * 0.5f;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = Mathf.Abs(x - half) / half;
                float dy = Mathf.Abs(y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        var sprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s, 0,
            SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
        sprite.hideFlags |= HideFlags.HideAndDontSave;
        _glow = sprite;
        return sprite;
    }

    private static Sprite Gradient(Color32 top, Color32 bottom, ref Sprite? cache)
    {
        if (cache != null) return cache;
        const int s = 64;
        int rad = 18;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < s; y++)
        {
            float t = y / (float)(s - 1);
            Color col = Color.Lerp(bottom, top, t);
            for (int x = 0; x < s; x++)
            {
                float a = 1f;
                int cx = x < rad ? rad : (x > s - 1 - rad ? s - 1 - rad : x);
                int cy = y < rad ? rad : (y > s - 1 - rad ? s - 1 - rad : y);
                if (cx != x || cy != y)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    a = Mathf.Clamp01(rad - d + 0.5f);
                }
                var c = col; c.a *= a;
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        var sprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s, 0,
            SpriteMeshType.FullRect, new Vector4(rad, rad, rad, rad));
        sprite.hideFlags |= HideFlags.HideAndDontSave;
        cache = sprite;
        return sprite;
    }

    public static Sprite PanelGradient() => Gradient(PanelTop, PanelBottom, ref _gradPanel);
    public static Sprite HeaderGradient() => Gradient(HeaderTop, HeaderBottom, ref _gradHeader);

    public static Image GlowImage(string name, Transform parent, Color32 color)
    {
        var rt = Rect(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Glow();
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    public static TMP_FontAsset? GameFont()
    {
        if (_font != null) return _font;
        if (HudManager.InstanceExists)
        {
            foreach (var t in HudManager.Instance.GetComponentsInChildren<TextMeshPro>(true))
                if (t != null && t.font != null) { _font = t.font; break; }
        }
        if (_font == null)
        {
            foreach (var t in Object.FindObjectsOfType<TextMeshPro>())
                if (t != null && t.font != null) { _font = t.font; break; }
        }
        return _font;
    }

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.layer = LayerMask.NameToLayer("UI");
        var rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        return rt;
    }

    public static RectTransform Anchor(this RectTransform rt, Vector2 min, Vector2 max, Vector2 pivot)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.pivot = pivot;
        return rt;
    }

    public static Image Panel(string name, Transform parent, Color32 color, bool rounded = true, bool soft = false)
    {
        var rt = Rect(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = rounded ? Rounded(soft) : Solid(Color.white);
        if (rounded) img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    public static TextMeshProUGUI Text(string name, Transform parent, string content, float size,
        Color32 color, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
    {
        var rt = Rect(name, parent);
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        var font = GameFont();
        if (font != null) tmp.font = font;
        tmp.text = content;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = align;
        tmp.fontStyle = style;
        tmp.richText = true;
        tmp.enableWordWrapping = false;
        tmp.raycastTarget = false;
        tmp.overflowMode = TextOverflowModes.Overflow;
        return tmp;
    }

    public static RectTransform SectionHeader(string name, RectTransform pane, string content,
        float paneW, float y, float height)
    {
        var rt = Rect("Section_" + name, pane);
        rt.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
        rt.sizeDelta = new Vector2(0f, height);
        rt.anchoredPosition = new Vector2(0f, y);

        var label = Text("SectionLabel", rt, content, 15f, TextMuted, TextAlignmentOptions.Left, FontStyles.Bold);
        label.characterSpacing = 4f;
        label.rectTransform.Anchor(new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
        label.rectTransform.offsetMin = new Vector2(Row.EdgePad, 0f);
        label.rectTransform.offsetMax = new Vector2(-Row.EdgePad, -2f);
        return rt;
    }

    public static bool Contains(RectTransform rt)
    {
        if (rt == null) return false;
        return RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, null);
    }

    public static bool LocalPoint(RectTransform rt, out Vector2 local)
    {
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            rt, Input.mousePosition, null, out local);
    }

    public static float AppearScale(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float eased = 1f + c3 * (t - 1f) * (t - 1f) * (t - 1f) + c1 * (t - 1f) * (t - 1f);
        return Mathf.LerpUnclamped(0.6f, 1f, eased);
    }

    public static Color32 Lerp(Color32 a, Color32 b, float t)
    {
        t = Mathf.Clamp01(t);
        return new Color32(
            (byte)Mathf.Lerp(a.r, b.r, t),
            (byte)Mathf.Lerp(a.g, b.g, t),
            (byte)Mathf.Lerp(a.b, b.b, t),
            (byte)Mathf.Lerp(a.a, b.a, t));
    }

    public static Color32 Dim(Color32 c)
        => Lerp(c, new Color32(128, 128, 128, c.a), 0.55f);

    public const string WorldSortLayer = "UI";

    public const int WorldSortBase = 32752;

    private static readonly Dictionary<float, Sprite> _worldRounded = new();

    public static Sprite WorldRounded(float radius)
    {
        const float ppu = 64f;
        const int s = 64;
        radius = Mathf.Clamp(radius, 1f / ppu, s * 0.5f / ppu);
        if (_worldRounded.TryGetValue(radius, out var cached) && cached != null) return cached;

        int rad = Mathf.Clamp(Mathf.RoundToInt(radius * ppu), 1, s / 2);
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, rad, s - rad);
                float cy = Mathf.Clamp(y + 0.5f, rad, s - rad);
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                tex.SetPixel(x, y, dx * dx + dy * dy <= rad * rad ? Color.white : Color.clear);
            }
        tex.Apply();
        var sprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), ppu, 0,
            SpriteMeshType.FullRect, new Vector4(rad, rad, rad, rad));
        sprite.hideFlags |= HideFlags.HideAndDontSave;
        sprite.name = "VC_WorldRounded" + rad;
        _worldRounded[radius] = sprite;
        return sprite;
    }

    public static RectTransform WorldRect(string name, Transform parent, Vector3 localPosition)
    {
        var rt = HudUi.NewRect(parent, name);
        rt.localPosition = localPosition;
        rt.localScale = Vector3.one;
        rt.gameObject.layer = parent.gameObject.layer;
        return rt;
    }

    public static SpriteRenderer WorldSprite(string name, Transform parent, Vector3 localPosition,
        Vector2 size, Sprite sprite, Color32 color, int order)
    {
        var rt = WorldRect(name, parent, localPosition);
        var sr = rt.gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.drawMode = SpriteDrawMode.Sliced;
        sr.size = size;
        sr.sortingLayerName = WorldSortLayer;
        sr.sortingOrder = order;
        return sr;
    }

    public static TextMeshPro WorldText(string name, Transform parent, Vector3 localPosition,
        string content, float fontSize, Color32 color, TextAlignmentOptions align, int order,
        Vector2 size, bool wordWrap = false)
    {
        var rt = WorldRect(name, parent, localPosition);
        var tmp = rt.gameObject.AddComponent<TextMeshPro>();
        var font = GameFont();
        if (font != null) tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.richText = false;
        tmp.enableWordWrapping = wordWrap;
        tmp.rectTransform.sizeDelta = size;
        tmp.sortingLayerID = SortingLayer.NameToID(WorldSortLayer);
        tmp.sortingOrder = order;
        return tmp;
    }

}
