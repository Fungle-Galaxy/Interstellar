#pragma warning disable CS8602, CS8603, CS8618
using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

public class SettingsWindow : MonoBehaviour
{
    public SettingsWindow(System.IntPtr ptr) : base(ptr) { }

    public static SettingsWindow? Instance { get; private set; }

    public bool ShowWindow => Interstellar.Game.UI.VoiceSettingsPanel.IsOpen;

    private bool _isAndroid => Application.platform == RuntimePlatform.Android;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        try { Interstellar.Game.UI.VoiceSettingsPanel.Hide(); } catch { }
    }

    void Update()
    {
        VoiceChipEntries.TickAll();

        if (!Interstellar.Game.UI.SettingsUi.SuppressGlobalHotkeys && VoiceConfig.ChordDown(VoiceChord.SettingsPanel)) Toggle();
        if (ShowWindow && !Interstellar.Game.UI.SettingsUi.SuppressGlobalHotkeys
            && Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    public void Toggle()
    {
        if (ShowWindow) Close(); else Open();
    }

    public void OpenCategory(int category)
    {
        if (!ShowWindow) Open();
        Interstellar.Game.UI.VoiceSettingsPanel.SelectCategory(category);
    }

    public void Open()
    {
        try
        {
            HudUi.AnyWindowDragging = false;

            try { VoiceConfig.RefreshDeviceCaches(true); } catch { }

            if (!_isAndroid)
            {
                var opt = Object.FindObjectOfType<OptionsMenuBehaviour>();
                if (opt) { try { opt.Close(); } catch { } }
            }

            VoiceSettingsPanel.Show();
        }
        catch (Exception e)
        {
            InterstellarPlugin.Logger?.LogError("[UI] open: " + e.Message);
            try { VoiceSettingsPanel.Hide(); } catch { }
        }
    }

    public void Close()
    {
        HudUi.AnyWindowDragging = false;
        Interstellar.Game.UI.VoiceSettingsPanel.Hide();
        UiDropdown.Hide();
    }
}
