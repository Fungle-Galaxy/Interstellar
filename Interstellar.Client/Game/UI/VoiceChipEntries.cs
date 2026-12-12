using System;
using HarmonyLib;
using UnityEngine;

namespace Interstellar.Game.UI;

[HarmonyPatch]
public static class VoiceChipEntries
{
    private static OptionsMenuBehaviour? _optionsMenu;
    private static GameSettingMenu? _hostMenu;
    private static readonly CommsChipButton OptionsChip = new();
    private static readonly CommsChipButton HostChip = new();
    private static readonly CommsChipButton MenuChip = new();

    public static bool CursorOverChip => OptionsChip.CursorOver || HostChip.CursorOver || MenuChip.CursorOver;

    public static void TickAll()
    {
        try
        {
            if (_optionsMenu != null && _optionsMenu.gameObject != null
                && _optionsMenu.gameObject.activeInHierarchy && !OptionsChip.Visible)
                OptionsChip.ShowWithPop();
            if (_hostMenu != null && _hostMenu.gameObject != null
                && _hostMenu.gameObject.activeInHierarchy && HostGate() && !HostChip.Visible)
                HostChip.ShowWithPop();
        }
        catch (Exception e) { Warn("chip self-heal", e); }
        try { OptionsChip.Tick(); }
        catch (Exception e) { Warn("options tick", e); }
        try { HostChip.Tick(); }
        catch (Exception e) { Warn("host tick", e); }
        try { MenuChip.Tick(); }
        catch (Exception e) { Warn("main menu tick", e); }
    }

    [HarmonyPatch(typeof(OptionsMenuBehaviour), nameof(OptionsMenuBehaviour.Start))]
    [HarmonyPostfix]
    static void OnOptionsOpen(OptionsMenuBehaviour __instance)
    {
        try
        {
            _optionsMenu = __instance;
            EnsureOptionsChip();
            OptionsChip.ShowWithPop();
        }
        catch (Exception e) { Warn("options build", e); }
    }

    [HarmonyPatch(typeof(OptionsMenuBehaviour), nameof(OptionsMenuBehaviour.Close))]
    [HarmonyPrefix]
    static bool BlockOptionsClose() => !SettingsUi.AnyPanelOpen;

    [HarmonyPatch(typeof(OptionsMenuBehaviour), nameof(OptionsMenuBehaviour.Close))]
    [HarmonyPostfix]
    static void OnOptionsClose(OptionsMenuBehaviour __instance)
    {
        if (__instance != null && __instance.gameObject != null && __instance.gameObject.activeInHierarchy) return;
        OptionsChip.Hide();
    }

    private static void EnsureOptionsChip()
    {
        if (OptionsChip.Built) return;
        float x = 14f;
        try
        {
            float scale = Mathf.Max(0.01f, SettingsUi.Canvas.transform.localScale.x);
            x = Mathf.Max(14f, Screen.safeArea.xMin / scale + 14f);
        }
        catch { }
        OptionsChip.Build("INTERSTELLAR", Localization.Get("vc.chip.voiceSettings"),
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(x, 0f),
            ToggleSettings,
            static () => _optionsMenu != null && _optionsMenu.gameObject != null && _optionsMenu.gameObject.activeInHierarchy,
            static () => true, 1.0f);
    }

    [HarmonyPatch(typeof(GameSettingMenu), nameof(GameSettingMenu.Start))]
    [HarmonyPostfix]
    static void OnHostOpen(GameSettingMenu __instance)
    {
        try
        {
            if (__instance == null) return;
            _hostMenu = __instance;
            EnsureHostChip();
            if (HostGate()) HostChip.ShowWithPop();
        }
        catch (Exception e) { Warn("host build", e); }
    }

    [HarmonyPatch(typeof(GameSettingMenu), nameof(GameSettingMenu.Close))]
    [HarmonyPostfix]
    static void OnHostClose()
    {
        HostChip.Hide();
    }

    private static void EnsureHostChip()
    {
        if (HostChip.Built) return;
        HostChip.Build("INTERSTELLAR", Localization.Get("vc.chip.voiceSettings"),
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -48f),
            ToggleSettings,
            static () => _hostMenu != null && _hostMenu.gameObject != null && _hostMenu.gameObject.activeInHierarchy,
            HostGate);
    }

    [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
    [HarmonyPostfix]
    static void OnMainMenuOpen()
    {
        try
        {
            EnsureMenuChip();
            MenuChip.ShowWithPop();
        }
        catch (Exception e) { Warn("main menu build", e); }
    }

    private static void EnsureMenuChip()
    {
        if (MenuChip.Built) return;
        MenuChip.Build("INTERSTELLAR", Localization.Get("vc.chip.voiceSettings"),
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-40f, -40f),
            ToggleSettings,
            static () => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MainMenu",
            static () => true);
    }

    private static bool HostGate() =>
        AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;

    private static void ToggleSettings()
    {
        try
        {
            var inst = SettingsWindow.Instance;
            if (inst != null) { inst.Toggle(); return; }
            if (VoiceSettingsPanel.IsOpen) VoiceSettingsPanel.Hide(); else VoiceSettingsPanel.Show();
        }
        catch (Exception e) { InterstellarPlugin.Logger?.LogWarning("[UI] chip: " + e.Message); }
    }

    private static void Warn(string what, Exception e)
        => InterstellarPlugin.Logger?.LogWarning($"[UI] {what}: {e.Message}");
}
