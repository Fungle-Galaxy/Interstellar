using NAudio.Wave;
using Interstellar;

namespace Interstellar.Voice;

public class VoiceConnectionParameters
{
    public VoiceConnection.OnConnectClient? OnConnectClient;
    public VoiceConnection.OnUpdateProfile? OnUpdateProfile;
    public VoiceConnection.CustomMessageHandler? MessageHandler;
    public VoiceConnection.OnDisconnect? OnDisconnect;
    public VoiceConnection.OnUpdateMuteStatus? OnUpdateMuteStatus;
    public int BufferMaxLength = 4096;
    public int BufferLength = 2048;

    public VoiceConnectionParameters SetBufferLength(int length, int additional = 2048)
    {
        BufferLength = length;
        BufferMaxLength = length + additional;
        return this;
    }
}

public class VoiceConnection : IConnectionContext, IHasAudioPropertyNode, IMicrophoneContext, ISpeakerContext
{
    private ServerConnection connection;
    private AudioManager audioManager;
    private Dictionary<int, AudioRoutingInstance> audioInstances = new();
    private readonly object _audioLock = new();
    private readonly OnConnectClient? onConnectClient;
    private readonly OnUpdateProfile? onUpdateProfile;
    private readonly CustomMessageHandler? onCustomMessage;
    private readonly OnDisconnect? onDisconnect;
    private readonly OnUpdateMuteStatus? onUpdateMuteStatus;
    private bool loopBack = false;
    private readonly AudioPreprocessor _micPre = new();
    private float _farEndLevel;

    public delegate void OnConnectClient(int clientId, AudioRoutingInstance routing, bool isLocalClient);
    public delegate void OnUpdateProfile(int clientId, byte playerId, string playerName);
    public delegate void OnUpdateMuteStatus(int clientId, bool mute, bool isImpostorRadio);
    public delegate void OnDisconnect(int clientId);
    public delegate void CustomMessageHandler(byte[] message);

    private readonly Dictionary<int, bool> _clientImpostorRadio = new();
    private readonly Dictionary<int, bool> _clientMuted = new();

    public bool IsClientImpostorRadio(int clientId)
    {
        lock (_audioLock) { return _clientImpostorRadio.TryGetValue(clientId, out var v) && v; }
    }
    public bool IsClientMuted(int clientId)
    {
        lock (_audioLock) { return _clientMuted.TryGetValue(clientId, out var v) && v; }
    }

    public int TxFrames => connection.TxFrames;
    public int TxEncodeErrors => connection.TxEncodeErrors;
    public float FarEndLevel => _farEndLevel;

    public void ResyncPeers(string reason) => connection.ResyncPeers(reason);

    public bool PeerHasReceived(int clientId) => connection.PeerHasReceived(clientId);

    public void GetDiag(int clientId, out int rx, out int buf, out int underruns, out bool hold, out int idleMs, out int targetMs)
    {
        rx = 0; buf = 0; underruns = 0; hold = false; idleMs = -1; targetMs = 0;
        lock (_audioLock)
        {
            if (audioInstances.TryGetValue(clientId, out var inst))
            {
                rx = inst.RxFrames;
                buf = inst.BufferedSamples;
                underruns = inst.Underruns;
                hold = inst.Holding;
                idleMs = inst.IdleMs;
                targetMs = inst.HoldTargetMs;
            }
        }
    }

    public void ApplyBufferLength(int cushion, int capacity)
    {
        audioManager.SetBufferLength(cushion, capacity);
        lock (_audioLock)
        {
            foreach (var inst in audioInstances.Values)
                inst.ApplyBuffer(cushion);
        }
    }

    public VoiceConnection(AbstractAudioRouter audioRouter, string roomCode, string region, string url, VoiceConnectionParameters? additionalParameters)
    {
        this.onConnectClient = additionalParameters?.OnConnectClient;
        this.onUpdateProfile = additionalParameters?.OnUpdateProfile;
        this.onCustomMessage = additionalParameters?.MessageHandler;
        this.onDisconnect = additionalParameters?.OnDisconnect;
        this.onUpdateMuteStatus = additionalParameters?.OnUpdateMuteStatus;

        this.connection = new ServerConnection(this, roomCode, region, url);
        this.audioManager = new AudioManager(audioRouter, additionalParameters?.BufferLength ?? 2048, additionalParameters?.BufferMaxLength ?? 4096);
    }

    public void SetLoopBack(bool enable) => this.loopBack = enable;

    public void UpdateProfile(string playerName, byte playerId, int clientId)
        => this.connection.UpdateProfile(playerName, playerId, clientId);

