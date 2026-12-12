using UnityEngine;

namespace Interstellar.Voice;

public class VoicePlayer
{
    private readonly VoiceRoom _room;
    private readonly int _clientId;
    private readonly StereoRouter.Property _imager;
    private readonly VolumeRouter.Property _normalVolume, _ghostVolume, _radioVolume, _clientVolume;
    private readonly LevelMeterRouter.Property _levelMeter;
    private readonly LevelMeterRouter.Property _autoLevelMeter;

    private byte _playerId = byte.MaxValue;
    private string _playerName = "Unknown";
    private PlayerControl? _mappedPlayer;

    public string PlayerName => _playerName;
    public byte PlayerId => _playerId;
    public int ClientId => _clientId;
    public float Volume => _clientVolume.Volume;
    public float Level => _levelMeter.Level;
    public bool IsMapped => _mappedPlayer != null && _mappedPlayer;
    public bool IsAudible => _normalVolume.Volume > 0f || _ghostVolume.Volume > 0f || _radioVolume.Volume > 0f;

    private static bool HasShadowBetween(Vector2 source, Vector2 target)
    {
        return PhysicsHelpers.AnythingBetween(source, target, Constants.ShadowMask, false);
    }

    public VoicePlayer(
        VoiceRoom room,
        AudioRoutingInstance instance,
        StereoRouter imager,
        VolumeRouter normalVolume,
        VolumeRouter ghostVolume,
        VolumeRouter radioVolume,
        VolumeRouter clientVolume,
        LevelMeterRouter levelMeter,
        LevelMeterRouter autoLevelMeter)
    {
        _room = room;
        _clientId = instance.ClientId;
        _imager = imager.GetProperty(instance);
        _normalVolume = normalVolume.GetProperty(instance);
        _ghostVolume = ghostVolume.GetProperty(instance);
        _radioVolume = radioVolume.GetProperty(instance);
        _clientVolume = clientVolume.GetProperty(instance);
        _levelMeter = levelMeter.GetProperty(instance);
        _autoLevelMeter = autoLevelMeter.GetProperty(instance);
        _clientVolume.Volume = 1f;
        MuteAll();
    }

    public void UpdateProfile(byte playerId, string playerName)
    {
        _playerId = playerId;
        _playerName = playerName;
        _mappedPlayer = null;
        MuteAll();
    }

    public void ResetMapping()
    {
        _mappedPlayer = null;
        MuteAll();
    }

    private void CheckMapping()
    {
        if (_mappedPlayer != null && _mappedPlayer && _mappedPlayer.PlayerId == _playerId) return;
        _mappedPlayer = null;
        if (_playerId == byte.MaxValue) return;
        foreach (var p in PlayerControl.AllPlayerControls)
            if (p != null && p.PlayerId == _playerId) { _mappedPlayer = p; break; }
    }

    public void SetVolume(float v)
    {
        if (!float.IsFinite(v)) return;
        if (VoiceConfig.AutoVolume) return;
        _clientVolume.Volume = Math.Clamp(v, 0f, 2f);
    }

    private float _autoVolume = 1f;
    private const float AutoVolumeTargetLevel = 0.08f;
    private const float AutoVolumeMin = 0.20f;
    private const float AutoVolumeMax = 2f;

    private void ApplyAutoVolume()
    {
        if (!VoiceConfig.AutoVolume) return;

        float level = _autoLevelMeter.RmsLevel;
        if (level > 0.004f)
        {
            float desired = Math.Clamp(AutoVolumeTargetLevel / level, AutoVolumeMin, AutoVolumeMax);
            float k = desired > _autoVolume ? 0.02f : 0.01f;
            _autoVolume += (desired - _autoVolume) * k;
        }
        _clientVolume.Volume = _autoVolume;
    }

    private void MuteAll()
    {
        _normalVolume.Volume = 0f;
        _ghostVolume.Volume = 0f;
        _radioVolume.Volume = 0f;
    }

    public void UpdateLobby()
    {
        ApplyAutoVolume();
        CheckMapping();
        _imager.Pan = 0f;
        _normalVolume.Volume = 1f;
        _ghostVolume.Volume = 0f;
        _radioVolume.Volume = 0f;
    }

    public void UpdateMeeting()
    {
        ApplyAutoVolume();
        CheckMapping();
        if (!IsMapped) { MuteAll(); return; }

        var s = VoiceConfig.SyncedRoomSettings;
        bool localDead = PlayerControl.LocalPlayer && PlayerControl.LocalPlayer.Data?.IsDead == true;
        bool targetDead = _mappedPlayer!.Data?.IsDead == true;
        bool localImp = PlayerControl.LocalPlayer && PlayerControl.LocalPlayer.Data?.Role?.IsImpostor == true;
        bool targetImp = _mappedPlayer.Data?.Role?.IsImpostor == true;

        _imager.Pan = 0f;

        if (s.OnlyGhostsCanTalk && !localDead) { MuteAll(); return; }

        if (localDead)
        {
            _normalVolume.Volume = targetDead ? 0f : 1f;
            _ghostVolume.Volume = targetDead ? 1f : 0f;
            _radioVolume.Volume = 0f;
            return;
        }

        bool spkInRadio = _room.IsClientImpostorRadio(_clientId);
        if (s.ImpostorPrivateRadio && targetImp && !targetDead && !localImp && spkInRadio)
        {
            MuteAll();
            return;
        }

        if (s.ImpostorPrivateRadio && localImp && targetImp && !targetDead)
        {
            _normalVolume.Volume = spkInRadio ? 0f : 1f;
            _ghostVolume.Volume = 0f;
            _radioVolume.Volume = spkInRadio ? 1f : 0f;
            return;
        }

        if (HudState.IsImpostorRadioOnly && localImp)
        {
            if (targetImp && !targetDead)
            {
                _normalVolume.Volume = 0f;
                _ghostVolume.Volume = 0f;
                _radioVolume.Volume = 1f;
            }
            else if (!targetDead)
            {
                _normalVolume.Volume = 1f;
                _ghostVolume.Volume = 0f;
                _radioVolume.Volume = 0f;
            }
            else
            {
                MuteAll();
            }
            return;
        }

        _normalVolume.Volume = targetDead ? 0f : 1f;
        _ghostVolume.Volume = 0f;
        _radioVolume.Volume = 0f;
    }

