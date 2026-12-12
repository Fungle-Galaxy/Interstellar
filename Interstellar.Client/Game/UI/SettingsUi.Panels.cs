using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

internal static partial class SettingsUi
{
    public sealed class PanelShell
    {
        public readonly GameObject Root;
        public readonly RectTransform RootRect;
        public readonly CanvasGroup Group;
        public readonly RectTransform HeaderRect;
        public readonly RectTransform RailRoot;
        public readonly RectTransform PaneRoot;
        public readonly RectTransform PaneClip;
        public readonly float Width;
        public readonly float Height;
        public readonly float RailWidth;
        public readonly float PaneWidth;
        public readonly float PaneHeight;

        private readonly Image _closeImg;
        private readonly RectTransform _closeRt;
        private readonly Image _closeBar1;
        private readonly Image _closeBar2;
        private float _closeScale = 1f;
        private readonly Action _onClose;
        private readonly bool _guided;
        private readonly Color32 _closeRestColor;
        private bool _dragging;
        private Vector2 _dragOffset;
        private Vector2 _userPosition;
        private Vector2 _layoutOffset;

        public PanelShell(
            string objName,
            string title,
            float w,
            float h,
            Action onClose,
            bool rail = true,
            bool backdrop = true,
            bool guided = false)
        {
            Width = w; Height = h;
            _onClose = onClose;
            _guided = guided;
            _closeRestColor = guided ? new Color32(20, 25, 33, 205) : ControlBg;

            Root = Rect(objName, Canvas.transform).gameObject;
            RootRect = Root.GetComponent<RectTransform>();
            RootRect.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            RootRect.sizeDelta = new Vector2(w, h);
            _userPosition = Vector2.zero;
            _layoutOffset = Vector2.zero;
            ApplyRootPosition();

            Group = Root.AddComponent<CanvasGroup>();

            if (backdrop)
            {
                var backdropRt = Rect("Backdrop", RootRect);
                backdropRt.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                backdropRt.sizeDelta = new Vector2(8000f, 8000f);
                backdropRt.anchoredPosition = Vector2.zero;
                backdropRt.SetAsFirstSibling();
                var backdropImg = backdropRt.gameObject.AddComponent<Image>();
                backdropImg.sprite = Solid(Color.white);
                backdropImg.color = Backdrop;
                backdropImg.raycastTarget = true;
            }

            var shadow = GlowImage("DropShadow", RootRect,
                guided ? new Color32(0, 0, 0, 112) : PanelShadow);
            shadow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            shadow.rectTransform.offsetMin = guided
                ? new Vector2(-26f, -30f)
                : new Vector2(-46f, -54f);
            shadow.rectTransform.offsetMax = guided
                ? new Vector2(26f, 22f)
                : new Vector2(46f, 38f);

            var rimGlow = GlowImage("RimGlow", RootRect,
                guided ? new Color32(34, 211, 238, 18) : AccentGlow);
            rimGlow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            float rimInset = guided ? 10f : 22f;
            rimGlow.rectTransform.offsetMin = new Vector2(-rimInset, -rimInset);
            rimGlow.rectTransform.offsetMax = new Vector2(rimInset, rimInset);

            var surface = Rect("Surface", RootRect);
            surface.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            surface.offsetMin = Vector2.zero;
            surface.offsetMax = Vector2.zero;
            var surfaceImg = surface.gameObject.AddComponent<Image>();
            surfaceImg.sprite = PanelGradient();
            surfaceImg.type = Image.Type.Sliced;
            surfaceImg.color = Color.white;
            surfaceImg.raycastTarget = false;

            const float headerH = 76f;
            HeaderRect = Rect("Header", RootRect);
            HeaderRect.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            HeaderRect.sizeDelta = new Vector2(0f, headerH);
            HeaderRect.anchoredPosition = Vector2.zero;
            var headerBg = HeaderRect.gameObject.AddComponent<Image>();
            headerBg.sprite = guided ? Solid(Color.white) : HeaderGradient();
            headerBg.type = guided ? Image.Type.Simple : Image.Type.Sliced;
            headerBg.color = guided ? new Color32(16, 20, 27, 255) : Color.white;
            headerBg.raycastTarget = false;

            var headerDivider = Panel("HeaderDivider", HeaderRect, Divider, false);
            headerDivider.rectTransform.Anchor(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            headerDivider.rectTransform.sizeDelta = new Vector2(0f, 1.5f);
            headerDivider.rectTransform.anchoredPosition = new Vector2(0f, 0f);

            float titleSize = guided ? 30f : 32f;
            var titleTmp = Text("Title", HeaderRect, title, titleSize, TextBright,
                TextAlignmentOptions.Left, FontStyles.Bold);
            titleTmp.characterSpacing = guided ? 1.5f : 6f;
            titleTmp.overflowMode = TextOverflowModes.Ellipsis;
            if (guided)
            {
                titleTmp.enableAutoSizing = true;
                titleTmp.fontSizeMin = 24f;
                titleTmp.fontSizeMax = titleSize;
            }
            titleTmp.rectTransform.Anchor(new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f));
            titleTmp.rectTransform.sizeDelta = new Vector2(guided ? -170f : -200f, headerH);
            titleTmp.rectTransform.anchoredPosition = new Vector2(guided ? 32f : 38f, 0f);

            _closeRt = Rect("Close", HeaderRect);
            _closeRt.Anchor(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            _closeRt.sizeDelta = new Vector2(46f, 46f);
            _closeRt.anchoredPosition = new Vector2(-24f, 0f);
            _closeImg = _closeRt.gameObject.AddComponent<Image>();
            _closeImg.sprite = Rounded(true);
            _closeImg.type = Image.Type.Sliced;
            _closeImg.color = _closeRestColor;
            _closeImg.raycastTarget = false;
            _closeBar1 = CloseBar(_closeRt, 45f);
            _closeBar2 = CloseBar(_closeRt, -45f);

            const float pad = 20f;
            const float clipPad = 8f;
            RailWidth = rail ? Mathf.Round(w * 0.25f) : 0f;

            RailRoot = Rect("Rail", RootRect);
            RailRoot.Anchor(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f));
            RailRoot.offsetMin = new Vector2(0f, 0f);
            RailRoot.offsetMax = new Vector2(RailWidth, -headerH);
            if (rail)
            {
                var railBg = RailRoot.gameObject.AddComponent<Image>();
                railBg.sprite = Rounded(true);
                railBg.type = Image.Type.Sliced;
                railBg.color = RailSurface;
                railBg.raycastTarget = false;

                var railDiv = Rect("RailDivider", RootRect);
                railDiv.Anchor(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f));
                railDiv.offsetMin = new Vector2(RailWidth, 0f);
                railDiv.offsetMax = new Vector2(RailWidth + 1.5f, -headerH);
                var railDivImg = railDiv.gameObject.AddComponent<Image>();
                railDivImg.sprite = Solid(Color.white);
                railDivImg.color = Divider;
                railDivImg.raycastTarget = false;
            }