    private float _localLevel;
    public float LocalLevel => _localLevel;

    void IMicrophoneContext.SendAudio(float[] samples, int samplesLength, double samplesMilliseconds, float coeff)
    {
        _micPre.Process(samples, samplesLength,
            VoiceConfig.NoiseSuppression, VoiceConfig.EchoCancellation, _farEndLevel);
        AudioPreprocessor.ApplyGain(samples, samplesLength, coeff);

        float max = 0f;
        for (int i = 0; i < samplesLength; i++)
        {
            float abs = Math.Abs(samples[i]);
            if (abs > max) max = abs;
        }
        _localLevel = max;
        bool shouldSend = !VoiceConfig.VADEnabled || _micPre.IsSpeech;
        if (!Mute && shouldSend)
        {
            this.connection.SendAudio(samples, samplesLength, samplesMilliseconds);
        }
        else if (Mute) System.Threading.Interlocked.Increment(ref _dropMute);
        else System.Threading.Interlocked.Increment(ref _dropVad);
        OnAudioSent(samples, samplesLength);
    }

    private int _dropMute, _dropVad;
    public int TxDropMute => _dropMute;
    public int TxDropVad => _dropVad;
    public bool HasPeers => connection.HasPeers;
    public string SendGate =>
        Mute ? "mute"
        : VoiceConfig.VADEnabled && !_micPre.IsSpeech ? "vad"
        : !connection.HasPeers ? "nopeers"
        : "ok";

    ISampleProvider? ISpeakerContext.GetEndpoint() => audioManager.Endpoint;

    public void SetDeviceDsp(bool aec, bool ns, bool agc) => _micPre.SetDeviceDsp(aec, ns, agc);

    public void DecayFarEnd(float dt)
    {
        if (_farEndLevel > 0f)
        {
            _farEndLevel -= dt * 0.6f;
            if (_farEndLevel < 0f) _farEndLevel = 0f;
        }
    }

    IMicrophone? microphone = null;
    public IMicrophone? Microphone
    {
        get => microphone;
        set
        {
            this.microphone?.Close();
            value?.Initialize(this);
            this.microphone = value;
        }
    }
    public void SetMicrophone(IMicrophone? microphone) => Microphone = microphone;

    ISpeaker? speaker = null;
    public ISpeaker? Speaker
    {
        get => speaker;
        set
        {
            this.speaker?.Close();
            value?.Initialize(this);
            this.speaker = value;
        }
    }
    public void SetSpeaker(ISpeaker? speaker) => Speaker = speaker;

    private AudioRoutingInstance GetOrCreateAudioInstance(int clientId, bool asLocalClient)
    {
        lock (_audioLock)
        {
            if (!audioInstances.TryGetValue(clientId, out var instance))
            {
                instance = audioManager.Generate(clientId);
                onConnectClient?.Invoke(clientId, instance, asLocalClient);
                audioInstances[clientId] = instance;
                if (pooledProfile.TryGetValue(clientId, out var profile))
                {
                    onUpdateProfile?.Invoke(clientId, profile.id, profile.name);
                    pooledProfile.Remove(clientId);
                }
            }
            return instance;
        }
    }

    private bool TryGetAudioInstance(int clientId, out AudioRoutingInstance? instance)
    {
        lock (_audioLock)
        {
            return audioInstances.TryGetValue(clientId, out instance);
        }
    }

    AudioRoutingInstanceNode IHasAudioPropertyNode.GetProperty(int propertyId) => (audioManager as IHasAudioPropertyNode).GetProperty(propertyId);

    void IConnectionContext.OnAudioFrameReceived(int clientId, float[] samples, int length)
    {
        float m = 0f;
        for (int i = 0; i < length; i++)
        {
            float a = samples[i] < 0f ? -samples[i] : samples[i];
            if (a > m) m = a;
        }
        float k = m > _farEndLevel ? 0.3f : 0.05f;
        _farEndLevel += (m - _farEndLevel) * k;

        var instance = GetOrCreateAudioInstance(clientId, false);
        instance.AddSamples(samples, 0, length);
    }

    void IConnectionContext.OnClientConnected(int clientId)
    {
        GetOrCreateAudioInstance(clientId, false);
    }

    void IConnectionContext.OnClientDisconnected(int clientId)
    {
        lock (_audioLock)
        {
            if (audioInstances.TryGetValue(clientId, out var instance))
            {
                audioManager.Remove(clientId);
                audioInstances.Remove(clientId);
                onDisconnect?.Invoke(clientId);
            }
        }
    }

