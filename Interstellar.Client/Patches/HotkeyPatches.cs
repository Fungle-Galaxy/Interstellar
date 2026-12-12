using HarmonyLib;

namespace Interstellar.Patches;

[HarmonyPatch]
public static class HotkeyPatches
{
    [HarmonyPostfix, HarmonyPatch(typeof(KeyboardJoystick), nameof(KeyboardJoystick.Update))]
    static void KeyboardUpdate_Post()
    {
        if (Interstellar.Game.UI.SettingsUi.SuppressGlobalHotkeys) return;
        if (VoiceConfig.ChordDown(VoiceChord.CycleMic))
            HudState.CycleMicPublic();
        if (VoiceConfig.ChordDown(VoiceChord.ToggleSpeaker))
            HudState.ToggleSpeakerPublic();
    }
}
