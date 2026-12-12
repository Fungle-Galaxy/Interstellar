using UnityEngine;
using Object = UnityEngine.Object;

namespace Interstellar;

internal static class RoomUpdateDriver
{
    private static bool _wasInIntro = false;
    private static bool _wasInEndGame = false;

    private static bool IsLocalServer()
    {
        var addr = AmongUsClient.Instance?.networkAddress;
        return addr is "127.0.0.1" or "localhost";
    }

    internal static void Update()
    {
        bool shouldNotUseVC = AmongUsClient.Instance == null
            || (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Joined
                && AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started)
            || IsLocalServer();

        if (shouldNotUseVC)
        {
            if (VoiceRoom.Current != null)
                VoiceRoom.CloseCurrentRoom();
            _wasInIntro = _wasInEndGame = false;
            ServerState.Reset();
            return;
        }

        if (VoiceRoom.Current == null)
        {
            string region = AmongUsClient.Instance!.networkAddress;
            string roomId = AmongUsClient.Instance.GameId.ToString();
            VoiceRoom.Start(region, roomId);
            HudState.ApplyMicState();
            HudState.ApplySpeakerState();

            if (AmongUsClient.Instance.AmHost)
            {
                VoiceConfig.ApplyLocalHostSettingsToSynced();
                HudState.MarkRoomSettingsDirty();
            }

            VoiceRoom.Current!.ForceUpdateLocalProfile();

            InterstellarPlugin.Logger.LogInfo($"[VC] room {roomId}");
        }

        if (VoiceRoom.Current == null) return;

        bool inIntro = IntroCutscene.Instance != null;
        if (_wasInIntro && !inIntro)
        {
            foreach (var c in VoiceRoom.Current.AllClients)
                c.ResetMapping();
            VoiceRoom.Current.ForceUpdateLocalProfile();
        }
        _wasInIntro = inIntro;

        bool inEndGame = Object.FindObjectOfType<EndGameManager>() != null;
        if (inEndGame && !_wasInEndGame)
        {
            VoiceRoom.Current.Rejoin();
            VoiceRoom.Current.ForceUpdateLocalProfile();
        }
        _wasInEndGame = inEndGame;

        HudState.TrySyncHostRoomSettings();

        try { VoiceRoom.Current.Update(); }
        catch (System.Exception ex)
        { InterstellarPlugin.Logger.LogError("[VC] update: " + ex.Message); }
    }
}
