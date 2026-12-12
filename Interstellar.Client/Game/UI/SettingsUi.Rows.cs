using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

internal static partial class SettingsUi
{
    public abstract class Row
    {
        public RectTransform Root = null!;
        public Image? Hover;
        public TextMeshProUGUI Title = null!;
        private RectTransform? _helpRt;
        private Image? _helpBadge;
        private TextMeshProUGUI? _helpGlyph;
        private RectTransform? _clip;
        private string? _helpText;
        public float Height = 72f;
        protected float PaneW;
        public virtual void Tick(float dt) { }
        public virtual bool IsDragging => false;
        public virtual void OnMouseDown() { }
        public virtual void OnMouseDrag() { }
        public virtual void OnMouseUp() { }

        public const float EdgePad = 22f;
        public const float ColGap = 24f;
        public const float ValueColW = 110f;

        protected virtual float LabelColW => Mathf.Round(PaneW * 0.42f);
        protected float ControlLeft => EdgePad + LabelColW + ColGap;
        protected float ControlRight => PaneW - EdgePad - ValueColW - ColGap;
        protected float ControlColW => Mathf.Max(1f, ControlRight - ControlLeft);

        protected bool PointerWithinClip => _clip == null || Contains(_clip);
        protected bool HelpHovered => _helpRt != null
            && _helpRt.gameObject.activeInHierarchy
            && PointerWithinClip
            && Contains(_helpRt);

        protected void BuildBase(
            RectTransform pane,
            string label,
            float width,
            float y,
            float height,
            string? helpText = null)
        {
            Height = height;
            PaneW = width;
            _clip = null;
            Transform? ancestor = pane;
            while (ancestor != null)
            {
                if (ancestor is RectTransform rt && rt.GetComponent<RectMask2D>() != null)
                {
                    _clip = rt;
                    break;
                }
                ancestor = ancestor.parent;
            }
            Root = Rect("Row", pane);
            Root.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            Root.sizeDelta = new Vector2(0f, height);
            Root.anchoredPosition = new Vector2(0f, y);

            Hover = Panel("Hover", Root, Clear, true);
            Hover.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            Hover.rectTransform.offsetMin = new Vector2(0f, 3f);
            Hover.rectTransform.offsetMax = new Vector2(0f, -3f);

            var title = Text("RowLabel", Root, label, 22f, TextPrimary, TextAlignmentOptions.Left);
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.enableAutoSizing = true;
            title.fontSizeMax = 22f;
            title.fontSizeMin = 17f;
            title.rectTransform.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            title.rectTransform.sizeDelta = new Vector2(LabelColW, height);
            title.rectTransform.anchoredPosition = new Vector2(EdgePad, 0f);
            Title = title;

            if (!string.IsNullOrWhiteSpace(helpText))
                BuildHelp(helpText);
        }

        private void BuildHelp(string helpText)
        {
            const float hitD = 26f;
            const float badgeD = 20f;
            const float gap = 6f;
            _helpText = helpText;

            float availableTitleW = Mathf.Max(40f, LabelColW - hitD - gap);
            Title.rectTransform.sizeDelta = new Vector2(availableTitleW, Height);
            float preferredW = Title.GetPreferredValues(Title.text).x;
            float iconX = Mathf.Min(preferredW, availableTitleW) + gap + hitD * 0.5f;

            _helpRt = Rect("Help", Title.rectTransform);
            _helpRt.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
            _helpRt.sizeDelta = new Vector2(hitD, hitD);
            _helpRt.anchoredPosition = new Vector2(iconX, 0f);

            var badge = Rect("Badge", _helpRt);
            badge.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            badge.sizeDelta = new Vector2(badgeD, badgeD);
            _helpBadge = badge.gameObject.AddComponent<Image>();
            _helpBadge.sprite = Rounded(true);
            _helpBadge.type = Image.Type.Sliced;
            _helpBadge.color = ControlBg;
            _helpBadge.raycastTarget = false;

            _helpGlyph = Text("Glyph", badge, "?", 17f, Accent,
                TextAlignmentOptions.Center, FontStyles.Bold);
            _helpGlyph.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _helpGlyph.rectTransform.offsetMin = Vector2.zero;
            _helpGlyph.rectTransform.offsetMax = Vector2.zero;
        }

        protected void TickHover()
        {
            if (Hover == null) return;
            bool over = PointerWithinClip && Contains(Root);
            Hover.color = Lerp(Hover.color, over ? RowHover : Clear, 0.22f);
            TickHelp();
        }

        private void TickHelp()
        {
            if (_helpRt == null || _helpBadge == null || _helpGlyph == null
                || string.IsNullOrWhiteSpace(_helpText)) return;
            bool over = HelpHovered;
            _helpBadge.color = Lerp(
                _helpBadge.color,
                over ? AccentFaint : ControlBg,
                0.28f);
            _helpGlyph.color = Lerp(
                _helpGlyph.color,
                over ? TextBright : Accent,
                0.28f);
            float scale = Mathf.Lerp(_helpRt.localScale.x, over ? 1.12f : 1f, 0.3f);
            _helpRt.localScale = new Vector3(scale, scale, 1f);
            if (over) RequestTooltip(Title.text, _helpText!);
        }
    }

    public sealed class ActionRow : Row
    {
        private const float ButtonWidth = 220f;
        private readonly Action _onClick;
        private readonly Func<bool> _enabled;
        private readonly float _buttonWidth;
        private RectTransform _buttonRt = null!;
        private Image _button = null!;
        private Image _buttonGlow = null!;
        private TextMeshProUGUI _buttonLabel = null!;

        public ActionRow(Action onClick, Func<bool>? enabled = null, float buttonWidth = ButtonWidth)
        {
            _onClick = onClick ?? throw new ArgumentNullException(nameof(onClick));
            _enabled = enabled ?? (() => true);
            _buttonWidth = Mathf.Max(60f, buttonWidth);
        }

        protected override float LabelColW =>
            Mathf.Round(PaneW - EdgePad * 2f - ColGap - _buttonWidth);