            PaneWidth = w - RailWidth - pad * 2f;
            PaneHeight = h - headerH - pad * 2f;

            var inner = Panel("InnerPane", RootRect, PanelInner, true);
            inner.color = guided ? new Color32(10, 14, 20, 255) : new Color32(0, 0, 0, 70);
            inner.rectTransform.Anchor(new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            inner.rectTransform.offsetMin = new Vector2(RailWidth + pad, pad);
            inner.rectTransform.offsetMax = new Vector2(-pad, -headerH - pad);

            PaneClip = Rect("PaneClip", RootRect);
            PaneClip.Anchor(new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            PaneClip.offsetMin = new Vector2(RailWidth + pad + clipPad, pad + clipPad);
            PaneClip.offsetMax = new Vector2(-pad - clipPad, -headerH - pad - clipPad);
            PaneClip.gameObject.AddComponent<RectMask2D>();

            PaneRoot = Rect("PaneContent", PaneClip);
            PaneRoot.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            PaneRoot.offsetMin = new Vector2(0f, 0f);
            PaneRoot.offsetMax = new Vector2(0f, 0f);
            PaneRoot.sizeDelta = new Vector2(0f, 0f);
            PaneRoot.anchoredPosition = Vector2.zero;
        }

        private static Image CloseBar(RectTransform parent, float angle)
        {
            var rt = Rect("CloseBar", parent);
            rt.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            rt.sizeDelta = new Vector2(22f, 3.4f);
            rt.anchoredPosition = Vector2.zero;
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded(true);
            img.type = Image.Type.Sliced;
            img.color = TextMuted;
            img.raycastTarget = false;
            return img;
        }

        public void TickHeader()
        {
            bool overClose = Contains(_closeRt);
            _closeImg.color = Lerp(_closeImg.color, overClose ? CloseHover : _closeRestColor, 0.3f);
            var barColor = Lerp(_closeBar1.color, overClose ? TextBright : TextMuted, 0.3f);
            _closeBar1.color = barColor;
            _closeBar2.color = barColor;
            _closeScale = Mathf.Lerp(_closeScale, overClose ? 1.14f : 1f, 0.3f);
            _closeRt.localScale = new Vector3(_closeScale, _closeScale, 1f);

            if (Input.GetMouseButtonDown(0))
            {
                if (overClose) { _onClose(); return; }
                if (!_guided && Contains(HeaderRect) && LocalPoint(CanvasRect, out var lp))
                {
                    _dragging = true;
                    _dragOffset = _userPosition - lp;
                }
            }
            else if (Input.GetMouseButton(0) && _dragging)
            {
                if (LocalPoint(CanvasRect, out var lp))
                {
                    _userPosition = lp + _dragOffset;
                    ApplyRootPosition();
                }
            }
            else
            {
                _dragging = false;
            }
        }

        public void SetLayoutOffset(Vector2 offset)
        {
            _layoutOffset = offset;
            ApplyRootPosition();
        }

        private void ApplyRootPosition()
        {
            if (RootRect != null)
                RootRect.anchoredPosition = _userPosition + _layoutOffset;
        }
    }

