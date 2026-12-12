#pragma warning disable CS8602, CS8603
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

public static class UiDropdown
{
    private static GameObject? _drop;

    public static bool IsShowing => _drop != null;

    public static void Show(string title, string[] options, int currentIndex, Action<int> onSelect)
    {
        Hide();

        var canvas = HudUi.EnsureCanvas();
        var drop = new GameObject("VC_Dropdown");
        _drop = drop;
        drop.transform.SetParent(canvas.transform, false);
        var rt = drop.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var dim = HudUi.CreateImage(drop.transform, "Dim", Vector2.zero, Vector2.zero, HudUi.PixelSprite, new Color(0f, 0f, 0f, 0.32f));
        var dimRt = (RectTransform)dim.transform;
        dimRt.anchorMin = Vector2.zero;
        dimRt.anchorMax = Vector2.one;
        dimRt.offsetMin = Vector2.zero;
        dimRt.offsetMax = Vector2.zero;
        var dimBtn = dim.gameObject.AddComponent<Button>();
        dimBtn.transition = Selectable.Transition.None;
        Action hideHandler = () => { try { Hide(); } catch { } };
        dimBtn.onClick.AddListener(hideHandler);

        const float rowH = 64f;
        const float titleH = 56f;
        const float pad = 24f;
        float pw = 520f;
        float ph = titleH + options.Length * rowH + pad * 2f;
        var panel = HudUi.CreatePanel(drop.transform, "Panel", new Vector2(pw, ph),
            new Color(0.88f, 0.94f, 1f, 1f), new Color(0.07f, 0.10f, 0.16f, 0.97f), 6f);

        HudUi.CreateText(panel, "Title", title, new Vector2(0f, ph * 0.5f - 34f), new Vector2(pw - 60f, 40f),
            26f, new Color(0.92f, 0.95f, 1f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);

        float topY = ph * 0.5f - titleH - 10f;
        for (int i = 0; i < options.Length; i++)
        {
            int idx = i;
            float y = topY - rowH * i - rowH * 0.5f;
            bool selected = i == currentIndex;
            HudUi.CreateButton(panel,
                (selected ? ">  " : "     ") + options[i],
                new Vector2(0f, y), new Vector2(pw - 80f, rowH - 10f),
                selected ? new Color(0.20f, 0.45f, 0.85f, 1f) : new Color(0.16f, 0.20f, 0.28f, 1f),
                () => { onSelect?.Invoke(idx); Hide(); },
                24f, new Color(0.92f, 0.96f, 1f, 1f), FontStyles.Bold);
        }
    }

    public static void Hide()
    {
        if (_drop != null) Object.Destroy(_drop);
        _drop = null;
    }
}