        public ActionRow Build(
            RectTransform pane,
            string label,
            string buttonText,
            float width,
            float y,
            float height,
            string? helpText = null,
            bool wrapLabel = false)
        {
            BuildBase(pane, label, width, y, height, helpText);
            if (wrapLabel)
            {
                Title.overflowMode = TextOverflowModes.Overflow;
                Title.enableWordWrapping = true;
            }

            _buttonRt = Rect("ActionButton", Root);
            _buttonRt.Anchor(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            _buttonRt.sizeDelta = new Vector2(_buttonWidth, 40f);
            _buttonRt.anchoredPosition = new Vector2(-EdgePad, 0f);

            _buttonGlow = GlowImage("ActionButtonGlow", _buttonRt, Clear);
            _buttonGlow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _buttonGlow.rectTransform.offsetMin = new Vector2(-10f, -10f);
            _buttonGlow.rectTransform.offsetMax = new Vector2(10f, 10f);

            _button = _buttonRt.gameObject.AddComponent<Image>();
            _button.sprite = Rounded();
            _button.type = Image.Type.Sliced;
            _button.color = ControlBg;
            _button.raycastTarget = false;

            _buttonLabel = Text("ActionButtonLabel", _buttonRt, buttonText, 17f,
                TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            _buttonLabel.characterSpacing = 1f;
            _buttonLabel.enableAutoSizing = true;
            _buttonLabel.fontSizeMax = 17f;
            _buttonLabel.fontSizeMin = 12f;
            _buttonLabel.overflowMode = TextOverflowModes.Ellipsis;
            _buttonLabel.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _buttonLabel.rectTransform.offsetMin = new Vector2(10f, 0f);
            _buttonLabel.rectTransform.offsetMax = new Vector2(-10f, 0f);
            return this;
        }

        public override void OnMouseDown()
        {
            if (!_enabled() || !PointerWithinClip || !Contains(_buttonRt)) return;
            RebindRow.CancelCaptureForExternalPointer();
            _onClick();
        }

        public override void Tick(float dt)
        {
            TickHover();
            bool enabled = _enabled();
            bool over = enabled && PointerWithinClip && Contains(_buttonRt);
            bool pressed = over && Input.GetMouseButton(0);

            _button.color = Lerp(
                _button.color,
                !enabled ? ToggleOffTrack : (over ? ControlHover : ControlBg),
                0.25f);
            _buttonLabel.color = Lerp(
                _buttonLabel.color,
                !enabled ? TextFaint : (over ? TextBright : TextPrimary),
                0.25f);
            _buttonGlow.color = Lerp(
                _buttonGlow.color,
                over ? AccentGlow : Clear,
                0.25f);

            float targetScale = pressed ? 0.95f : (over ? 1.03f : 1f);
            float scale = Mathf.Lerp(_buttonRt.localScale.x, targetScale, 0.35f);
            _buttonRt.localScale = new Vector3(scale, scale, 1f);
        }
    }

    public sealed class ToggleRow : Row
    {
        private readonly Func<bool> _get;
        private readonly Action<bool> _set;
        private readonly Func<bool> _enabled;
        private Image _track = null!;
        private Image _glow = null!;
        private RectTransform _knob = null!;
        private Image _knobImg = null!;
        private Image _knobShadow = null!;
        private float _knobT;
        private bool _stacked;
        private bool _dimmed;

        public ToggleRow(Func<bool> get, Action<bool> set, Func<bool>? enabled = null)
        {
            _get = get;
            _set = set;
            _enabled = enabled ?? (() => true);
        }

        protected override float LabelColW => _stacked
            ? Mathf.Round(PaneW - 24f)
            : Mathf.Round(PaneW - EdgePad * 2f - ColGap - 66f);

        public ToggleRow Build(
            RectTransform pane,
            string label,
            float width,
            float y,
            float height,
            string? helpText = null,
            bool stacked = false)
        {
            _stacked = stacked;
            BuildBase(pane, label, width, y, height, helpText);
            if (_stacked)
            {
                Title.fontSizeMin = 15f;
                Title.rectTransform.Anchor(
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f));
                Title.rectTransform.sizeDelta =
                    new Vector2(Title.rectTransform.sizeDelta.x, 20f);
                Title.rectTransform.anchoredPosition = new Vector2(12f, 0f);
            }

            var trackRt = Rect("Track", Root);
            if (_stacked)
            {
                trackRt.Anchor(
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f));
                trackRt.sizeDelta = new Vector2(66f, 34f);
                trackRt.anchoredPosition = Vector2.zero;
            }
            else
            {
                trackRt.Anchor(
                    new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f));
                trackRt.sizeDelta = new Vector2(66f, 34f);
                trackRt.anchoredPosition = new Vector2(ControlLeft, 0f);
            }

            _glow = GlowImage("TrackGlow", trackRt, Clear);
            _glow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _glow.rectTransform.offsetMin = new Vector2(-10f, -10f);
            _glow.rectTransform.offsetMax = new Vector2(10f, 10f);

            _track = trackRt.gameObject.AddComponent<Image>();
            _track.sprite = Rounded(true);
            _track.type = Image.Type.Sliced;
            _track.color = ToggleOffTrack;
            _track.raycastTarget = false;

            _knob = Rect("Knob", trackRt);
            _knob.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
            _knob.sizeDelta = new Vector2(26f, 26f);

            _knobShadow = GlowImage("KnobShadow", _knob, new Color32(0, 0, 0, 130));
            _knobShadow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _knobShadow.rectTransform.offsetMin = new Vector2(-5f, -7f);
            _knobShadow.rectTransform.offsetMax = new Vector2(5f, 3f);

            _knobImg = Rect("KnobFill", _knob).gameObject.AddComponent<Image>();
            _knobImg.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _knobImg.rectTransform.offsetMin = Vector2.zero;
            _knobImg.rectTransform.offsetMax = Vector2.zero;
            _knobImg.sprite = Rounded(true);
            _knobImg.type = Image.Type.Sliced;
            _knobImg.color = KnobOff;
            _knobImg.raycastTarget = false;