    public sealed class CategoryRail
    {
        private sealed class Item
        {
            public RectTransform Root = null!;
            public Image Hover = null!;
            public TextMeshProUGUI Label = null!;
            public float Y;
        }

        private readonly List<Item> _items = new();
        private int _selected;
        public int Selected => _selected;
        public Action<int>? OnSelect;

        private RectTransform _highlight = null!;
        private RectTransform _hiBar = null!;
        private float _hiY;
        private const float RowH = 62f;
        private const float ItemH = RowH - 8f;

        public void Build(RectTransform railRoot, float railWidth, string[] labels,
            (int index, string title)[]? sections = null)
        {
            const float top = -22f;
            const float sectionGap = 30f;

            var hiGlow = GlowImage("RailGlow", railRoot, AccentGlow);
            _highlight = Rect("RailHighlight", railRoot);
            _highlight.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            _highlight.sizeDelta = new Vector2(-16f, ItemH);
            var hiImg = _highlight.gameObject.AddComponent<Image>();
            hiImg.sprite = Rounded();
            hiImg.type = Image.Type.Sliced;
            hiImg.color = AccentFaint;
            hiImg.raycastTarget = false;
            hiGlow.rectTransform.SetParent(_highlight, false);
            hiGlow.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            hiGlow.rectTransform.offsetMin = new Vector2(-6f, -6f);
            hiGlow.rectTransform.offsetMax = new Vector2(6f, 6f);

            _hiBar = Rect("RailBar", _highlight);
            _hiBar.Anchor(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _hiBar.sizeDelta = new Vector2(4f, ItemH - 14f);
            _hiBar.anchoredPosition = new Vector2(6f, 0f);
            var barImg = _hiBar.gameObject.AddComponent<Image>();
            barImg.sprite = Rounded(true);
            barImg.type = Image.Type.Sliced;
            barImg.color = Accent;
            barImg.raycastTarget = false;

            float y = top;
            for (int i = 0; i < labels.Length; i++)
            {
                if (sections != null)
                {
                    for (int sidx = 0; sidx < sections.Length; sidx++)
                    {
                        if (sections[sidx].index != i) continue;
                        y -= sectionGap;
                        BuildSection(railRoot, sections[sidx].title, y + ItemH * 0.5f);
                        break;
                    }
                }

                var rt = Rect("Cat_" + labels[i], railRoot);
                rt.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                rt.sizeDelta = new Vector2(-16f, ItemH);
                rt.anchoredPosition = new Vector2(0f, y);

                var hover = rt.gameObject.AddComponent<Image>();
                hover.sprite = Rounded();
                hover.type = Image.Type.Sliced;
                hover.color = Clear;
                hover.raycastTarget = false;

                var label = Text("Label", rt, labels[i], 19f, TextMuted, TextAlignmentOptions.Left, FontStyles.Bold);
                label.characterSpacing = 3f;
                label.rectTransform.Anchor(new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f));
                label.rectTransform.sizeDelta = new Vector2(-32f, RowH);
                label.rectTransform.anchoredPosition = new Vector2(22f, 0f);

                _items.Add(new Item { Root = rt, Hover = hover, Label = label, Y = y });
                y -= RowH;
            }

            _hiY = _items.Count > 0 ? _items[_selected].Y : top;
            _highlight.anchoredPosition = new Vector2(0f, _hiY);
            Apply();
        }