    void IConnectionContext.OnCustomMessageReceived(byte[] message)
    {
        onCustomMessage?.Invoke(message);
    }

    public void SendCustomMessage(byte[] message)
    {
        connection.SendCustomMessage(message);
    }

    public void Rejoin()
    {
    }

    Dictionary<int, (string name, byte id)> pooledProfile = [];
    void IConnectionContext.OnClientProfileUpdated(int clientId, string playerName, byte playerId)
    {
        lock (_audioLock)
        {
            if (audioInstances.TryGetValue(clientId, out _))
            {
                onUpdateProfile?.Invoke(clientId, playerId, playerName);
            }
            else
            {
                pooledProfile[clientId] = (playerName, playerId);
            }
        }
    }

    void IConnectionContext.OnReceiveMuteStatus(int clientId, bool isMute, bool isImpostorRadio)
    {
        lock (_audioLock)
        {
            _clientMuted[clientId] = isMute;
            _clientImpostorRadio[clientId] = isImpostorRadio;
        }
        onUpdateMuteStatus?.Invoke(clientId, isMute, isImpostorRadio);
    }

    void IConnectionContext.OnHostSettingsReceived(byte[] rawSettings)
    {
        if (rawSettings.Length < 4 + 11) return;
        var s = VoiceConfig.SyncedRoomSettings;
        int p = 0;
        s.MaxChatDistance = System.BitConverter.ToSingle(rawSettings, p); p += 4;
        s.WallsBlockSound = rawSettings[p++] != 0;
        s.OnlyHearInSight = rawSettings[p++] != 0;
        s.ImpostorHearGhosts = rawSettings[p++] != 0;
        s.OnlyGhostsCanTalk = rawSettings[p++] != 0;
        s.HearInVent = rawSettings[p++] != 0;
        s.HearVentPlayers = rawSettings[p++] != 0;
        s.VentPrivateChat = rawSettings[p++] != 0;
        s.CommsSabDisables = rawSettings[p++] != 0;
        s.CameraCanHear = rawSettings[p++] != 0;
        s.ImpostorPrivateRadio = rawSettings[p++] != 0;
        s.OnlyMeetingOrLobby = rawSettings[p++] != 0;
        VoiceConfig.OnSyncedSettingsChanged?.Invoke(s);
    }

    void IConnectionContext.OnServerInfoReceived(int optimalPlayers, int totalClients, string serverUrl)
    {
        ServerState.Update(optimalPlayers, totalClients, serverUrl);
    }

    public void SendHostSettings(RoomSettings s)
    {
        var raw = new byte[4 + 11];
        int p = 0;
        var distBytes = System.BitConverter.GetBytes(s.MaxChatDistance);
        System.Buffer.BlockCopy(distBytes, 0, raw, p, 4); p += 4;
        raw[p++] = (byte)(s.WallsBlockSound ? 1 : 0);
        raw[p++] = (byte)(s.OnlyHearInSight ? 1 : 0);
        raw[p++] = (byte)(s.ImpostorHearGhosts ? 1 : 0);
        raw[p++] = (byte)(s.OnlyGhostsCanTalk ? 1 : 0);
        raw[p++] = (byte)(s.HearInVent ? 1 : 0);
        raw[p++] = (byte)(s.HearVentPlayers ? 1 : 0);
        raw[p++] = (byte)(s.VentPrivateChat ? 1 : 0);
        raw[p++] = (byte)(s.CommsSabDisables ? 1 : 0);
        raw[p++] = (byte)(s.CameraCanHear ? 1 : 0);
        raw[p++] = (byte)(s.ImpostorPrivateRadio ? 1 : 0);
        raw[p++] = (byte)(s.OnlyMeetingOrLobby ? 1 : 0);
        connection.SendHostSettings(raw);
    }

    void OnAudioSent(float[] buffer, int count)
    {
        if (loopBack && connection.MyClientId != -1)
        {
            var instance = GetOrCreateAudioInstance(connection.MyClientId, true);
            instance.AddSamples(buffer, 0, count);
        }
    }

    private bool mute = false;
    public bool Mute => mute;
    public void SetMute(bool mute, bool isImpostorRadio = false)
    {
        if (this.mute == mute && _lastSentRadio == isImpostorRadio) return;
        this.mute = mute;
        _lastSentRadio = isImpostorRadio;
        connection.UpdateMuteStatus(mute, isImpostorRadio);
    }
    private bool _lastSentRadio;

    public void Disconnect()
    {
        connection.Disconnect();
        Microphone = null;
        Speaker = null;
    }

    public const int SampleRateConst = 48000;
    public int SampleRate => SampleRateConst;
}
