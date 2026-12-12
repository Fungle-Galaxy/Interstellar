using HarmonyLib;

namespace Interstellar.Patches;

[HarmonyPatch(typeof(PassiveButtonManager), nameof(PassiveButtonManager.Update))]
public static class InputBlockPatch
{
    public static bool IsAnyVoiceWindowOpen =>
        Interstellar.Game.UI.VoiceSettingsPanel.IsOpen
        || (PlayerVolumeWindow.Instance != null && PlayerVolumeWindow.Instance.ShowWindow);

    static bool Prefix() => !IsAnyVoiceWindowOpen && !VoiceChipEntries.CursorOverChip;
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CanMove), HarmonyLib.MethodType.Getter)]
public static class CanMoveBlockPatch
{
    static void Postfix(ref bool __result)
    {
        if (InputBlockPatch.IsAnyVoiceWindowOpen) __result = false;
    }
}
