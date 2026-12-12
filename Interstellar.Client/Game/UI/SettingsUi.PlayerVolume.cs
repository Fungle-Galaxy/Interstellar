using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

internal static partial class SettingsUi
{

    public sealed class LiveLevelMeter
    {
        private readonly RectTransform _root;
        private readonly RectTransform _fill;
        private readonly Image _fillImage;
        private readonly float _width;
        private readonly float _height;
        private float _display;
        private float _target;
        private bool _speaking;

        public LiveLevelMeter(RectTransform parent, string name, float width, float height = 6f)
        {
            _width = Mathf.Max(1f, width);
            _height = Mathf.Max(2f, height);

            _root = Rect(name, parent);
            _root.sizeDelta = new Vector2(_width, _height);
            var trackImage = _root.gameObject.AddComponent<Image>();
            trackImage.sprite = Rounded(true);
            trackImage.type = Image.Type.Sliced;
            trackImage.color = TrackBg;
            trackImage.raycastTarget = false;

            _fill = Rect("Fill", _root);
            _fill.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _fill.sizeDelta = new Vector2(0f, _height);
            _fill.anchoredPosition = Vector2.zero;
            _fillImage = _fill.gameObject.AddComponent<Image>();
            _fillImage.sprite = Rounded(true);
            _fillImage.type = Image.Type.Sliced;
            _fillImage.color = LevelMeterGreen;
            _fillImage.raycastTarget = false;
        }

        public RectTransform Root => _root;
        public float DisplayLevel => _display;
        public bool IsSpeaking => _speaking;

        public void SetLevel(float level, bool speaking)
        {
            _target = Mathf.Sqrt(Mathf.Clamp01(level));
            _speaking = speaking;
        }

        public void ClearImmediately()
        {
            _target = 0f;
            _display = 0f;
            _speaking = false;
            _fill.sizeDelta = new Vector2(0f, _height);
            _fillImage.color = LevelMeterGreen;
        }

        public void Tick(float dt)
        {
            dt = Mathf.Max(0f, dt);
            _display = _target >= _display
                ? _target
                : Mathf.Max(_target, _display - LevelMeterRelease * dt);
            _fill.sizeDelta = new Vector2(_width * _display, _height);
            _fillImage.color = LevelMeterColor(_display);
        }
    }

    private static Color LevelMeterColor(float t) => t < 0.55f
        ? Color.Lerp(LevelMeterGreen, LevelMeterYellow, t / 0.55f)
        : Color.Lerp(LevelMeterYellow, LevelMeterRed, (t - 0.55f) / 0.45f);

    public sealed class PlayerVolumeRow : Row
    {
        private readonly Func<float> _get;
        private readonly Action<float> _onChange;
        private readonly Action _onCommit;
        private readonly PlayerControl? _pc;
        private readonly float _min, _max;
        private readonly Func<bool>? _enabled;

        public byte PlayerId;

        private RectTransform _track = null!;
        private RectTransform _fill = null!;
        private Image _fillImg = null!;
        private RectTransform _knob = null!;
        private Image _knobImg = null!;
        private LiveLevelMeter _levelMeter = null!;
        private Image _avatarGlow = null!;
        private Image _avatarImg = null!;
        private readonly List<Image> _avatarLayers = new();
        private List<CrewmateIcon.AvatarLayer>? _appliedAvatar;
        private RectTransform _resetRt = null!;
        private Image _resetImg = null!;
        private TextMeshProUGUI _value = null!;
        private Color _glowColor;
        private float _trackW;
        private bool _dragging;
        private bool _changed;
        private bool _dimmed;
        public override bool IsDragging => _dragging;

        private static readonly Color32 FillLow = new(46, 82, 140, 235);
        private static readonly Color32 FillBoost = new(235, 171, 61, 235);

        private static Sprite? _resetIcon;
        private static Sprite ResetIcon => _resetIcon ??= BuildResetIcon();

        public PlayerVolumeRow(
            Func<float> get,
            Action<float> onChange,
            Action onCommit,
            PlayerControl? pc,
            float min,
            float max,
            Func<bool>? enabled = null)
        {
            _get = get;
            _onChange = onChange;
            _onCommit = onCommit;
            _pc = pc;
            _min = min;
            _max = max;
            _enabled = enabled;
        }