            _knobT = _get() ? 1f : 0f;
            ApplyKnob();
            return this;
        }

        private void ApplyKnob()
        {
            float e = _knobT * _knobT * (3f - 2f * _knobT);
            _knob.anchoredPosition = new Vector2(Mathf.Lerp(20f, 46f, e), 0f);
            _track.color = Lerp(ToggleOffTrack, Accent, _knobT);
            _knobImg.color = Lerp(KnobOff, TextBright, _knobT);
            var g = AccentGlow; g.a = (byte)(AccentGlow.a * _knobT); _glow.color = g;
        }

        public override void OnMouseDown()
        {
            if (Contains(Root) && !HelpHovered && _enabled())
            {
                RebindRow.CancelCaptureForExternalPointer();
                _set(!_get());
            }
        }

        public override void Tick(float dt)
        {
            TickHover();
            float target = _get() ? 1f : 0f;
            if (Mathf.Abs(_knobT - target) > 0.001f)
            {
                _knobT = Mathf.MoveTowards(_knobT, target, dt * 8f);
                ApplyKnob();
            }
            if (!_enabled())
            {
                _track.color = Lerp(_track.color, Dim(_track.color), 0.25f);
                _knobImg.color = Lerp(_knobImg.color, Dim(_knobImg.color), 0.25f);
                var g = _glow.color;
                g.a = (byte)(g.a * 0.6f);
                _glow.color = g;
                _dimmed = true;
            }
            else if (_dimmed)
            {
                _dimmed = false;
                ApplyKnob();
            }
        }
    }

    public sealed class SliderRow : Row
    {
        private readonly Func<float> _get;
        private readonly Action<float> _set;
        private readonly float _min, _max;
        private readonly Func<float, string> _fmt;
        private readonly bool _stacked;
        private readonly Func<bool> _enabled;
        private bool _dimmed;
        private RectTransform _hitBand = null!;
        private RectTransform _track = null!;
        private RectTransform _fill = null!;
        private Image _fillGlow = null!;
        private Image? _fillImage;
        private Image? _knobImage;
        private RectTransform _knob = null!;
        private TextMeshProUGUI _value = null!;
        private bool _dragging;
        public override bool IsDragging => _dragging;

        protected override float LabelColW => _stacked
            ? Mathf.Max(40f, PaneW - EdgePad * 2f - ValueColW - 14f)
            : base.LabelColW;

        public SliderRow(
            Func<float> get,
            Action<float> set,
            float min,
            float max,
            Func<float, string> fmt,
            bool stacked = false,
            Func<bool>? enabled = null)
        {
            _get = get;
            _set = set;
            _min = min;
            _max = max;
            _fmt = fmt;
            _stacked = stacked;
            _enabled = enabled ?? (() => true);
        }

        public SliderRow Build(
            RectTransform pane,
            string label,
            float width,
            float y,
            float height,
            string? helpText = null)
        {
            BuildBase(pane, label, width, y, height, helpText);

            var pill = Rect("Pill", Root);
            if (_stacked)
            {
                const float topControlHeight = 28f;
                Title.rectTransform.Anchor(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
                Title.rectTransform.sizeDelta = new Vector2(Title.rectTransform.sizeDelta.x, topControlHeight);
                Title.rectTransform.anchoredPosition = new Vector2(EdgePad, -1f);
                pill.Anchor(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
                pill.sizeDelta = new Vector2(ValueColW, topControlHeight);
                pill.anchoredPosition = new Vector2(-EdgePad, -1f);
            }
            else
            {
                pill.Anchor(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
                pill.sizeDelta = new Vector2(ValueColW, 36f);
                pill.anchoredPosition = new Vector2(-EdgePad, 0f);
            }
            var pillImg = pill.gameObject.AddComponent<Image>();
            pillImg.sprite = Rounded(true);
            pillImg.type = Image.Type.Sliced;
            pillImg.color = AccentFaint;
            pillImg.raycastTarget = false;

            _value = Text("Value", pill, "", 19f, Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            if (_stacked)
            {
                _value.enableAutoSizing = true;
                _value.fontSizeMin = 13f;
                _value.fontSizeMax = 18f;
                _value.overflowMode = TextOverflowModes.Ellipsis;
            }
            _value.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _value.rectTransform.offsetMin = new Vector2(6f, 0f);
            _value.rectTransform.offsetMax = new Vector2(-6f, 0f);

            _track = Rect("Track", Root);
            _track.Anchor(
                _stacked ? new Vector2(0f, 1f) : new Vector2(0f, 0.5f),
                _stacked ? new Vector2(0f, 1f) : new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f));
            float trackW = _stacked ? Mathf.Max(1f, PaneW - EdgePad * 2f) : ControlColW;
            float trackHeight = _stacked ? 7f : 9f;
            _track.sizeDelta = new Vector2(trackW, trackHeight);
            _track.anchoredPosition = _stacked
                ? new Vector2(EdgePad, -Mathf.Max(38f, height - 10f))
                : new Vector2(ControlLeft, 0f);
            var trackImg = _track.gameObject.AddComponent<Image>();
            trackImg.sprite = Rounded(true);
            trackImg.type = Image.Type.Sliced;
            trackImg.color = TrackBg;
            trackImg.raycastTarget = false;

            _hitBand = Rect("TrackHitBand", Root);
            _hitBand.Anchor(
                _stacked ? new Vector2(0f, 1f) : new Vector2(0f, 0.5f),
                _stacked ? new Vector2(0f, 1f) : new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f));
            _hitBand.sizeDelta = new Vector2(trackW, _stacked ? 30f : 40f);
            _hitBand.anchoredPosition = _track.anchoredPosition;

            _fillGlow = GlowImage("FillGlow", _track, AccentGlow);
            _fillGlow.rectTransform.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            _fill = Rect("Fill", _track);
            _fill.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _fill.sizeDelta = new Vector2(0f, trackHeight);
            var fillImg = _fill.gameObject.AddComponent<Image>();
            fillImg.sprite = Rounded(true);
            fillImg.type = Image.Type.Sliced;
            fillImg.color = Accent;
            fillImg.raycastTarget = false;
            _fillImage = fillImg;

            _knob = Rect("Knob", _track);
            _knob.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
            float knobSize = _stacked ? 18f : 22f;
            _knob.sizeDelta = new Vector2(knobSize, knobSize);
            var knobShadow = GlowImage("KnobShadow", _knob, new Color32(0, 0, 0, 140));
            knobShadow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            knobShadow.rectTransform.offsetMin = new Vector2(-5f, -7f);
            knobShadow.rectTransform.offsetMax = new Vector2(5f, 3f);
            var knobImg = Rect("KnobFill", _knob).gameObject.AddComponent<Image>();
            knobImg.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            knobImg.rectTransform.offsetMin = Vector2.zero;
            knobImg.rectTransform.offsetMax = Vector2.zero;
            knobImg.sprite = Rounded(true);
            knobImg.type = Image.Type.Sliced;
            knobImg.color = TextBright;
            knobImg.raycastTarget = false;
            _knobImage = knobImg;

            ApplyVisual(Normalized());
            return this;
        }

        private float Normalized() => Mathf.Approximately(_max, _min) ? 0f : Mathf.Clamp01((_get() - _min) / (_max - _min));

        private float _lastRaw = float.NaN;
        private void ApplyVisual(float t)
        {
            float w = _track.sizeDelta.x;
            float trackHeight = _stacked ? 7f : 9f;
            _fill.sizeDelta = new Vector2(w * t, trackHeight);
            _fillGlow.rectTransform.sizeDelta = new Vector2(w * t + 14f, _stacked ? 18f : 22f);
            _knob.anchoredPosition = new Vector2(w * t, 0f);
            float raw = _get();
            if (raw != _lastRaw)
            {
                _lastRaw = raw;
                _value.text = _fmt(raw);
            }
        }

        public override void OnMouseDown()
        {
            if (!_enabled()) return;
            if (Contains(_hitBand) || Contains(_knob))
            {
                RebindRow.CancelCaptureForExternalPointer();
                _dragging = true;
                ApplyFromMouse();
            }
        }

        public override void OnMouseDrag()
        {
            if (_dragging) ApplyFromMouse();
        }

        public override void OnMouseUp() => _dragging = false;

        private void ApplyFromMouse()
        {
            if (!LocalPoint(_track, out var lp)) return;
            float w = _track.sizeDelta.x;
            float t = Mathf.Clamp01(lp.x / w);
            _set(_min + t * (_max - _min));
            ApplyVisual(t);
        }

        public override void Tick(float dt)
        {
            TickHover();
            if (!_dragging) ApplyVisual(Normalized());
            if (!_enabled())
            {
                if (_fillImage != null)
                    _fillImage.color = Lerp(_fillImage.color, Dim(_fillImage.color), 0.25f);
                if (_knobImage != null)
                    _knobImage.color = Lerp(_knobImage.color, Dim(_knobImage.color), 0.25f);
                _dimmed = true;
            }
            else if (_dimmed)
            {
                _dimmed = false;
                if (_fillImage != null) _fillImage.color = Accent;
                if (_knobImage != null) _knobImage.color = TextBright;
            }
        }
    }

    public sealed class MeterRow : Row
    {
        private readonly Func<float> _get;
        private readonly Func<float, string> _fmt;
        private RectTransform _track = null!;
        private RectTransform _fill = null!;
        private Image _fillGlow = null!;
        private TextMeshProUGUI _value = null!;
        private float _smooth;

        private const float TrackHeight = 9f;

        public MeterRow(Func<float> get, Func<float, string> fmt)
        {
            _get = get ?? throw new ArgumentNullException(nameof(get));
            _fmt = fmt ?? throw new ArgumentNullException(nameof(fmt));
        }

        public MeterRow Build(
            RectTransform pane,
            string label,
            float width,
            float y,
            float height,
            string? helpText = null)
        {
            BuildBase(pane, label, width, y, height, helpText);

            var pill = Rect("Pill", Root);
            pill.Anchor(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            pill.sizeDelta = new Vector2(ValueColW, 36f);
            pill.anchoredPosition = new Vector2(-EdgePad, 0f);
            var pillImg = pill.gameObject.AddComponent<Image>();
            pillImg.sprite = Rounded(true);
            pillImg.type = Image.Type.Sliced;
            pillImg.color = AccentFaint;
            pillImg.raycastTarget = false;

            _value = Text("Value", pill, "", 19f, Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            _value.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _value.rectTransform.offsetMin = new Vector2(6f, 0f);
            _value.rectTransform.offsetMax = new Vector2(-6f, 0f);

            _track = Rect("Track", Root);
            _track.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _track.sizeDelta = new Vector2(ControlColW, TrackHeight);
            _track.anchoredPosition = new Vector2(ControlLeft, 0f);
            var trackImg = _track.gameObject.AddComponent<Image>();
            trackImg.sprite = Rounded(true);
            trackImg.type = Image.Type.Sliced;
            trackImg.color = TrackBg;
            trackImg.raycastTarget = false;

            _fillGlow = GlowImage("FillGlow", _track, AccentGlow);
            _fillGlow.rectTransform.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            _fill = Rect("Fill", _track);
            _fill.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _fill.sizeDelta = new Vector2(0f, TrackHeight);
            var fillImg = _fill.gameObject.AddComponent<Image>();
            fillImg.sprite = Rounded(true);
            fillImg.type = Image.Type.Sliced;
            fillImg.color = Accent;
            fillImg.raycastTarget = false;

            ApplyVisual(Mathf.Clamp01(_get()));
            return this;
        }

        private void ApplyVisual(float t)
        {
            float w = _track.sizeDelta.x;
            _fill.sizeDelta = new Vector2(w * t, TrackHeight);
            _fillGlow.rectTransform.sizeDelta = new Vector2(w * t + 14f, 22f);
            _value.text = _fmt(t);
        }

        public override void Tick(float dt)
        {
            TickHover();
            float raw = Mathf.Clamp01(_get());
            _smooth = raw >= _smooth
                ? raw
                : Mathf.Lerp(_smooth, raw, 1f - Mathf.Exp(-9f * Mathf.Max(dt, 0f)));
            ApplyVisual(_smooth);
        }
    }

    public sealed class StepperRow : Row
    {
        private readonly Func<int> _getIndex;
        private readonly Action<int> _setIndex;
        private readonly Func<int> _count;
        private readonly Func<int, string> _labelOf;
        private readonly bool _fullWidthValue;
        private readonly bool _compactFullWidth;
        private Image _left = null!;
        private Image _right = null!;
        private TextMeshProUGUI _value = null!;
        private RectTransform _valuePill = null!;

        public StepperRow(
            Func<int> getIndex,
            Action<int> setIndex,
            Func<int> count,
            Func<int, string> labelOf,
            bool fullWidthValue = false,
            bool compactFullWidth = false)
        {
            _getIndex = getIndex;
            _setIndex = setIndex;
            _count = count;
            _labelOf = labelOf;
            _compactFullWidth = compactFullWidth;
            _fullWidthValue = fullWidthValue || compactFullWidth;
        }

        protected override float LabelColW => _compactFullWidth
            ? Mathf.Max(40f, PaneW - EdgePad * 2f)
            : base.LabelColW;

        public StepperRow Build(
            RectTransform pane,
            string label,
            float width,
            float y,
            float height,
            string? helpText = null)
        {
            BuildBase(pane, label, width, y, height, helpText);

            float groupW = _fullWidthValue
                ? PaneW - EdgePad * 2f
                : (PaneW - EdgePad) - ControlLeft;
            var group = Rect("Stepper", Root);
            if (_compactFullWidth)
            {
                const float groupHeight = 44f;
                float groupTop = Mathf.Min(40f, Mathf.Max(36f, height - groupHeight - 2f));
                group.Anchor(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
                group.sizeDelta = new Vector2(groupW, groupHeight);
                group.anchoredPosition = new Vector2(EdgePad, -groupTop);

                Title.rectTransform.Anchor(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
                Title.rectTransform.sizeDelta = new Vector2(Title.rectTransform.sizeDelta.x, 34f);
                Title.rectTransform.anchoredPosition = new Vector2(EdgePad, -2f);
            }
            else
            {
                group.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
                group.sizeDelta = new Vector2(groupW, _fullWidthValue ? 76f : 40f);
                group.anchoredPosition = _fullWidthValue
                    ? new Vector2(EdgePad, -height * 0.23f)
                    : new Vector2(ControlLeft, 0f);
            }

            if (_fullWidthValue && !_compactFullWidth)
            {
                Title.rectTransform.sizeDelta = new Vector2(Title.rectTransform.sizeDelta.x, 42f);
                Title.rectTransform.anchoredPosition = new Vector2(EdgePad, height * 0.25f);
            }

            _valuePill = Rect("ValuePill", group);
            _valuePill.Anchor(new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            _valuePill.offsetMin = new Vector2(44f, 2f);
            _valuePill.offsetMax = new Vector2(-44f, -2f);
            var valuePillImg = _valuePill.gameObject.AddComponent<Image>();
            valuePillImg.sprite = Rounded(true);
            valuePillImg.type = Image.Type.Sliced;
            valuePillImg.color = AccentFaint;
            valuePillImg.raycastTarget = false;

            float valueSize = _compactFullWidth ? 20f : 18f;
            _value = Text("Value", _valuePill, "", valueSize, Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            _value.overflowMode = _fullWidthValue
                ? TextOverflowModes.Overflow
                : TextOverflowModes.Ellipsis;
            _value.enableAutoSizing = _fullWidthValue;
            _value.fontSizeMax = valueSize;
            _value.fontSizeMin = _compactFullWidth ? 16f : 10f;
            _value.enableWordWrapping = _fullWidthValue;
            _value.richText = !_fullWidthValue;
            _value.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _value.rectTransform.offsetMin = new Vector2(8f, 0f);
            _value.rectTransform.offsetMax = new Vector2(-8f, 0f);

            _left = Arrow(group, "<", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(2f, 0f));
            _right = Arrow(group, ">", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-2f, 0f));

            Refresh();
            return this;
        }

        private Image Arrow(RectTransform parent, string glyph, Vector2 aMin, Vector2 aMax, Vector2 pos)
        {
            var rt = Rect("Arrow", parent);
            rt.Anchor(aMin, aMax, new Vector2(aMin.x, 0.5f));
            rt.sizeDelta = new Vector2(38f, 38f);
            rt.anchoredPosition = pos;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded();
            img.type = Image.Type.Sliced;
            img.color = ControlBg;
            img.raycastTarget = false;
            var t = Text("G", rt, glyph, 24f, TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            t.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            t.rectTransform.offsetMin = Vector2.zero;
            t.rectTransform.offsetMax = Vector2.zero;
            return img;
        }

        public void Refresh()
        {
            int n = _count();
            int i = n > 0 ? Mathf.Clamp(_getIndex(), 0, n - 1) : 0;
            if (n > 0)
            {
                _value.text = _labelOf(i);
                _value.color = Accent;
            }
            else
            {
                _value.text = _fullWidthValue ? "--" : "<color=#607282>--</color>";
                _value.color = _fullWidthValue ? TextFaint : Accent;
            }
        }

        public override void OnMouseDown()
        {
            int n = _count();
            if (n <= 0) return;
            int cur = Mathf.Clamp(_getIndex(), 0, n - 1);
            if (Contains(_left.GetComponent<RectTransform>()))
            {
                RebindRow.CancelCaptureForExternalPointer();
                _setIndex((cur - 1 + n) % n);
                Refresh();
            }
            else if (Contains(_right.GetComponent<RectTransform>()))
            {
                RebindRow.CancelCaptureForExternalPointer();
                _setIndex((cur + 1) % n);
                Refresh();
            }
        }

        public override void Tick(float dt)
        {
            TickHover();
            ArrowTick(_left);
            ArrowTick(_right);
            if (_fullWidthValue && PointerWithinClip && Contains(_valuePill))
            {
                int n = _count();
                int i = n > 0 ? Mathf.Clamp(_getIndex(), 0, n - 1) : 0;
                if (n > 0) RequestTooltip(
                    Title.text, _labelOf(i), plainTextDescription: true);
            }
        }

        private static void ArrowTick(Image arrow)
        {
            var rt = arrow.GetComponent<RectTransform>();
            bool over = Contains(rt);
            bool press = over && Input.GetMouseButton(0);
            arrow.color = Lerp(arrow.color, over ? ControlHover : ControlBg, 0.25f);
            float s = Mathf.Lerp(rt.localScale.x, press ? 0.9f : 1f, 0.35f);
            rt.localScale = new Vector3(s, s, 1f);
        }
    }

    public sealed class RebindRow : Row
    {
        private readonly Func<string> _getChord;
        private readonly Action<string> _setChord;
        private readonly Action _clear;

        private Image _btn = null!;
        private RectTransform _btnRt = null!;
        private TextMeshProUGUI _label = null!;
        private RectTransform _capRow = null!;
        private Image _clearBtn = null!;
        private Image _cancelBtn = null!;
        private float _normalRight;
        private float _captureRight;
        private bool _capturing;
        private bool _armed;
        private KeyCode _pendingModifier;

        private static RebindRow? _active;
        private static int _lastConsumedInputFrame = -1;
        private static KeyCode _suppressUntilPrimaryReleased;
        private static KeyCode _suppressUntilModifierReleased;

        private const float NormalBtnW = 185f;
        private const float NormalBtnH = 40f;
        private const float CapBtnW = 150f;
        private const float CapW = 170f;
        private const float CapH = 36f;
        private const float CapButtonW = 78f;

        public RebindRow(Func<string> getChord, Action<string> setChord, Action clear)
        {
            _getChord = getChord ?? throw new ArgumentNullException(nameof(getChord));
            _setChord = setChord ?? throw new ArgumentNullException(nameof(setChord));
            _clear = clear ?? throw new ArgumentNullException(nameof(clear));
        }

        protected override float LabelColW =>
            Mathf.Round(PaneW - EdgePad * 2f - ColGap - NormalBtnW);

        public static bool IsCapturing => _active != null;

        public static bool ShouldSuppressKeybinds
        {
            get
            {
                if (_active != null || _lastConsumedInputFrame == Time.frameCount) return true;
                if (_suppressUntilPrimaryReleased == KeyCode.None
                    && _suppressUntilModifierReleased == KeyCode.None) return false;
                if (IsHeld(_suppressUntilPrimaryReleased)
                    || IsHeld(_suppressUntilModifierReleased)) return true;

                _suppressUntilPrimaryReleased = KeyCode.None;
                _suppressUntilModifierReleased = KeyCode.None;
                return false;
            }
        }

        public static void CancelCapture()
        {
            if (_active != null) _active.EndCapture();
        }

        public static void CancelCaptureForExternalPointer()
        {
            if (_active == null) return;
            _active.EndCapture();
            ConsumeCaptureInput(KeyCode.Mouse0);
        }

        public RebindRow Build(
            RectTransform pane,
            string label,
            float width,
            float y,
            float height,
            string? helpText = null)
        {
            BuildBase(pane, label, width, y, height, helpText);

            _normalRight = -EdgePad;
            _captureRight = -(EdgePad + CapW + ColGap);

            _btnRt = Rect("Bind", Root);
            _btnRt.Anchor(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            _btnRt.sizeDelta = new Vector2(NormalBtnW, NormalBtnH);
            _btnRt.anchoredPosition = new Vector2(_normalRight, 0f);
            _btn = _btnRt.gameObject.AddComponent<Image>();
            _btn.sprite = Rounded();
            _btn.type = Image.Type.Sliced;
            _btn.color = ControlBg;
            _btn.raycastTarget = false;

            _label = Text("Key", _btnRt, "", 17f, TextPrimary,
                TextAlignmentOptions.Center, FontStyles.Bold);
            _label.enableAutoSizing = true;
            _label.fontSizeMax = 17f;
            _label.fontSizeMin = 11f;
            _label.overflowMode = TextOverflowModes.Ellipsis;
            _label.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _label.rectTransform.offsetMin = new Vector2(10f, 0f);
            _label.rectTransform.offsetMax = new Vector2(-10f, 0f);

            _capRow = Rect("CapControls", Root);
            _capRow.Anchor(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            _capRow.sizeDelta = new Vector2(CapW, CapH);
            _capRow.anchoredPosition = new Vector2(-EdgePad, 0f);
            _clearBtn = CapButton(_capRow, Localization.Get("vc.common.clear"), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), DangerDim);
            _cancelBtn = CapButton(_capRow, Localization.Get("vc.common.cancel"), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), ControlBg);
            _capRow.gameObject.SetActive(false);

            RefreshLabel();
            return this;
        }

        private void SetCapLayout(bool capturing)
        {
            if (capturing)
            {
                _btnRt.anchoredPosition = new Vector2(_captureRight, 0f);
                _btnRt.sizeDelta = new Vector2(CapBtnW, NormalBtnH);
                _capRow.gameObject.SetActive(true);
                Title.gameObject.SetActive(false);
            }
            else
            {
                _btnRt.anchoredPosition = new Vector2(_normalRight, 0f);
                _btnRt.sizeDelta = new Vector2(NormalBtnW, NormalBtnH);
                _capRow.gameObject.SetActive(false);
                Title.gameObject.SetActive(true);
            }
        }

        private static Image CapButton(
            RectTransform parent,
            string text,
            Vector2 aMin,
            Vector2 aMax,
            Color32 color)
        {
            var rt = Rect("Cap_" + text, parent);
            rt.Anchor(aMin, aMax, new Vector2(aMin.x, 0.5f));
            rt.sizeDelta = new Vector2(CapButtonW, CapH);
            rt.anchoredPosition = Vector2.zero;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded(true);
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            var t = Text("T", rt, text, 16f, TextBright,
                TextAlignmentOptions.Center, FontStyles.Bold);
            t.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            t.rectTransform.offsetMin = Vector2.zero;
            t.rectTransform.offsetMax = Vector2.zero;
            return img;
        }

        private void RefreshLabel()
        {
            if (_capturing)
            {
                if (!_armed)
                {
                    _label.text = "<color=#8C9CB2>Release to bind...</color>";
                }
                else if (_pendingModifier != KeyCode.None)
                {
                    _label.text =
                        $"<color=#22D3EE>Release for {FormatKey(_pendingModifier)}, or press a key</color>";
                }
                else
                {
                    _label.text = "<color=#22D3EE>Press any key...</color>";
                }
                return;
            }

            _label.text = FormatChord(_getChord());
        }

        private void EndCapture()
        {
            _capturing = false;
            _armed = false;
            _pendingModifier = KeyCode.None;
            if (_active == this) _active = null;
            SetCapLayout(false);
            RefreshLabel();
        }

        public override void OnMouseDown()
        {
            if (_capturing) return;
            if (!PointerWithinClip || !Contains(_btnRt)) return;
            CancelCaptureForExternalPointer();
            _capturing = true;
            _armed = false;
            _pendingModifier = KeyCode.None;
            _active = this;
            SetCapLayout(true);
            RefreshLabel();
        }

        public override void Tick(float dt)
        {
            TickHover();

            bool over = !_capturing && PointerWithinClip && Contains(_btnRt);
            bool pressed = over && Input.GetMouseButton(0);
            _btn.color = Lerp(
                _btn.color,
                _capturing ? AccentFaint : (over ? ControlHover : ControlBg),
                0.25f);
            float scale = Mathf.Lerp(
                _btnRt.localScale.x,
                pressed ? 0.95f : (over ? 1.03f : 1f),
                0.35f);
            _btnRt.localScale = new Vector3(scale, scale, 1f);

            if (!_capturing) return;

            _clearBtn.color = Lerp(
                _clearBtn.color,
                Contains(_clearBtn.GetComponent<RectTransform>()) ? Danger : DangerDim,
                0.25f);
            _cancelBtn.color = Lerp(
                _cancelBtn.color,
                Contains(_cancelBtn.GetComponent<RectTransform>()) ? ControlHover : ControlBg,
                0.25f);

            if (!_armed)
            {
                if (Input.GetMouseButtonUp(0)) { _armed = true; RefreshLabel(); }
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            { ConsumeCaptureInput(KeyCode.Escape); EndCapture(); return; }
            if (Input.GetKeyDown(KeyCode.Delete))
            { _clear(); ConsumeCaptureInput(KeyCode.Delete); EndCapture(); return; }
            if (Input.GetKeyDown(KeyCode.Backspace))
            { _clear(); ConsumeCaptureInput(KeyCode.Backspace); EndCapture(); return; }

            for (int m = 0; m <= 6; m++)
            {
                if (!Input.GetMouseButtonDown(m)) continue;
                if (Contains(_clearBtn.GetComponent<RectTransform>()))
                { _clear(); ConsumeCaptureInput(MouseToKey(m)); EndCapture(); return; }
                if (Contains(_cancelBtn.GetComponent<RectTransform>()))
                { ConsumeCaptureInput(MouseToKey(m)); EndCapture(); return; }
                if (m == 0) { EndCapture(); return; }
                Commit(MouseToKey(m));
                return;
            }

            if (_pendingModifier == KeyCode.None)
            {
                var pressedModifier = PressedModifier();
                if (pressedModifier != KeyCode.None)
                {
                    _pendingModifier = pressedModifier;
                    RefreshLabel();
                }
            }

            foreach (var kc in _keyCandidates)
            {
                if (kc == KeyCode.Escape || kc == KeyCode.Delete || kc == KeyCode.Backspace) continue;
                if (IsModifierKey(kc)) continue;
                if (Input.GetKeyDown(kc)) { Commit(kc); return; }
            }

            if (_pendingModifier != KeyCode.None && Input.GetKeyUp(_pendingModifier))
                Commit(_pendingModifier);
        }

        private void Commit(KeyCode key)
        {
            var mods = VoiceConfig.HeldMods() & ~VoiceConfig.ModOf(key);
            _setChord(BuildChord(mods, key));
            ConsumeCaptureInput(key, _pendingModifier);
            EndCapture();
        }

        private static string BuildChord(VoiceChordMods mods, KeyCode key)
        {
            if (mods == VoiceChordMods.None) return key.ToString();
            var parts = new List<string>(5);
            if ((mods & VoiceChordMods.Ctrl) != 0) parts.Add(KeyCode.LeftControl.ToString());
            if ((mods & VoiceChordMods.Shift) != 0) parts.Add(KeyCode.LeftShift.ToString());
            if ((mods & VoiceChordMods.Alt) != 0) parts.Add(KeyCode.LeftAlt.ToString());
            if ((mods & VoiceChordMods.Cmd) != 0) parts.Add(KeyCode.LeftCommand.ToString());
            parts.Add(key.ToString());
            return string.Join("+", parts);
        }

        private static string FormatChord(string chord)
        {
            string none = "<color=#607282>" + Localization.Get("vc.key.none") + "</color>";
            if (string.IsNullOrWhiteSpace(chord)) return none;
            var parts = new List<string>(4);
            foreach (var raw in chord.Split('+'))
            {
                var tok = raw.Trim();
                if (tok.Length == 0) continue;
                if (!Enum.TryParse(tok, true, out KeyCode kc)) continue;
                if (kc == KeyCode.None) continue;
                var label = kc switch
                {
                    KeyCode.LeftControl or KeyCode.RightControl => "CTRL",
                    KeyCode.LeftShift or KeyCode.RightShift => "SHIFT",
                    KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.AltGr => "ALT",
                    KeyCode.LeftCommand or KeyCode.RightCommand
                        or KeyCode.LeftWindows or KeyCode.RightWindows => "CMD",
                    _ => FormatKey(kc),
                };
                if (parts.Contains(label)) continue;
                parts.Add(label);
            }
            return parts.Count == 0 ? none : string.Join(" + ", parts);
        }

        private static void ConsumeCaptureInput(
            KeyCode primary = KeyCode.None,
            KeyCode modifier = KeyCode.None)
        {
            _lastConsumedInputFrame = Time.frameCount;
            _suppressUntilPrimaryReleased = primary;
            _suppressUntilModifierReleased = modifier;
        }

        private static bool IsHeld(KeyCode key)
            => key != KeyCode.None && Input.GetKey(key);

        private static bool IsModifierKey(KeyCode k)
            => k is KeyCode.LeftShift or KeyCode.RightShift
                or KeyCode.LeftControl or KeyCode.RightControl
                or KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.AltGr
                or KeyCode.LeftCommand or KeyCode.RightCommand
                or KeyCode.LeftWindows or KeyCode.RightWindows;

        private static KeyCode PressedModifier()
        {
            foreach (var modifier in _modifierCandidates)
                if (Input.GetKeyDown(modifier)) return modifier;
            return KeyCode.None;
        }

        private static readonly KeyCode[] _modifierCandidates =
        {
            KeyCode.LeftShift, KeyCode.RightShift,
            KeyCode.LeftControl, KeyCode.RightControl,
            KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.AltGr,
            KeyCode.LeftCommand, KeyCode.RightCommand,
            KeyCode.LeftWindows, KeyCode.RightWindows,
        };

        private static KeyCode MouseToKey(int m) => m switch
        {
            0 => KeyCode.Mouse0,
            1 => KeyCode.Mouse1,
            2 => KeyCode.Mouse2,
            3 => KeyCode.Mouse3,
            4 => KeyCode.Mouse4,
            5 => KeyCode.Mouse5,
            6 => KeyCode.Mouse6,
            _ => KeyCode.None
        };

        private static string FormatKey(KeyCode key) => key switch
        {
            KeyCode.None => Localization.Get("vc.key.none"),
            KeyCode.LeftShift => Localization.Get("vc.key.leftShift"),
            KeyCode.RightShift => Localization.Get("vc.key.rightShift"),
            KeyCode.LeftControl => Localization.Get("vc.key.leftCtrl"),
            KeyCode.RightControl => Localization.Get("vc.key.rightCtrl"),
            KeyCode.LeftAlt => Localization.Get("vc.key.leftAlt"),
            KeyCode.RightAlt => Localization.Get("vc.key.rightAlt"),
            KeyCode.AltGr => "AltGr",
            KeyCode.LeftCommand => Localization.Get("vc.key.leftCommand"),
            KeyCode.RightCommand => Localization.Get("vc.key.rightCommand"),
            KeyCode.LeftWindows => Localization.Get("vc.key.leftWindows"),
            KeyCode.RightWindows => Localization.Get("vc.key.rightWindows"),
            KeyCode.Mouse0 => "MB1",
            KeyCode.Mouse1 => "MB2",
            KeyCode.Mouse2 => "MB3",
            KeyCode.Mouse3 => "MB4",
            KeyCode.Mouse4 => "MB5",
            KeyCode.Mouse5 => "MB6",
            KeyCode.Mouse6 => "MB7",
            _ => key.ToString(),
        };

        private static readonly KeyCode[] _keyCandidates = BuildKeyCandidates();

        private static KeyCode[] BuildKeyCandidates()
        {
            var list = new List<KeyCode>();
            foreach (var v in Enum.GetValues(typeof(KeyCode)))
            {
                var kc = (KeyCode)v;
                if ((int)kc >= (int)KeyCode.Mouse0 && (int)kc <= (int)KeyCode.Mouse6) continue;
                list.Add(kc);
            }
            return list.ToArray();
        }
    }

    public sealed class ValueRow : Row
    {
        private TextMeshProUGUI _value = null!;

        public ValueRow Build(
            RectTransform pane,
            string label,
            string value,
            float width,
            float y,
            float height,
            string? helpText = null)
        {
            BuildBase(pane, label, width, y, height, helpText);

            var field = Rect("ValueField", Root);
            field.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            float fieldW = Mathf.Max(1f, (PaneW - EdgePad) - ControlLeft);
            field.sizeDelta = new Vector2(fieldW, 36f);
            field.anchoredPosition = new Vector2(ControlLeft, 0f);
            var fieldImg = field.gameObject.AddComponent<Image>();
            fieldImg.sprite = Rounded(true);
            fieldImg.type = Image.Type.Sliced;
            fieldImg.color = ControlBg;
            fieldImg.raycastTarget = false;

            _value = Text("Value", field, value, 18f, TextPrimary, TextAlignmentOptions.Left, FontStyles.Normal);
            _value.overflowMode = TextOverflowModes.Ellipsis;
            _value.enableAutoSizing = true;
            _value.fontSizeMax = 18f;
            _value.fontSizeMin = 12f;
            _value.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _value.rectTransform.offsetMin = new Vector2(14f, 0f);
            _value.rectTransform.offsetMax = new Vector2(-14f, 0f);
            return this;
        }

        public override void Tick(float dt) => TickHover();
    }

    public sealed class InfoRow : Row
    {
        public InfoRow Build(
            RectTransform pane,
            string message,
            float width,
            float y,
            float height)
        {
            BuildBase(pane, message, width, y, height);
            Title.color = TextMuted;
            Title.fontSizeMax = 19f;
            Title.fontSizeMin = 14f;
            Title.overflowMode = TextOverflowModes.Overflow;
            Title.enableWordWrapping = true;
            Title.rectTransform.sizeDelta = new Vector2(PaneW - EdgePad * 2f, Height);
            return this;
        }

        public override void Tick(float dt) => TickHover();
    }
}