    private float _wallCoeff = 1f;

    private static float CalcWallCoeff(Vector2 listener, Vector2 speaker, ref float coeff, RoomSettings s)
    {
        if (!s.WallsBlockSound) { coeff = 1f; return 1f; }

        bool hasWall = HasShadowBetween(listener, speaker);
        coeff = coeff + ((hasWall ? 0f : 1f) - coeff) * Math.Clamp(Time.deltaTime * 4f, 0f, 1f);
        return coeff;
    }

    internal void UpdateTaskPhase(
        Vector2? listenerPos,
        IEnumerable<VoiceRoom.SpeakerCache> speakers,
        IEnumerable<IVoiceComponent> virtualMics,
        bool localInVent,
        bool commsSabActive)
    {
        ApplyAutoVolume();
        CheckMapping();
        if (!IsMapped || !listenerPos.HasValue) { MuteAll(); return; }

        var s = VoiceConfig.SyncedRoomSettings;
        var targetPos = (Vector2)_mappedPlayer!.transform.position;
        bool localDead = PlayerControl.LocalPlayer && PlayerControl.LocalPlayer.Data?.IsDead == true;
        bool targetDead = _mappedPlayer.Data?.IsDead == true;
        bool localImp = PlayerControl.LocalPlayer && PlayerControl.LocalPlayer.Data?.Role?.IsImpostor == true;
        bool targetImp = _mappedPlayer.Data?.Role?.IsImpostor == true;
        bool targetInVent = _mappedPlayer.inVent;

        if (s.OnlyMeetingOrLobby) { MuteAll(); return; }
        if (s.OnlyGhostsCanTalk && !localDead) { MuteAll(); return; }
        if (commsSabActive && s.CommsSabDisables && !localImp && !localDead) { MuteAll(); return; }

        float dist = Vector2.Distance(targetPos, listenerPos.Value);
        float maxDist = s.MaxChatDistance;
        if (s.OnlyHearInSight && !localImp && ShipStatus.Instance != null && PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null)
            maxDist = Mathf.Max(ShipStatus.Instance.CalculateLightRadius(PlayerControl.LocalPlayer.Data) + 0.5f, 1f);
        float volume = VoiceRoom.GetVolume(dist, maxDist);
        float pan = VoiceRoom.GetPan(listenerPos.Value.x, targetPos.x);

        if (localDead)
        {
            if (targetDead)
            {
                _normalVolume.Volume = 0f;
                _ghostVolume.Volume = 1f;
                _radioVolume.Volume = 0f;
                _imager.Pan = 0f;
            }
            else
            {
                _normalVolume.Volume = volume * CalcWallCoeff(listenerPos.Value, targetPos, ref _wallCoeff, s);
                _ghostVolume.Volume = 0f;
                _radioVolume.Volume = 0f;
                _imager.Pan = pan;
            }
            return;
        }

        bool spkInRadio = _room.IsClientImpostorRadio(_clientId);
        if (s.ImpostorPrivateRadio && targetImp && !targetDead && !localImp && spkInRadio)
        {
            MuteAll();
            return;
        }

        if (s.ImpostorPrivateRadio && localImp && targetImp && !targetDead && spkInRadio)
        {
            _normalVolume.Volume = 0f;
            _ghostVolume.Volume = 0f;
            _radioVolume.Volume = 1f;
            _imager.Pan = 0f;
            return;
        }

        if (HudState.IsImpostorRadioOnly && localImp)
        {
            if (targetImp && !targetDead)
            {
                _normalVolume.Volume = 0f;
                _ghostVolume.Volume = 0f;
                _radioVolume.Volume = 1f;
            }
            else if (!targetDead)
            {
                _normalVolume.Volume = volume * CalcWallCoeff(listenerPos.Value, targetPos, ref _wallCoeff, s);
                _ghostVolume.Volume = 0f;
                _radioVolume.Volume = 0f;
            }
            else
            {
                MuteAll();
            }
            _imager.Pan = 0f;
            return;
        }

        if (localImp && targetDead && s.ImpostorHearGhosts)
        {
            _normalVolume.Volume = 0f;
            _ghostVolume.Volume = volume;
            _radioVolume.Volume = 0f;
            _imager.Pan = pan;
            return;
        }

        if (targetDead) { MuteAll(); return; }

        if (targetInVent)
        {
            if (!s.HearVentPlayers) { MuteAll(); return; }
            if (s.VentPrivateChat && !localInVent) { MuteAll(); return; }
        }
        else if (localInVent)
        {
            if (!s.HearInVent) { MuteAll(); return; }
            if (s.VentPrivateChat) { MuteAll(); return; }
        }

        _imager.Pan = pan;
        _normalVolume.Volume = volume * CalcWallCoeff(listenerPos.Value, targetPos, ref _wallCoeff, s);
        _ghostVolume.Volume = 0f;
        _radioVolume.Volume = 0f;
    }
}