        private void ApplyAvatar()
        {
            var layers = CrewmateIcon.AvatarLayersFor(_pc);
            if (layers != null)
            {
                if (ReferenceEquals(layers, _appliedAvatar)) return;
                BuildAvatarStack(layers);
                _appliedAvatar = layers;
                return;
            }
            if (_appliedAvatar != null)
            {
                ClearAvatarStack();
                _appliedAvatar = null;
            }
            var av = CrewmateIcon.SpriteFor(_pc);
            if (av != null && !ReferenceEquals(av, _avatarImg.sprite))
            {
                _avatarImg.enabled = true;
                _avatarImg.sprite = av;
                _avatarImg.type = Image.Type.Simple;
                _avatarImg.preserveAspect = true;
                _avatarImg.color = Color.white;
            }
        }

        private void BuildAvatarStack(List<CrewmateIcon.AvatarLayer> layers)
        {
            ClearAvatarStack();
            if (layers.Count == 0) return;
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < layers.Count; i++)
            {
                var r = layers[i].Local;
                if (r.xMin < minX) minX = r.xMin;
                if (r.xMax > maxX) maxX = r.xMax;
                if (r.yMin < minY) minY = r.yMin;
                if (r.yMax > maxY) maxY = r.yMax;
            }
            var slot = _avatarImg.rectTransform;
            float spanX = Mathf.Max(maxX - minX, 1e-4f);
            float spanY = Mathf.Max(maxY - minY, 1e-4f);
            float k = Mathf.Min(slot.sizeDelta.x / spanX, slot.sizeDelta.y / spanY);
            float cx = (minX + maxX) * 0.5f;
            float cy = (minY + maxY) * 0.5f;

            _avatarImg.enabled = false;
            for (int i = 0; i < layers.Count; i++)
            {
                var L = layers[i];
                var rt = Rect("Layer" + i, slot);
                rt.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                rt.sizeDelta = new Vector2(L.Local.width * k, L.Local.height * k);
                rt.anchoredPosition = new Vector2(
                    (L.Local.x + L.Local.width * 0.5f - cx) * k,
                    (L.Local.y + L.Local.height * 0.5f - cy) * k);
                rt.localScale = new Vector3(L.FlipX ? -1f : 1f, L.FlipY ? -1f : 1f, 1f);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = L.Sprite;
                img.color = L.Tint;
                img.raycastTarget = false;
                _avatarLayers.Add(img);
            }
        }

        private void ClearAvatarStack()
        {
            for (int i = 0; i < _avatarLayers.Count; i++)
            {
                var img = _avatarLayers[i];
                if (img != null) Object.Destroy(img.gameObject);
            }
            _avatarLayers.Clear();
            if (_avatarImg != null) _avatarImg.enabled = true;
        }