        public void Tick()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                bool sel = i == _selected;
                var it = _items[i];
                bool hover = !sel && Contains(it.Root);
                it.Hover.color = Lerp(it.Hover.color, hover ? RowHover : Clear, 0.25f);
                it.Label.color = Lerp(it.Label.color, sel ? Accent : (hover ? TextPrimary : TextMuted), 0.25f);
                if (hover && Input.GetMouseButtonDown(0)) Select(i);
            }

            if (_items.Count > 0)
            {
                float target = _items[_selected].Y;
                _hiY = Mathf.Lerp(_hiY, target, 0.3f);
                _highlight.anchoredPosition = new Vector2(0f, _hiY);
            }
        }

        public void Select(int idx)
        {
            if (idx < 0 || idx >= _items.Count || idx == _selected) { if (idx == _selected) return; }
            _selected = Mathf.Clamp(idx, 0, _items.Count - 1);
            Apply();
            OnSelect?.Invoke(_selected);
        }

        private void Apply()
        {
            for (int i = 0; i < _items.Count; i++)
                _items[i].Label.color = i == _selected ? Accent : TextMuted;
        }

        private static void BuildSection(RectTransform railRoot, string title, float y)
        {
            var div = Rect("RailSectionDiv", railRoot);
            div.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            div.sizeDelta = new Vector2(-32f, 1f);
            div.anchoredPosition = new Vector2(0f, y + 13f);
            var divImg = div.gameObject.AddComponent<Image>();
            divImg.sprite = Solid(Color.white);
            divImg.color = Divider;
            divImg.raycastTarget = false;

            var label = Text("RailSectionLabel", railRoot, title, 13f, TextFaint, TextAlignmentOptions.Left, FontStyles.Bold);
            label.characterSpacing = 4f;
            label.rectTransform.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            label.rectTransform.sizeDelta = new Vector2(-44f, 20f);
            label.rectTransform.anchoredPosition = new Vector2(22f, y - 4f);
        }
    }

}
