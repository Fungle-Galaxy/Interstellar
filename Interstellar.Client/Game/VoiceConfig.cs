using BepInEx.Configuration;
using System.Collections.Generic;
using UnityEngine;

namespace Interstellar.Game;

[System.Flags]
public enum VoiceChordMods
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
    Cmd = 8,
}

public enum VoiceChord
{
    SettingsPanel,
    PlayerVolume,
    CycleMic,
    ToggleSpeaker,
}

public static class VoiceConfig
{
    public static RoomSettings SyncedRoomSettings { get; } = new();

    public static Action<RoomSettings>? OnSyncedSettingsChanged;

    public const string DefaultServerUrl = "https://interstellar.fungle.top";

    public static string GetActiveServerURL()
    {
        var configured = _serverUrl?.Value?.Trim();
        if (string.IsNullOrWhiteSpace(configured)) return DefaultServerUrl;
        if (!configured.Contains("://", StringComparison.Ordinal))
            configured = "https://" + configured;
        if (configured.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            configured = "https://" + configured[6..];
        else if (configured.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
            configured = "http://" + configured[5..];
        return configured.TrimEnd('/');
    }

    public static bool IsBeijingServer => GetActiveServerURL().Contains("bcl.server.amongusclub.cn");

    public static string GetServerLocationName(string? url)
    {
        if (string.IsNullOrEmpty(url)) return "Unknown";
        if (url.Contains("interstellar.fungle.top")) return "Interstellar";
        if (url.Contains("bcl-na.server.amongusclub.cn")) return "NA (US)";
        if (url.Contains("bcl.server.amongusclub.cn")) return "Beijing";
        if (url.Contains("bettercrewl.ink")) return "Official";
        return url.Length > 25 ? url[..25] + "..." : url;
    }

    public static string P2PStunServers => _p2pStun?.Value ?? DefaultStunServers;

    public static bool NatFix
    {
        get => _natFix?.Value ?? false;
        set { if (_natFix != null) _natFix.Value = value; }
    }

    public static string TurnRegion
    {
        get => _turnRegion?.Value ?? "";
        set { if (_turnRegion != null) _turnRegion.Value = value; }
    }

    public static string TurnOverrideUrl => _turnOverrideUrl?.Value ?? "";
    public static string TurnOverrideUsername => _turnOverrideUser?.Value ?? "";
    public static string TurnOverrideCredential => _turnOverridePass?.Value ?? "";

    private const string DefaultStunServers =
        "stun:stun.l.google.com:19302," +
        "stun:stun1.l.google.com:19302," +
        "stun:stun2.l.google.com:19302," +
        "stun:stun.cloudflare.com:3478," +
        "stun:global.stun.twilio.com:3478," +
        "stun:stun.qq.com:3478," +
        "stun:stun.miwifi.com:3478," +
        "stun:stun.synology.com:3478," +
        "stun:stun.voipgate.com:3478," +
        "stun:stun.sipgate.net:3478," +
        "stun:stun.ekiga.net:3478," +
        "stun:stun.counterpath.com:3478," +
        "stun:stun.ideasip.com:3478," +
        "stun:stun.sonetel.net:3478";

    public static string MicrophoneDevice => _mic?.Value ?? "";
    public static string SpeakerDevice => _speaker?.Value ?? "";

    public static float MasterVolume
    {
        get { float v = _masterVol?.Value ?? 1f; return float.IsFinite(v) ? Math.Clamp(v, 0.1f, 3f) : 1f; }
        set { if (_masterVol != null && float.IsFinite(value)) _masterVol.Value = value; }
    }
    public static float MicVolume
    {
        get { float v = _micVol?.Value ?? 1f; return float.IsFinite(v) ? Math.Clamp(v, 0.1f, 3f) : 1f; }
        set { if (_micVol != null && float.IsFinite(value)) _micVol.Value = value; }
    }

    public static float HotkeyButtonScale
    {
        get { float v = _hotkeyBtnScale?.Value ?? 1f; return float.IsFinite(v) ? Math.Clamp(v, 0.5f, 2f) : 1f; }
        set { if (_hotkeyBtnScale != null && float.IsFinite(value)) _hotkeyBtnScale.Value = value; }
    }

    public static float HotkeyButtonOffset
    {
        get { float v = _hotkeyBtnOffset?.Value ?? 335f; return float.IsFinite(v) ? Math.Clamp(v, 0f, 670f) : 335f; }
        set { if (_hotkeyBtnOffset != null && float.IsFinite(value)) _hotkeyBtnOffset.Value = value; }
    }

    public static int SpeakDisplayPos
    {
        get { int v = _speakDisplayPos?.Value ?? 0; return v < 0 || v > 4 ? 0 : v; }
        set { if (_speakDisplayPos != null) _speakDisplayPos.Value = Mathf.Clamp(value, 0, 4); }
    }

    private const int DefaultSpeakerBufferMs = 120;

    public static int SpeakerBufferMs
    {
        get
        {
            int value = _speakerBufferMs?.Value ?? DefaultSpeakerBufferMs;
            return value < 40 || value > 400 ? DefaultSpeakerBufferMs : value;
        }
        set { if (_speakerBufferMs != null) _speakerBufferMs.Value = Mathf.Clamp(value, 40, 400); }
    }

    public static bool NoiseSuppression
    {
        get => _noiseSuppression?.Value ?? true;
        set { if (_noiseSuppression != null) _noiseSuppression.Value = value; }
    }
    public static bool EchoCancellation
    {
        get => _echoCancellation?.Value ?? true;
        set { if (_echoCancellation != null) _echoCancellation.Value = value; }
    }

    public static bool VADEnabled
    {
        get => _vadEnabled?.Value ?? true;
        set { if (_vadEnabled != null) _vadEnabled.Value = value; }
    }

    public static bool AndroidDeviceAudio
    {
        get => _androidDeviceAudio?.Value ?? true;
        set { if (_androidDeviceAudio != null) _androidDeviceAudio.Value = value; }
    }

    public static bool AndroidDeviceAgc
    {
        get => _androidDeviceAgc?.Value ?? true;
        set { if (_androidDeviceAgc != null) _androidDeviceAgc.Value = value; }
    }

    public static bool AndroidFilterPlayback
    {
        get => _androidFilterPlayback?.Value ?? false;
        set { if (_androidFilterPlayback != null) _androidFilterPlayback.Value = value; }
    }

    public static float HostMaxChatDistance
    {
        get => Math.Clamp(_hostMaxDist?.Value ?? 6f, 1.5f, 20f);
        set { if (_hostMaxDist != null) _hostMaxDist.Value = value; }
    }
    public static bool HostWallsBlockSound
    {
        get => _hostWallsBlock?.Value ?? true;
        set { if (_hostWallsBlock != null) _hostWallsBlock.Value = value; }
    }
    public static bool HostOnlyHearInSight
    {
        get => _hostOnlyHearInSight?.Value ?? false;
        set { if (_hostOnlyHearInSight != null) _hostOnlyHearInSight.Value = value; }
    }
    public static bool HostImpostorHearGhosts
    {
        get => _hostImpGhost?.Value ?? false;
        set { if (_hostImpGhost != null) _hostImpGhost.Value = value; }
    }
    public static bool HostOnlyGhostsCanTalk
    {
        get => _hostOnlyGhost?.Value ?? false;
        set { if (_hostOnlyGhost != null) _hostOnlyGhost.Value = value; }
    }
    public static bool HostHearInVent
    {
        get => _hostHearVent?.Value ?? true;
        set { if (_hostHearVent != null) _hostHearVent.Value = value; }
    }
    public static bool HostHearVentPlayers
    {
        get => _hostHearVentPlayers?.Value ?? true;
        set { if (_hostHearVentPlayers != null) _hostHearVentPlayers.Value = value; }
    }
    public static bool HostVentPrivateChat
    {
        get => _hostVentChat?.Value ?? false;
        set { if (_hostVentChat != null) _hostVentChat.Value = value; }
    }
    public static bool HostCommsSabDisables
    {
        get => _hostCommSab?.Value ?? true;
        set { if (_hostCommSab != null) _hostCommSab.Value = value; }
    }
    public static bool HostCameraCanHear
    {
        get => _hostCamera?.Value ?? true;
        set { if (_hostCamera != null) _hostCamera.Value = value; }
    }
    public static bool HostImpostorPrivateRadio
    {
        get => _hostImpRadio?.Value ?? false;
        set { if (_hostImpRadio != null) _hostImpRadio.Value = value; }
    }
    public static bool HostOnlyMeetingOrLobby
    {
        get => _hostMeetingOnly?.Value ?? false;
        set { if (_hostMeetingOnly != null) _hostMeetingOnly.Value = value; }
    }

    public static readonly Dictionary<string, float> PlayerVolumes = new();
    private static readonly object PlayerStateLock = new();
    private static bool _volumesDirty;

    public static float GetPlayerVolume(string playerName)
    {
        if (string.IsNullOrEmpty(playerName)) return 1f;
        lock (PlayerStateLock)
            return PlayerVolumes.TryGetValue(playerName, out var v) ? v : 1f;
    }

    public static void SetPlayerVolume(string playerName, float volume)
    {
        if (string.IsNullOrEmpty(playerName)) return;
        if (!float.IsFinite(volume)) volume = 1f;
        lock (PlayerStateLock)
        {
            PlayerVolumes[playerName] = Math.Clamp(volume, 0f, 2f);
            _volumesDirty = true;
        }
    }

    public static void FlushPending()
    {
        bool vol;
        lock (PlayerStateLock)
        {
            vol = _volumesDirty;
            _volumesDirty = false;
        }
        if (vol) SavePlayerVolumes();
    }

    private static void SavePlayerVolumes()
    {
        if (_savedPlayerVolumes == null) return;
        var sb = new System.Text.StringBuilder();
        lock (PlayerStateLock)
        {
            foreach (var kv in PlayerVolumes)
            {
                if (Math.Abs(kv.Value - 1f) < 0.005f) continue;
                if (string.IsNullOrEmpty(kv.Key)) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(kv.Key.Replace(';', '_').Replace('=', '_'));
                sb.Append('=');
                sb.Append(kv.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        _savedPlayerVolumes.Value = sb.ToString();
    }

    private static void LoadPlayerVolumes()
    {
        lock (PlayerStateLock)
        {
            PlayerVolumes.Clear();
            var raw = _savedPlayerVolumes?.Value ?? "";
            if (string.IsNullOrEmpty(raw)) return;
            foreach (var part in raw.Split(';'))
            {
                if (string.IsNullOrEmpty(part)) continue;
                int idx = part.LastIndexOf('=');
                if (idx <= 0 || idx == part.Length - 1) continue;
                var name = part[..idx];
                var valStr = part[(idx + 1)..];
                if (float.TryParse(valStr, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var v)
                    && float.IsFinite(v))
                    PlayerVolumes[name] = Math.Clamp(v, 0f, 2f);
            }
        }
    }

    public static bool AutoVolume
    {
        get => _autoVolumeEnabled?.Value ?? false;
        set { if (_autoVolumeEnabled != null) _autoVolumeEnabled.Value = value; }
    }

    private static readonly HashSet<string> PlayerAutoVolume = new();

    private static void LoadPlayerAutoVolume()
    {
        lock (PlayerStateLock)
        {
            PlayerAutoVolume.Clear();
            var raw = _savedPlayerAutoVolume?.Value ?? "";
            if (string.IsNullOrEmpty(raw)) return;
            foreach (var part in raw.Split(';'))
                if (!string.IsNullOrEmpty(part)) PlayerAutoVolume.Add(part);
        }
    }

    public static KeyCode SettingsKey
    {
        get => ReadKey(_settingsKey, KeyCode.F11);
        set => WriteKey(_settingsKey, value);
    }
    public static KeyCode PlayerVolumeKey
    {
        get => ReadKey(_playerVolumeKey, KeyCode.F3);
        set => WriteKey(_playerVolumeKey, value);
    }
    public static KeyCode CycleMicKey
    {
        get => ReadKey(_cycleMicKey, KeyCode.M);
        set => WriteKey(_cycleMicKey, value);
    }
    public static KeyCode ToggleSpeakerKey
    {
        get => ReadKey(_toggleSpeakerKey, KeyCode.N);
        set => WriteKey(_toggleSpeakerKey, value);
    }

    public static bool ChordDown(VoiceChord which)
    {
        int i = (int)which;
        if ((uint)i >= (uint)_chordKey.Length) return false;

        string? raw = EntryFor(which)?.Value;
        if (!_chordKnown[i] || !string.Equals(_chordRaw[i], raw, StringComparison.Ordinal))
        {
            ParseChord(raw, FallbackFor(which), out var k, out var m);
            _chordRaw[i] = raw;
            _chordKey[i] = k;
            _chordMods[i] = m;
            _chordKnown[i] = true;
        }

        if (_chordKey[i] == KeyCode.None) return false;
        return ModsHeld(_chordMods[i]) && UnityEngine.Input.GetKeyDown(_chordKey[i]);
    }

    public static string GetChord(VoiceChord which)
    {
        var raw = EntryFor(which)?.Value;
        return string.IsNullOrWhiteSpace(raw) ? FallbackFor(which).ToString() : raw;
    }

    public static void SetChord(VoiceChord which, string chord)
    {
        var e = EntryFor(which);
        if (e == null) return;
        e.Value = string.IsNullOrWhiteSpace(chord) ? KeyCode.None.ToString() : chord.Trim();
    }

    public static void ClearChord(VoiceChord which) => SetChord(which, KeyCode.None.ToString());

    private static ConfigEntry<string>? EntryFor(VoiceChord which) => which switch
    {
        VoiceChord.SettingsPanel => _settingsKey,
        VoiceChord.PlayerVolume => _playerVolumeKey,
        VoiceChord.CycleMic => _cycleMicKey,
        VoiceChord.ToggleSpeaker => _toggleSpeakerKey,
        _ => null,
    };

    private static KeyCode FallbackFor(VoiceChord which) => which switch
    {
        VoiceChord.SettingsPanel => KeyCode.F11,
        VoiceChord.PlayerVolume => KeyCode.F3,
        VoiceChord.CycleMic => KeyCode.M,
        VoiceChord.ToggleSpeaker => KeyCode.N,
        _ => KeyCode.None,
    };

    private static void ParseChord(string? raw, KeyCode fallback, out KeyCode key, out VoiceChordMods mods)
    {
        key = fallback;
        mods = VoiceChordMods.None;
        if (string.IsNullOrWhiteSpace(raw)) return;

        KeyCode lastPlain = KeyCode.None, lastAny = KeyCode.None;
        bool sawPlain = false, sawAny = false;
        var seen = VoiceChordMods.None;

        foreach (var part in raw.Split('+'))
        {
            var tok = part.Trim();
            if (tok.Length == 0) continue;
            if (!Enum.TryParse(tok, true, out KeyCode kc)) continue;
            lastAny = kc;
            sawAny = true;
            var m = ModOf(kc);
            if (m == VoiceChordMods.None) { lastPlain = kc; sawPlain = true; }
            else seen |= m;
        }

        mods = seen;
        if (sawPlain) { key = lastPlain; mods &= ~ModOf(lastPlain); }
        else if (sawAny) { key = lastAny; mods &= ~ModOf(lastAny); }
    }

    public static VoiceChordMods ModOf(KeyCode k)
    {
        if (k == KeyCode.LeftControl || k == KeyCode.RightControl) return VoiceChordMods.Ctrl;
        if (k == KeyCode.LeftShift || k == KeyCode.RightShift) return VoiceChordMods.Shift;
        if (k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr) return VoiceChordMods.Alt;
        if (k == KeyCode.LeftCommand || k == KeyCode.RightCommand
            || k == KeyCode.LeftWindows || k == KeyCode.RightWindows) return VoiceChordMods.Cmd;
        return VoiceChordMods.None;
    }

    public static VoiceChordMods HeldMods()
    {
        var mods = VoiceChordMods.None;
        if (UnityEngine.Input.GetKey(KeyCode.LeftControl) || UnityEngine.Input.GetKey(KeyCode.RightControl))
            mods |= VoiceChordMods.Ctrl;
        if (UnityEngine.Input.GetKey(KeyCode.LeftShift) || UnityEngine.Input.GetKey(KeyCode.RightShift))
            mods |= VoiceChordMods.Shift;
        if (UnityEngine.Input.GetKey(KeyCode.LeftAlt) || UnityEngine.Input.GetKey(KeyCode.RightAlt)
            || UnityEngine.Input.GetKey(KeyCode.AltGr))
            mods |= VoiceChordMods.Alt;
        if (UnityEngine.Input.GetKey(KeyCode.LeftCommand) || UnityEngine.Input.GetKey(KeyCode.RightCommand)
            || UnityEngine.Input.GetKey(KeyCode.LeftWindows) || UnityEngine.Input.GetKey(KeyCode.RightWindows))
            mods |= VoiceChordMods.Cmd;
        return mods;
    }

    private static bool ModsHeld(VoiceChordMods mods)
    {
        if (mods == VoiceChordMods.None) return true;
        if ((mods & VoiceChordMods.Ctrl) != 0
            && !(UnityEngine.Input.GetKey(KeyCode.LeftControl) || UnityEngine.Input.GetKey(KeyCode.RightControl)))
            return false;
        if ((mods & VoiceChordMods.Shift) != 0
            && !(UnityEngine.Input.GetKey(KeyCode.LeftShift) || UnityEngine.Input.GetKey(KeyCode.RightShift)))
            return false;
        if ((mods & VoiceChordMods.Alt) != 0
            && !(UnityEngine.Input.GetKey(KeyCode.LeftAlt) || UnityEngine.Input.GetKey(KeyCode.RightAlt)
                 || UnityEngine.Input.GetKey(KeyCode.AltGr)))
            return false;
        if ((mods & VoiceChordMods.Cmd) != 0
            && !(UnityEngine.Input.GetKey(KeyCode.LeftCommand) || UnityEngine.Input.GetKey(KeyCode.RightCommand)
                 || UnityEngine.Input.GetKey(KeyCode.LeftWindows) || UnityEngine.Input.GetKey(KeyCode.RightWindows)))
            return false;
        return true;
    }

    private static KeyCode ReadKey(ConfigEntry<string>? entry, KeyCode fallback)
    {
        ParseChord(entry?.Value, fallback, out var key, out _);
        return key;
    }

    private static void WriteKey(ConfigEntry<string>? entry, KeyCode key)
    {
        if (entry != null) entry.Value = key.ToString();
    }

    private static readonly string?[] _chordRaw = new string?[4];
    private static readonly KeyCode[] _chordKey = new KeyCode[4];
    private static readonly VoiceChordMods[] _chordMods = new VoiceChordMods[4];
    private static readonly bool[] _chordKnown = new bool[4];

    public static List<string> MicrophoneDevices { get; } = new();
    public static List<string> SpeakerDevices { get; } = new();
    public static bool DeviceSelectionSupported =>
        Application.platform != RuntimePlatform.Android;

    private static ConfigEntry<string>? _mic, _speaker;
    private static ConfigEntry<float>? _masterVol, _micVol;
    private static ConfigEntry<float>? _hotkeyBtnScale;
    private static ConfigEntry<float>? _hotkeyBtnOffset;
    private static ConfigEntry<int>? _speakDisplayPos;
    private static ConfigEntry<int>? _speakerBufferMs;
    private static ConfigEntry<bool>? _speakerBufferMigrated;
    private static ConfigEntry<bool>? _noiseSuppression, _echoCancellation;
    private static ConfigEntry<bool>? _vadEnabled;
    private static ConfigEntry<bool>? _androidDeviceAudio, _androidDeviceAgc, _androidFilterPlayback, _androidFilterMigrated;
    private static ConfigEntry<bool>? _autoVolumeEnabled;
    private static ConfigEntry<float>? _hostMaxDist;
    private static ConfigEntry<bool>? _hostWallsBlock, _hostOnlyHearInSight, _hostImpGhost;
    private static ConfigEntry<bool>? _hostOnlyGhost, _hostHearVent, _hostHearVentPlayers, _hostVentChat;
    private static ConfigEntry<bool>? _hostCommSab, _hostCamera, _hostImpRadio, _hostMeetingOnly;
    private static ConfigEntry<string>? _savedPlayerVolumes;
    private static ConfigEntry<string>? _savedPlayerAutoVolume;
    private static ConfigEntry<string>? _p2pStun;
    private static ConfigEntry<bool>? _natFix;
    private static ConfigEntry<string>? _turnRegion;
    private static ConfigEntry<string>? _turnOverrideUrl;
    private static ConfigEntry<string>? _turnOverrideUser;
    private static ConfigEntry<string>? _turnOverridePass;
    private static ConfigEntry<string>? _settingsKey, _playerVolumeKey;
    private static ConfigEntry<string>? _serverUrl;
    private static ConfigEntry<bool>? _settingsKeyMigrated;
    private static ConfigEntry<string>? _cycleMicKey, _toggleSpeakerKey;

    private static bool _devicesCached;

    public static void RefreshDeviceCaches(bool force = false)
    {
        if (!DeviceSelectionSupported) return;
        if (_devicesCached && !force) return;

        MicrophoneDevices.Clear();
        MicrophoneDevices.Add("");
        try
        {
            for (int i = 0; i < NAudio.Wave.WaveInEvent.DeviceCount; i++)
            {
                var c = NAudio.Wave.WaveInEvent.GetCapabilities(i);
                if (!string.IsNullOrWhiteSpace(c.ProductName))
                    MicrophoneDevices.Add(c.ProductName);
            }
        }
        catch { }

        SpeakerDevices.Clear();
        SpeakerDevices.Add("");
        try
        {
            using var e = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            foreach (var d in e.EnumerateAudioEndPoints(
                NAudio.CoreAudioApi.DataFlow.Render,
                NAudio.CoreAudioApi.DeviceState.Active))
                if (!string.IsNullOrWhiteSpace(d.FriendlyName))
                    SpeakerDevices.Add(d.FriendlyName);
        }
        catch { }

        _devicesCached = true;
    }

    public static void Init(ConfigFile cfg)
    {
        _serverUrl = cfg.Bind("VoiceChat", "ServerUrl", "",
            "Control-plane server URL (http/https). Empty = built-in default " +
            "https://interstellar.fungle.top. Set this to override it for a " +
            "private deployment, e.g. https://voice.example.com");

        _mic = cfg.Bind("VoiceChat", "MicrophoneDevice", "", "Microphone device name.");
        _speaker = cfg.Bind("VoiceChat", "SpeakerDevice", "", "Speaker device name.");
        _masterVol = cfg.Bind("VoiceChat", "MasterVolume", 1f,
            new ConfigDescription("Master output volume", new AcceptableValueRange<float>(0.1f, 3f)));
        _micVol = cfg.Bind("VoiceChat", "MicVolume", 1f,
            new ConfigDescription("Mic input volume", new AcceptableValueRange<float>(0.1f, 3f)));

        _hotkeyBtnScale = cfg.Bind("VoiceChat", "HotkeyButtonScale", 1f,
            new ConfigDescription("Bottom-left mic/speaker button size multiplier",
                new AcceptableValueRange<float>(0.5f, 2f)));
        _hotkeyBtnOffset = cfg.Bind("VoiceChat", "HotkeyButtonOffset", 335f,
            new ConfigDescription("How far the mic/speaker button plate rides above " +
                "the bottom-left corner, in px (335 = centred vertically on 1080).",
                new AcceptableValueRange<float>(0f, 670f)));
        _speakDisplayPos = cfg.Bind("VoiceChat", "SpeakDisplayPos", 0,
            new ConfigDescription("Where speaking players are highlighted: 0 = mic " +
                "icon next to the name, 1 = Left strip, 2 = Right strip, " +
                "3 = Top strip, 4 = Bottom strip (Perfect-Comms style).",
                new AcceptableValueRange<int>(0, 4)));
        _speakerBufferMs = cfg.Bind("VoiceChat", "SpeakerBufferMs", DefaultSpeakerBufferMs,
            new ConfigDescription("Speaker playout cushion in ms — playback waits " +
                "for this much audio before starting. Higher survives worse " +
                "networks but adds delay.",
                new AcceptableValueRange<int>(40, 400)));
        _speakerBufferMigrated = cfg.Bind("VoiceChat", "SpeakerBufferMigrated", false,
            "Internal: Android speaker buffer default migrated to 120 ms.");
        if (Application.platform == RuntimePlatform.Android && !_speakerBufferMigrated.Value)
        {
            if (_speakerBufferMs.Value < DefaultSpeakerBufferMs)
                _speakerBufferMs.Value = DefaultSpeakerBufferMs;
            _speakerBufferMigrated.Value = true;
        }

        _noiseSuppression = cfg.Bind("VoiceChat", "NoiseSuppression", true);
        _echoCancellation = cfg.Bind("VoiceChat", "EchoCancellation", true);
        _vadEnabled = cfg.Bind("VoiceChat", "VADEnabled", true);

        _androidDeviceAudio = cfg.Bind("VoiceChat", "AndroidDeviceAudio", true,
            "Android only: use AudioRecord(VOICE_COMMUNICATION) with the device's " +
            "own echo canceller / noise suppressor / AGC when available. Falls back " +
            "to Starlight automatically. Set false if the mic is silent on your phone.");
        _androidDeviceAgc = cfg.Bind("VoiceChat", "AndroidDeviceAgc", true,
            "Android only: use the device's automatic gain control. Disable it if " +
            "quiet and loud syllables pump; software RMS AGC will take over.");
        _androidFilterPlayback = cfg.Bind("VoiceChat", "AndroidFilterPlayback", false,
            "Android only: play voice through Unity's OnAudioFilterRead audio thread. " +
            "If it produces no audio it falls back automatically; disable it to force " +
            "the old AudioClip callback playback.");
        _androidFilterMigrated = cfg.Bind("VoiceChat", "AndroidFilterMigrated", false,
            "Internal: Android audio filter default migrated to the AudioClip path.");
        if (Application.platform == RuntimePlatform.Android && !_androidFilterMigrated.Value)
        {
            _androidFilterPlayback.Value = false;
            _androidFilterMigrated.Value = true;
        }

        _hostMaxDist = cfg.Bind("VoiceChat.Room", "MaxChatDistance", 6f,
            new ConfigDescription("Max hearing distance", new AcceptableValueRange<float>(1.5f, 20f)));
        _hostWallsBlock = cfg.Bind("VoiceChat.Room", "WallsBlockSound", true);
        _hostOnlyHearInSight = cfg.Bind("VoiceChat.Room", "OnlyHearInSight", false);
        _hostImpGhost = cfg.Bind("VoiceChat.Room", "ImpostorHearGhosts", false);
        _hostOnlyGhost = cfg.Bind("VoiceChat.Room", "OnlyGhostsCanTalk", false);
        _hostHearVent = cfg.Bind("VoiceChat.Room", "HearInVent", true);
        _hostHearVentPlayers = cfg.Bind("VoiceChat.Room", "HearVentPlayers", true);
        _hostVentChat = cfg.Bind("VoiceChat.Room", "VentPrivateChat", false);
        _hostCommSab = cfg.Bind("VoiceChat.Room", "CommsSabDisables", true);
        _hostCamera = cfg.Bind("VoiceChat.Room", "CameraCanHear", true);
        _hostImpRadio = cfg.Bind("VoiceChat.Room", "ImpostorPrivateRadio", false);
        _hostMeetingOnly = cfg.Bind("VoiceChat.Room", "OnlyMeetingOrLobby", false);

        _savedPlayerAutoVolume = cfg.Bind("VoiceChat", "PlayerAutoVolume", "",
            "Legacy: player names that had auto-volume before it became a single global switch.");
        LoadPlayerAutoVolume();
        bool legacyAuto;
        lock (PlayerStateLock) legacyAuto = PlayerAutoVolume.Count > 0;
        bool defaultAuto = legacyAuto || Application.platform == RuntimePlatform.Android;
        _autoVolumeEnabled = cfg.Bind("VoiceChat", "AutoVolume", defaultAuto,
            "Auto-adjust every player's volume toward the target speech level.");
        _savedPlayerVolumes = cfg.Bind("VoiceChat", "PlayerVolumes", "",
            "Per-player volume overrides (0%-200%), remembered by player name. Internal serialized format.");
        LoadPlayerVolumes();

        _p2pStun = cfg.Bind("VoiceChat.P2P", "StunServers", DefaultStunServers,
            "Fallback STUN servers for hole punching (stun:host:port) — used only when the " +
            "server's clientPeerConfig sends none. Append your own here.");

        _natFix = cfg.Bind("VoiceChat.P2P", "NatFix", false,
            "NAT fix (BCL natFix): skip hole punching and relay every voice through TURN " +
            "from the start. Off by default — the automatic TURN fallback rescues failed " +
            "punches without pinning every conversation to a relay. The server's " +
            "forceRelayOnly forces this on for all players regardless of this setting.");
        _turnRegion = cfg.Bind("VoiceChat.P2P", "TurnRegion", "",
            "TURN region (empty = the settings stepper's Auto option: lowest latency). " +
            "Matched against the region tags in the server's config.");
        _turnOverrideUrl = cfg.Bind("VoiceChat.P2P", "TurnServerUrl", "",
            "Optional local TURN override (turn:host:port). Leave empty — the normal case — " +
            "to use the server-provided list; a non-empty value pins TURN to this server and " +
            "ignores region/latency. Credentials for server TURNs never live in this file.");
        _turnOverrideUser = cfg.Bind("VoiceChat.P2P", "TurnUsername", "",
            "Username for TurnServerUrl (empty unless you pinned your own TURN).");
        _turnOverridePass = cfg.Bind("VoiceChat.P2P", "TurnCredential", "",
            "Password for TurnServerUrl (empty unless you pinned your own TURN).");

        _settingsKey = cfg.Bind("VoiceChat.Keybinds", "SettingsPanel", KeyCode.F11.ToString(),
            "Key that opens the voice settings panel (and closes it again).");
        _playerVolumeKey = cfg.Bind("VoiceChat.Keybinds", "PlayerVolume", KeyCode.F3.ToString(),
            "Key that jumps to the per-player volume list inside the settings panel.");
        _cycleMicKey = cfg.Bind("VoiceChat.Keybinds", "CycleMic", KeyCode.M.ToString(),
            "Key that cycles the microphone mute state (and the impostor radio channel).");
        _toggleSpeakerKey = cfg.Bind("VoiceChat.Keybinds", "ToggleSpeaker", KeyCode.N.ToString(),
            "Key that mutes and unmutes everything you hear.");

        _settingsKeyMigrated = cfg.Bind("VoiceChat.Keybinds", "PanelHotkeyDefaultMigrated", false,
            "Internal: the SettingsPanel hotkey default has been migrated from F1 to F11.");
        if (!_settingsKeyMigrated.Value)
        {
            if (string.Equals(_settingsKey.Value, KeyCode.F1.ToString(), StringComparison.OrdinalIgnoreCase))
                _settingsKey.Value = KeyCode.F11.ToString();
            _settingsKeyMigrated.Value = true;
        }

        ApplyLocalHostSettingsToSynced();
    }

    public static void SetMicrophoneDevice(string v) { if (_mic != null) _mic.Value = v; }
    public static void SetSpeakerDevice(string v) { if (_speaker != null) _speaker.Value = v; }
    public static void SetMasterVolume(float v) => MasterVolume = v;
    public static void SetMicVolume(float v) => MicVolume = v;

    public static void SetHostMaxChatDistance(float v) => HostMaxChatDistance = v;
    public static void SetHostWallsBlockSound(bool v) => HostWallsBlockSound = v;
    public static void SetHostOnlyHearInSight(bool v) => HostOnlyHearInSight = v;
    public static void SetHostImpostorHearGhosts(bool v) => HostImpostorHearGhosts = v;
    public static void SetHostOnlyGhostsCanTalk(bool v) => HostOnlyGhostsCanTalk = v;
    public static void SetHostHearInVent(bool v) => HostHearInVent = v;
    public static void SetHostHearVentPlayers(bool v) => HostHearVentPlayers = v;
    public static void SetHostVentPrivateChat(bool v) => HostVentPrivateChat = v;
    public static void SetHostCommsSabDisables(bool v) => HostCommsSabDisables = v;
    public static void SetHostCameraCanHear(bool v) => HostCameraCanHear = v;
    public static void SetHostImpostorPrivateRadio(bool v) => HostImpostorPrivateRadio = v;
    public static void SetHostOnlyMeetingOrLobby(bool v) => HostOnlyMeetingOrLobby = v;

    public static void ApplyLocalHostSettingsToSynced()
    {
        var s = SyncedRoomSettings;
        s.MaxChatDistance = HostMaxChatDistance;
        s.WallsBlockSound = HostWallsBlockSound;
        s.OnlyHearInSight = HostOnlyHearInSight;
        s.ImpostorHearGhosts = HostImpostorHearGhosts;
        s.OnlyGhostsCanTalk = HostOnlyGhostsCanTalk;
        s.HearInVent = HostHearInVent;
        s.HearVentPlayers = HostHearVentPlayers;
        s.VentPrivateChat = HostVentPrivateChat;
        s.CommsSabDisables = HostCommsSabDisables;
        s.CameraCanHear = HostCameraCanHear;
        s.ImpostorPrivateRadio = HostImpostorPrivateRadio;
        s.OnlyMeetingOrLobby = HostOnlyMeetingOrLobby;
    }
}