        public PlayerVolumeRow Build(RectTransform pane, string name, float width, float y, float height)
        {
            BuildBase(pane, "", width, y, height);

            const float avatarD = 50f;
            float avatarCx = EdgePad + avatarD * 0.5f;
            float textLeft = EdgePad + avatarD + 14f;
            const float textColW = 156f;

            _avatarGlow = GlowImage("AvatarGlow", Root, Clear);
            _avatarGlow.rectTransform.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
            _avatarGlow.rectTransform.sizeDelta = new Vector2(avatarD + 22f, avatarD + 22f);
            _avatarGlow.rectTransform.anchoredPosition = new Vector2(avatarCx, 0f);

            _glowColor = CrewmateIcon.ColorFor(_pc);

            var avatarRt = Rect("Avatar", Root);
            avatarRt.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
            avatarRt.sizeDelta = new Vector2(avatarD, avatarD);
            avatarRt.anchoredPosition = new Vector2(avatarCx, 0f);
            _avatarImg = avatarRt.gameObject.AddComponent<Image>();
            var body = CrewmateIcon.SpriteFor(_pc);
            if (body != null)
            {
                _avatarImg.sprite = body;
                _avatarImg.preserveAspect = true;
                _avatarImg.color = Color.white;
            }
            else
            {
                _avatarImg.sprite = Rounded(true);
                _avatarImg.type = Image.Type.Sliced;
                _avatarImg.color = _glowColor;
            }
            _avatarImg.raycastTarget = false;

            var nameTmp = Text("Name", Root, name, 19f, TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            nameTmp.rectTransform.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            nameTmp.rectTransform.sizeDelta = new Vector2(textColW, 30f);
            nameTmp.rectTransform.anchoredPosition = new Vector2(textLeft, 13f);

            _levelMeter = new LiveLevelMeter(Root, "MeterTrack", textColW);
            _levelMeter.Root.Anchor(
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _levelMeter.Root.anchoredPosition = new Vector2(textLeft, -15f);

            const float resetD = 36f;
            const float pillW = 60f;
            const float gap = 14f;
            float sliderLeft = textLeft + textColW + ColGap;
            float resetLeft = PaneW - EdgePad - resetD;
            float pillLeft = resetLeft - gap - pillW;
            float sliderRight = pillLeft - gap;
            _trackW = Mathf.Max(120f, sliderRight - sliderLeft);

            _track = Rect("Track", Root);
            _track.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _track.sizeDelta = new Vector2(_trackW, 9f);
            _track.anchoredPosition = new Vector2(sliderLeft, 0f);
            var trackImg = _track.gameObject.AddComponent<Image>();
            trackImg.sprite = Rounded(true);
            trackImg.type = Image.Type.Sliced;
            trackImg.color = TrackBg;
            trackImg.raycastTarget = false;

            float midT = Mathf.Approximately(_max, _min) ? 0.5f : (1f - _min) / (_max - _min);
            var mid = Rect("Mid", _track);
            mid.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
            mid.sizeDelta = new Vector2(2f, 18f);
            mid.anchoredPosition = new Vector2(_trackW * midT, 0f);
            var midImg = mid.gameObject.AddComponent<Image>();
            midImg.sprite = Solid(Color.white);
            midImg.color = AccentSoft;
            midImg.raycastTarget = false;

            _fill = Rect("Fill", _track);
            _fill.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _fill.sizeDelta = new Vector2(0f, 9f);
            _fillImg = _fill.gameObject.AddComponent<Image>();
            _fillImg.sprite = Rounded(true);
            _fillImg.type = Image.Type.Sliced;
            _fillImg.color = Accent;
            _fillImg.raycastTarget = false;

            _knob = Rect("Knob", _track);
            _knob.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
            _knob.sizeDelta = new Vector2(22f, 22f);
            var knobShadow = GlowImage("KnobShadow", _knob, new Color32(0, 0, 0, 140));
            knobShadow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            knobShadow.rectTransform.offsetMin = new Vector2(-5f, -7f);
            knobShadow.rectTransform.offsetMax = new Vector2(5f, 3f);
            _knobImg = Rect("KnobFill", _knob).gameObject.AddComponent<Image>();
            _knobImg.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _knobImg.rectTransform.offsetMin = Vector2.zero;
            _knobImg.rectTransform.offsetMax = Vector2.zero;
            _knobImg.sprite = Rounded(true);
            _knobImg.type = Image.Type.Sliced;
            _knobImg.color = TextBright;
            _knobImg.raycastTarget = false;

            var pill = Rect("Pill", Root);
            pill.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            pill.sizeDelta = new Vector2(pillW, 34f);
            pill.anchoredPosition = new Vector2(pillLeft, 0f);
            var pillImg = pill.gameObject.AddComponent<Image>();
            pillImg.sprite = Rounded(true);
            pillImg.type = Image.Type.Sliced;
            pillImg.color = AccentFaint;
            pillImg.raycastTarget = false;
            _value = Text("Value", pill, "", 18f, Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            _value.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            _value.rectTransform.offsetMin = new Vector2(4f, 0f);
            _value.rectTransform.offsetMax = new Vector2(-4f, 0f);

            _resetRt = Rect("Reset", Root);
            _resetRt.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _resetRt.sizeDelta = new Vector2(resetD, resetD);
            _resetRt.anchoredPosition = new Vector2(resetLeft, 0f);
            _resetImg = _resetRt.gameObject.AddComponent<Image>();
            _resetImg.sprite = Rounded();
            _resetImg.type = Image.Type.Sliced;
            _resetImg.color = ControlBg;
            _resetImg.raycastTarget = false;
            var iconRt = Rect("ResetIcon", _resetRt);
            iconRt.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            iconRt.sizeDelta = new Vector2(22f, 22f);
            var iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = ResetIcon;
            iconImg.preserveAspect = true;
            iconImg.color = TextPrimary;
            iconImg.raycastTarget = false;

            ApplyVisual();
            return this;
        }

        private static Sprite BuildResetIcon()
        {
            const int s = 64;
            const float c = (s - 1) * 0.5f;
            const float radius = 21f;
            const float stroke = 4.5f;
            const float gapStart = 40f;
            const float gapEnd = 120f;

            float headRad = gapStart * Mathf.Deg2Rad;
            var headDir = new Vector2(-Mathf.Sin(headRad), Mathf.Cos(headRad));
            var headNorm = new Vector2(Mathf.Cos(headRad), Mathf.Sin(headRad));
            var headBase = new Vector2(c + radius * Mathf.Cos(headRad), c + radius * Mathf.Sin(headRad));
            var headTip = headBase + headDir * 12f;
            var headLeft = headBase + headNorm * 8f;
            var headRight = headBase - headNorm * 8f;

            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    if (a < 0f) a += 360f;
                    bool arc = Mathf.Abs(r - radius) <= stroke * 0.5f
                               && (a <= gapStart || a >= gapEnd);
                    bool head = InTriangle(new Vector2(x, y), headTip, headLeft, headRight);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, arc || head ? 1f : 0f));
                }
            tex.Apply();

            var sprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            sprite.hideFlags |= HideFlags.HideAndDontSave;
            return sprite;
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b);
            float d2 = Cross(p, b, c);
            float d3 = Cross(p, c, a);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }

        private static float Cross(Vector2 p, Vector2 a, Vector2 b)
            => (a.x - p.x) * (b.y - p.y) - (a.y - p.y) * (b.x - p.x);

        private static Color FillColor(float v)
        {
            if (v <= 1f) return Color.Lerp(FillLow, Accent, Mathf.Clamp01(v));
            return Color.Lerp(Accent, FillBoost, Mathf.Clamp01(v - 1f));
        }

        private static string ValueColor(float v)
            => v < 0.005f ? "#8C9CB2" : v > 1.005f ? "#F2AB3D" : "#22D3EE";

        private int _lastPct = int.MinValue;
        private string? _lastValueColor;

        private void ApplyVisual()
        {
            float v = Mathf.Clamp(_get(), _min, _max);
            float t = Mathf.Approximately(_max, _min) ? 0f : (v - _min) / (_max - _min);
            _fill.sizeDelta = new Vector2(_trackW * t, 9f);
            if (!_dimmed) _fillImg.color = FillColor(v);
            _knob.anchoredPosition = new Vector2(_trackW * t, 0f);
            int pct = Mathf.RoundToInt(v * 100f);
            string c = ValueColor(v);
            if (pct != _lastPct || !ReferenceEquals(c, _lastValueColor))
            {
                _lastPct = pct;
                _lastValueColor = c;
                _value.text = $"<color={c}>{pct}%</color>";
            }
        }

        public void SetLevel(float level, bool speaking) => _levelMeter.SetLevel(level, speaking);

        public bool HasVisibleMeter =>
            _levelMeter.IsSpeaking || _levelMeter.DisplayLevel > 0.001f;

        public void ClearLevelImmediately()
        {
            _levelMeter.ClearImmediately();
            var glow = _glowColor;
            glow.a = 0f;
            _avatarGlow.color = glow;
        }

        public override void OnMouseDown()
        {
            if (Contains(_resetRt))
            {
                RebindRow.CancelCaptureForExternalPointer();
                _onChange(1f);
                _onCommit();
                ApplyVisual();
                return;
            }
            if (_enabled != null && !_enabled()) return;
            if (Contains(_track) || Contains(_knob))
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

        public override void OnMouseUp()
        {
            if (_dragging && _changed) { _onCommit(); _changed = false; }
            _dragging = false;
        }

        private void ApplyFromMouse()
        {
            if (!LocalPoint(_track, out var lp)) return;
            float t = Mathf.Clamp01(lp.x / _trackW);
            float v = (float)Math.Round(_min + t * (_max - _min), 2);
            if (Mathf.Abs(v - _get()) < 0.0001f) return;
            _onChange(v);
            _changed = true;
            ApplyVisual();
        }

        public override void Tick(float dt)
        {
            TickHover();
            if (!_dragging) ApplyVisual();
            _resetImg.color = Lerp(_resetImg.color, Contains(_resetRt) ? ControlHover : ControlBg, 0.25f);

            if (_enabled != null && !_enabled())
            {
                _fillImg.color = Lerp(_fillImg.color, Dim(_fillImg.color), 0.25f);
                _knobImg.color = Lerp(_knobImg.color, Dim(_knobImg.color), 0.25f);
                _dimmed = true;
            }
            else if (_dimmed)
            {
                _dimmed = false;
                _knobImg.color = TextBright;
                _fillImg.color = FillColor(Mathf.Clamp(_get(), _min, _max));
            }

            if (_avatarImg != null) ApplyAvatar();

            _levelMeter.Tick(dt);
            float shown = _levelMeter.DisplayLevel;
            var g = _glowColor;
            g.a = _levelMeter.IsSpeaking ? 0.30f + 0.45f * shown : 0f;
            _avatarGlow.color = g;
        }
    }
}
