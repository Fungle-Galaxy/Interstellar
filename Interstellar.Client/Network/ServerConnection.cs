using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace Interstellar.Network;

internal interface IConnectionContext
{
    void OnAudioFrameReceived(int clientId, float[] samples, int length);
    void OnClientConnected(int clientId);
    void OnClientDisconnected(int clientId);
    void OnClientProfileUpdated(int clientId, string playerName, byte playerId);
    void OnReceiveMuteStatus(int clientId, bool isMute, bool isImpostorRadio);
    void OnCustomMessageReceived(byte[] message);
    void OnHostSettingsReceived(byte[] rawSettings);
    void OnServerInfoReceived(int optimalPlayers, int totalClients, string serverUrl);
}

internal class ServerConnection : IConnectionContext, IDisposable
{
    private readonly string _roomCode;
    private readonly IConnectionContext _context;
    private readonly string _wsUrl;
    private readonly string _httpOrigin;
    private WebSocket? _sws;
    private CancellationTokenSource? _cts;
    private bool _disposed, _connected;
    private int _connecting;
    private string? _sid;
    private P2pTransport? _p2p;
    private int _localPlayerId, _localClientId;
    private bool _hasIds;
    private bool _joinIssued;
    private bool _joinPending;
    private bool _socketReady;
    private bool _handshakeDone;

    private readonly ConcurrentDictionary<string, (int playerId, int clientId)> _peers = new();
    private readonly ConcurrentDictionary<int, (int firstSeen, int lastBeat)> _peerBeat = new();
    private readonly ConcurrentDictionary<int, int> _lastRecv = new();
    private const int HeartbeatPeriodMs = 5000;
    private const int HeartbeatTimeoutMs = 15000;
    public bool HasPeers => !_peers.IsEmpty;
    private readonly HashSet<string> _unknownSignalLogged = new();
    private int _parseErrors;
    private readonly float[] _txAccum = new float[2880];
    private int _txAccumLen;
    private int _txFrames, _txEncodeErrors, _lastResyncTick;
    private int _resyncBackoffMs = 5000;
    private const int ResyncMinMs = 5000;
    private const int ResyncMaxMs = 30000;
    public int TxFrames => _txFrames;
    public int TxEncodeErrors => _txEncodeErrors;
    private sealed class VoiceDecoder
    {
        public readonly Concentus.IOpusDecoder Dec =
            Concentus.OpusCodecFactory.CreateDecoder(48000, 1);
        public readonly float[] Pcm = new float[5760];
        public bool HasCounter;
        public uint LastCounter;
        public long LastArrivalMs;
        public readonly long[] Deltas = new long[8];
        public int DeltaCount;
        public int DeltaIdx;
        public int ConcealLogged;

        public void NoteDelta(long ms)
        {
            Deltas[DeltaIdx] = ms;
            DeltaIdx = (DeltaIdx + 1) & 7;
            if (DeltaCount < 8) DeltaCount++;
        }

        public long MedianDelta()
        {
            if (DeltaCount == 0) return 0;
            Span<long> d = stackalloc long[DeltaCount];
            for (int i = 0; i < DeltaCount; i++) d[i] = Deltas[i];
            d.Sort();
            return d[DeltaCount / 2];
        }
    }
    private readonly ConcurrentDictionary<int, VoiceDecoder> _decoders = new();
    private readonly HashSet<int> _decodeErrors = new();
    private const int MaxConcealFrames = 5;

    private readonly ConcurrentDictionary<int, bool> _clientMuted = new();
    private readonly ConcurrentDictionary<int, bool> _clientRadio = new();
    private bool _localRadio;

    private Timer? _pingTimer;
    private int _pingInterval = 25000;
    private int _lastReceiveTick = Environment.TickCount;
    private const int PingPeriodMs = 5000;
    private const int NoDataAbortMs = 15000;
    private int _attempt;
    private bool _lastMute;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    public int MyClientId => 0;

    public ServerConnection(IConnectionContext context, string roomCode, string region, string url)
    {
        _context = context; _roomCode = roomCode;
        var u = new Uri(url);
        _httpOrigin = u.GetLeftPart(UriPartial.Authority);
        _wsUrl = (u.Scheme == "https" ? "wss" : "ws") + "://" + u.Host + (u.IsDefaultPort ? "" : ":" + u.Port) +
                 "/socket.io/?EIO=3&transport=websocket&room=" + Uri.EscapeDataString(roomCode);
        _p2p = new P2pTransport(OnP2pAudio, SendP2pSignal);
        _p2p.Start();
        StartConnectLoop();
    }

    void StartConnectLoop()
    {
        if (Interlocked.Exchange(ref _connecting, 1) == 1) return;
        _ = RunLoop();
    }

    async Task RunLoop()
    {
        try
        {
            while (!_disposed)
            {
                if (_handshakeDone)
                {
                    InterstellarPlugin.Logger.LogDebug("[Net] reconnect");
                }
                else
                {
                    _attempt++;
                    VoiceConnStatus.SetConnecting(_attempt);
                }
                _handshakeDone = false;
                _cts?.Cancel();
                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                var sws = new WebSocket(_wsUrl, _httpOrigin, token);
                _sws = sws;

                try
                {
                    InterstellarPlugin.Logger.LogDebug("[Net] connect " + _wsUrl);
                    await sws.ConnectAsync();
                    _lastReceiveTick = Environment.TickCount;
                    _connected = false;
                    _pingTimer?.Dispose();
                    _pingTimer = new Timer(_ =>
                    {
                        SendRaw("2");
                        if (_connected)
                        {
                            SendHeartbeats();
                            CheckHeartbeats();
                        }
                        int silent = unchecked(Environment.TickCount - _lastReceiveTick);
                        if (silent > AbortAfterSilenceMs())
                        {
                            InterstellarPlugin.Logger.LogWarning($"[Net] timeout {silent}ms");
                            try { _sws?.Abort(); } catch { }
                        }
                    }, null, PingPeriodMs, PingPeriodMs);
                    await ReadLoopSimple(sws, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    InterstellarPlugin.Logger.LogWarning("[Net] " + ex.Message);
                }
                finally
                {
                    try { sws.Dispose(); } catch { }
                    _connected = false;
                    _socketReady = false;
                    _joinIssued = false;
                    _joinPending = false;
                    _pingTimer?.Dispose();
                    DropPeers();
                }

                if (_disposed) break;
                if (_handshakeDone)
                {
                    try { await Task.Delay(1000, token); } catch { break; }
                    continue;
                }
                if (_attempt >= VoiceConnStatus.MaxAttempts)
                {
                    InterstellarPlugin.Logger.LogWarning(
                        $"[Net] connect failed x{VoiceConnStatus.MaxAttempts}");
                    VoiceConnStatus.SetFailed(_attempt);
                    break;
                }
                VoiceConnStatus.SetRetrying(_attempt);
                try { await Task.Delay(VoiceConnStatus.RetryDelayMs, token); } catch { break; }
            }
        }
        finally
        {
            _connected = false;
            _pingTimer?.Dispose();
            DropPeers();
            Interlocked.Exchange(ref _connecting, 0);
        }
    }

    int AbortAfterSilenceMs()
    {
        int pi = _pingInterval;
        if (pi <= 0) pi = 25000;
        return Math.Max(NoDataAbortMs, pi + 20000);
    }

    void DropPeers()
    {
        _p2p?.Clear();
        foreach (var v in _peers.Values)
        {
            _decoders.TryRemove(v.clientId, out _);
            _context.OnClientDisconnected(v.clientId);
        }
        _peers.Clear();
        _peerBeat.Clear();
        _lastRecv.Clear();
        _txAccumLen = 0;
        _unknownSignalLogged.Clear();
        _clientMuted.Clear();
        _clientRadio.Clear();
        _decodeErrors.Clear();
    }

    async Task ReadLoopSimple(WebSocket sws, CancellationToken token)
    {
        var sb = new StringBuilder();
        while (sws.State == WebSocketState.Open && !token.IsCancellationRequested)
        {
            var (type, data) = await sws.ReceiveAsync();
            if (type == WebSocketMessageType.Close)
            {
                break;
            }
            sb.Append(Encoding.UTF8.GetString(data));
            HandleEngineIOMessage(sb.ToString());
            sb.Clear();
        }
    }

    void HandleEngineIOMessage(string data)
    {
        _lastReceiveTick = Environment.TickCount;
        if (string.IsNullOrEmpty(data)) return;
        switch (data[0])
        {
            case '0': HandleOpen(data.Substring(1)); break;
            case '2': SendRaw("3"); break;
            case '4': HandleSio(data.Substring(1)); break;
        }
    }

    void HandleOpen(string payload)
    {
        try
        {
            using var d = JsonDocument.Parse(payload);
            var r = d.RootElement;
            _sid = r.TryGetProperty("sid", out var s) ? s.GetString() : "";
            _pingInterval = r.TryGetProperty("pingInterval", out var pi) ? pi.GetInt32() : 25000;
            InterstellarPlugin.Logger.LogDebug($"[Net] open {_sid}");
            SendRaw("40");
        }
        catch { }
    }

    void HandleSio(string payload)
    {
        if (payload.Length < 1) return;
        var sioType = payload[0];
        if (sioType == '0')
        {
            _connected = true;
            _socketReady = true;
            _handshakeDone = true;
            _joinIssued = false;
            _joinPending = false;
            _attempt = 0;
            VoiceConnStatus.SetConnected();
            if (_hasIds) _ = ScheduleJoinAsync();
            return;
        }
        if (sioType == '1')
        {
            _connected = false;
            return;
        }
        if (sioType == '4')
        {
            InterstellarPlugin.Logger.LogWarning("[Net] socket error");
            return;
        }
        if (sioType != '2' || payload.Length < 3) return;
        try
        {
            using var d = JsonDocument.Parse(payload.Substring(1));
            var arr = d.RootElement;
            if (arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() == 0) return;
            switch (arr[0].GetString() ?? "")
            {
                case "setClient": OnSetClient(arr); break;
                case "setClients": OnSetClients(arr); break;
                case "join": OnJoin(arr); break;
                case "VAD": OnVAD(arr); break;
                case "signal": OnSignal(arr); break;
                case "clientPeerConfig":
                    if (arr.GetArrayLength() >= 2 && arr[1].ValueKind == JsonValueKind.Object)
                    {
                        Interstellar.Network.IceConfig.Apply(arr[1].GetRawText());
                        _p2p?.SetStunServers();
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            if (_parseErrors < 10)
            {
                _parseErrors++;
                InterstellarPlugin.Logger.LogWarning("[Net] parse: " + ex.Message);
            }
        }
    }

    void OnSetClient(JsonElement arr)
    {
        if (arr.GetArrayLength() < 3) return;
        var sid = arr[1].GetString(); if (sid == null || sid == _sid) return;
        var c = arr[2];
        int pid = c.TryGetProperty("playerId", out var p) ? p.GetInt32() : 0;
        int cid = c.TryGetProperty("clientId", out var ci) ? ci.GetInt32() : 0;
        if (IsOwnClient(cid))
        {
            InterstellarPlugin.Logger.LogDebug($"[Net] stale setClient {cid}");
            return;
        }
        AddPeer(sid, pid, cid);
        _context.OnClientConnected(cid);
        _context.OnClientProfileUpdated(cid, "P" + pid, (byte)pid);
        SendRadioTo(sid);
    }

    void OnSetClients(JsonElement arr)
    {
        if (arr.GetArrayLength() < 2) return;
        var clients = arr[1];
        if (clients.ValueKind != JsonValueKind.Object)
        {
            InterstellarPlugin.Logger.LogWarning("[Net] setClients type");
            return;
        }
        int peerCount = 0;
        foreach (var _ in clients.EnumerateObject()) peerCount++;
        InterstellarPlugin.Logger.LogDebug("[Net] setClients " + peerCount);
        var seen = new HashSet<string>();
        foreach (var kv in clients.EnumerateObject())
        {
            if (kv.Name == _sid) continue;
            var c = kv.Value;
            if (c.ValueKind != JsonValueKind.Object) continue;
            int pid = c.TryGetProperty("playerId", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
            int cid = c.TryGetProperty("clientId", out var ci) && ci.ValueKind == JsonValueKind.Number ? ci.GetInt32() : 0;
            if (IsOwnClient(cid)) continue;
            seen.Add(kv.Name);
            AddPeer(kv.Name, pid, cid);
            _context.OnClientConnected(cid);
            _context.OnClientProfileUpdated(cid, "P" + pid, (byte)pid);
            SendRadioTo(kv.Name);
        }
        foreach (var kv in _peers)
            if (!seen.Contains(kv.Key))
                RemovePeer(kv.Key);
    }

    void RemovePeer(string sid)
    {
        _p2p?.RemovePeer(sid);
        if (!_peers.TryRemove(sid, out var v)) return;
        InterstellarPlugin.Logger.LogDebug($"[Net] drop {v.clientId}");
        foreach (var kv in _peers)
            if (kv.Value.clientId == v.clientId) return;
        _peerBeat.TryRemove(v.clientId, out _);
        _lastRecv.TryRemove(v.clientId, out _);
        _decoders.TryRemove(v.clientId, out _);
        _context.OnClientDisconnected(v.clientId);
    }

    void OnJoin(JsonElement arr)
    {
        if (arr.GetArrayLength() < 3) return;
        var sid = arr[1].GetString(); if (sid == null || sid == _sid) return;
        var c = arr[2];
        int pid = c.TryGetProperty("playerId", out var p) ? p.GetInt32() : 0;
        int cid = c.TryGetProperty("clientId", out var ci) ? ci.GetInt32() : 0;
        if (IsOwnClient(cid))
        {
            InterstellarPlugin.Logger.LogDebug($"[Net] stale join {cid}");
            return;
        }
        AddPeer(sid, pid, cid);
        _context.OnClientConnected(cid);
        _context.OnClientProfileUpdated(cid, "P" + pid, (byte)pid);
        Emit("VAD", !_lastMute);
        SendRadioTo(sid);
    }

    void OnVAD(JsonElement arr)
    {
        if (arr.GetArrayLength() < 2) return;
        var j = arr[1];
        bool a = j.TryGetProperty("activity", out var av) && av.GetBoolean();
        int cid = 0;
        if (j.TryGetProperty("client", out var cl) && cl.TryGetProperty("clientId", out var ci)) cid = ci.GetInt32();
        _clientMuted[cid] = !a;
        _context.OnReceiveMuteStatus(cid, !a, _clientRadio.TryGetValue(cid, out var r) && r);
    }

    void OnSignal(JsonElement arr)
    {
        if (arr.GetArrayLength() < 2) return;
        var j = arr[1];
        if (!j.TryGetProperty("from", out var f)) return;
        var from = f.GetString(); if (from == null || from == _sid) return;
        if (!_peers.TryGetValue(from, out var peer))
        {
            if (_unknownSignalLogged.Add(from))
                InterstellarPlugin.Logger.LogWarning("[Net] unknown signal");
            TryResync($"unknown sid={from}");
            return;
        }
        int cid = peer.clientId;
        NotePeerAlive(cid);
        if (!j.TryGetProperty("data", out var raw) || raw.ValueKind != JsonValueKind.String) return;
        var dataStr = raw.GetString();
        if (dataStr == null) return;
        if (dataStr.StartsWith("HB:", StringComparison.Ordinal)) return;
        if (dataStr.StartsWith("RADIO:", StringComparison.Ordinal))
        {
            bool radio = dataStr.EndsWith("1", StringComparison.Ordinal);
            _clientRadio[cid] = radio;
            _context.OnReceiveMuteStatus(cid, _clientMuted.TryGetValue(cid, out var m) && m, radio);
            return;
        }
        if (dataStr.StartsWith("HOST:", StringComparison.Ordinal))
        {
            try { _context.OnHostSettingsReceived(Convert.FromBase64String(dataStr.Substring(5))); } catch { }
            return;
        }
        if (dataStr.StartsWith("MSG:", StringComparison.Ordinal))
        {
            try { _context.OnCustomMessageReceived(Convert.FromBase64String(dataStr.Substring(4))); } catch { }
            return;
        }
        if (dataStr.StartsWith("P2P:", StringComparison.Ordinal))
        {
            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(dataStr.Substring(4)));
                _p2p?.HandleSignal(from, json);
            }
            catch { }
            return;
        }
    }

    void DecodeOpus(int clientId, byte[] opus, int opusLength, uint counter = 0, bool hasCounter = false)
    {
        try
        {
            // `opus` is the transport's reused scratch buffer, so only the first
            // `opusLength` bytes are this frame. Opus reads the whole span it is
            // given (a code-0 packet takes its frame length from the rest of the
            // packet), so passing the buffer unsliced makes every frame look
            // corrupt and no audio ever reaches the mixer.
            if (opus == null || opusLength <= 0 || opusLength > opus.Length) return;
            var packet = opus.AsSpan(0, opusLength);

            var st = _decoders.GetOrAdd(clientId, _ => new VoiceDecoder());
            long now = Environment.TickCount64;

            int frame = 0;
            try { frame = Concentus.Structs.OpusPacketInfo.GetNumSamples(packet, 48000); }
            catch { }

            long elapsed = st.LastArrivalMs == 0 ? 0 : now - st.LastArrivalMs;
            st.LastArrivalMs = now;
            if (elapsed > 0 && frame > 0) st.NoteDelta(elapsed);

            int lost = 0;
            if (hasCounter && frame > 0)
            {
                if (st.HasCounter)
                {
                    if (counter > st.LastCounter + 1)
                    {
                        var gap = counter - st.LastCounter - 1;
                        lost = gap > MaxConcealFrames ? 0 : (int)gap;
                        if (gap > MaxConcealFrames)
                        {
                        }
                    }
                    else if (st.LastCounter - counter > 64)
                    {
                        st.HasCounter = false;
                    }
                }
                st.LastCounter = counter;
                st.HasCounter = true;
            }
            else if (frame > 0 && elapsed > 0 && st.DeltaCount >= 4)
            {
                long med = st.MedianDelta();
                if (med >= 4)
                {
                    int g = (int)Math.Round(elapsed / (double)med) - 1;
                    if (g >= 1 && g <= MaxConcealFrames) lost = g;
                }
            }

            var dec = st.Dec;
            var buf = st.Pcm;

            if (lost > 0 && frame > 0)
            {
                try
                {
                    int plc = hasCounter ? lost - 1 : lost;
                    for (int i = 0; i < plc; i++)
                    {
                        int p = dec.Decode(default, buf, frame, false);
                        if (p > 0) _context.OnAudioFrameReceived(clientId, buf, p);
                    }
                    string how = "PLC";
                    if (hasCounter)
                    {
                        bool fecOk = false;
                        try
                        {
                            int f = dec.Decode(packet, buf, frame, true);
                            if (f > 0)
                            {
                                _context.OnAudioFrameReceived(clientId, buf, f);
                                fecOk = true;
                            }
                        }
                        catch { }
                        if (!fecOk)
                        {
                            int p = dec.Decode(default, buf, frame, false);
                            if (p > 0) _context.OnAudioFrameReceived(clientId, buf, p);
                        }
                        how = fecOk ? "FEC" : "FEC-fail→PLC";
                    }
                    if (st.ConcealLogged < 2)
                    {
                        st.ConcealLogged++;
                        InterstellarPlugin.Logger.LogDebug(
                            $"[Net] conceal {clientId} {lost} {how}");
                    }
                }
                catch { }
            }

            int n = dec.Decode(packet, buf, buf.Length);
            if (n > 0) _context.OnAudioFrameReceived(clientId, buf, n);
        }
        catch { if (_decodeErrors.Add(clientId)) InterstellarPlugin.Logger.LogWarning("[Net] decode " + clientId); }
    }

    void OnP2pAudio(int clientId, byte[] opus, int opusLength, uint counter)
    {
        NotePeerAlive(clientId);
        DecodeOpus(clientId, opus, opusLength, counter, true);
    }

    void SendP2pSignal(string sid, string json)
    {
        var payload = "P2P:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        Emit("signal", new { to = sid, data = payload });
    }

    async void SendRaw(string data)
    {
        var sws = _sws; if (sws?.State != WebSocketState.Open) return;
        try
        {
            await _sendLock.WaitAsync();
            await sws.SendAsync(Encoding.UTF8.GetBytes(data), WebSocketMessageType.Text);
        }
        catch { }
        finally { try { _sendLock.Release(); } catch { } }
    }

    void Emit(string ev, params object[] args)
    {
        var sb = new StringBuilder();
        sb.Append("42[\"").Append(ev).Append('"');
        foreach (var a in args)
        {
            sb.Append(',');
            if (a is string s) sb.Append(JsonSerializer.Serialize(s));
            else if (a is bool b) sb.Append(b ? "true" : "false");
            else if (a is int i) sb.Append(i);
            else if (a is float f) sb.Append(f.ToString(System.Globalization.CultureInfo.InvariantCulture));
            else if (a == null) sb.Append("null");
            else sb.Append(JsonSerializer.Serialize(a));
        }
        sb.Append(']');
        SendRaw(sb.ToString());
    }

    async Task ScheduleJoinAsync()
    {
        if (_disposed || _joinIssued || _joinPending || !_connected || !_socketReady || !_hasIds || string.IsNullOrWhiteSpace(_roomCode)) return;
        _joinPending = true;
        try
        {
            await Task.Delay(300);
            if (_disposed || _joinIssued || !_connected || !_socketReady || !_hasIds || string.IsNullOrWhiteSpace(_roomCode)) return;
            DoJoin();
        }
        finally
        {
            _joinPending = false;
        }
    }

    void DoJoin()
    {
        if (_disposed || _joinIssued || !_connected || !_socketReady || !_hasIds || string.IsNullOrWhiteSpace(_roomCode)) return;
        _joinIssued = true;
        InterstellarPlugin.Logger.LogDebug($"[Net] join {_roomCode}");
        Emit("id", _localPlayerId, _localClientId);
        Emit("join", _roomCode, _localPlayerId, _localClientId, false);
        Emit("VAD", !_lastMute);
        if (_localRadio) BroadcastRadio(true);
        _p2p?.ResendHellos();
    }

    void BroadcastRadio(bool radio)
    {
        var marker = radio ? "RADIO:1" : "RADIO:0";
        foreach (var (sid, _) in _peers)
            Emit("signal", new { to = sid, data = marker });
    }

    void SendRadioTo(string sid)
    {
        if (!_localRadio) return;
        Emit("signal", new { to = sid, data = "RADIO:1" });
    }

    bool IsOwnClient(int cid) => _hasIds && cid == _localClientId;

    void AddPeer(string sid, int pid, int cid)
    {
        foreach (var kv in _peers)
            if (kv.Key != sid && kv.Value.clientId == cid)
            {
                _peers.TryRemove(kv.Key, out _);
                _p2p?.RemovePeer(kv.Key);
            }
        _peers[sid] = (pid, cid);
        _p2p?.AddPeer(sid, cid);
        _peerBeat.TryAdd(cid, (Environment.TickCount, Environment.TickCount));
        _lastRecv.TryRemove(cid, out _);
    }

    void NotePeerAlive(int cid)
    {
        int now = Environment.TickCount;
        _peerBeat.AddOrUpdate(cid,
            (now, now),
            (_, old) => (old.firstSeen, now));
        _lastRecv[cid] = now;
        _resyncBackoffMs = ResyncMinMs;
    }

    public bool PeerHasReceived(int clientId) => _lastRecv.ContainsKey(clientId);

    void SendHeartbeats()
    {
        if (_peers.IsEmpty) return;
        foreach (var (sid, _) in _peers)
            Emit("signal", new { to = sid, data = "HB:" });
    }

    void CheckHeartbeats()
    {
        if (_peers.IsEmpty) return;
        int now = Environment.TickCount;
        foreach (var kv in _peers)
        {
            int cid = kv.Value.clientId;
            if (!_peerBeat.TryGetValue(cid, out var b))
            {
                _peerBeat[cid] = (now, now);
                continue;
            }
            if (unchecked(now - b.lastBeat) > HeartbeatTimeoutMs)
            {
                TryResync($"no heartbeat from cid={cid} sid={kv.Key}");
                return;
            }
        }
    }

    void TryResync(string reason)
    {
        if (!_hasIds || !_connected) return;
        int now = Environment.TickCount;
        if (unchecked(now - _lastResyncTick) < _resyncBackoffMs) return;
        _lastResyncTick = now;
        InterstellarPlugin.Logger.LogWarning($"[Net] resync {reason}");
        Emit("id", _localPlayerId, _localClientId);
        Emit("join", _roomCode, _localPlayerId, _localClientId, false);
        _resyncBackoffMs = Math.Min(_resyncBackoffMs * 2, ResyncMaxMs);
    }

    public void ResyncPeers(string reason)
    {
        _resyncBackoffMs = ResyncMinMs;
        TryResync(reason);
    }

    public void UpdateProfile(string name, byte pid, int clientId)
    {
        _localPlayerId = pid;
        _localClientId = clientId;
        _hasIds = true;
        Emit("id", pid, clientId);
        if (_connected && _socketReady) _ = ScheduleJoinAsync();
    }
    public void UpdateMuteStatus(bool mute, bool radio = false)
    {
        _lastMute = mute;
        Emit("VAD", !mute);
        if (_localRadio != radio)
        {
            _localRadio = radio;
            BroadcastRadio(radio);
        }
    }

    public void SendAudio(float[] buf, int len, double ms)
    {
        if (!_connected || _peers.IsEmpty || len <= 0) return;
        try
        {
            EnsureEncoder();
            int i = 0;
            while (i < len)
            {
                int space = _txAccum.Length - _txAccumLen;
                if (space == 0) { EmitTxFrames(); space = _txAccum.Length - _txAccumLen; }
                int n = Math.Min(space, len - i);
                Array.Copy(buf, i, _txAccum, _txAccumLen, n);
                _txAccumLen += n;
                i += n;
                EmitTxFrames();
            }
        }
        catch (Exception ex)
        {
            if (++_txEncodeErrors <= 5)
                InterstellarPlugin.Logger.LogWarning("[Net] send: " + ex.Message);
        }
    }

    void EmitTxFrames()
    {
        while (_txAccumLen >= 960)
        {
            const int frame = 960;
            try
            {
                int n = _encoder!.Encode(_txAccum, frame, _encBuf, _encBuf.Length);
                if (n > 2)
                {
                    var opus = new byte[n];
                    Buffer.BlockCopy(_encBuf, 0, opus, 0, n);
                    SendFrame(opus);
                    Interlocked.Increment(ref _txFrames);
                }
            }
            catch (Exception ex)
            {
                if (++_txEncodeErrors <= 5)
                    InterstellarPlugin.Logger.LogWarning("[Net] encode: " + ex.Message);
            }
            int rem = _txAccumLen - frame;
            if (rem > 0) Array.Copy(_txAccum, frame, _txAccum, 0, rem);
            _txAccumLen = rem;
        }
    }

    void SendFrame(byte[] opus)
    {
        _p2p?.SendAll(opus);
    }

    Concentus.IOpusEncoder? _encoder; byte[] _encBuf = new byte[2048];
    void EnsureEncoder()
    {
        if (_encoder != null) return;
        _encoder = Concentus.OpusCodecFactory.CreateEncoder(48000, 1, Concentus.Enums.OpusApplication.OPUS_APPLICATION_VOIP);
        _encoder.UseVBR = true;
        _encoder.Bitrate = 96000;
        _encoder.UseInbandFEC = true;
        _encoder.PacketLossPercent = 15;
    }

    void IConnectionContext.OnAudioFrameReceived(int c, float[] s, int n) => _context.OnAudioFrameReceived(c, s, n);
    void IConnectionContext.OnClientConnected(int c) => _context.OnClientConnected(c);
    void IConnectionContext.OnClientDisconnected(int c) { _decoders.TryRemove(c, out _); _context.OnClientDisconnected(c); }
    void IConnectionContext.OnClientProfileUpdated(int c, string n, byte p) => _context.OnClientProfileUpdated(c, n, p);
    void IConnectionContext.OnReceiveMuteStatus(int c, bool m, bool r) => _context.OnReceiveMuteStatus(c, m, r);
    void IConnectionContext.OnCustomMessageReceived(byte[] m) => _context.OnCustomMessageReceived(m);
    void IConnectionContext.OnHostSettingsReceived(byte[] s) => _context.OnHostSettingsReceived(s);
    void IConnectionContext.OnServerInfoReceived(int o, int t, string u) => _context.OnServerInfoReceived(o, t, u);

    void BroadcastMarker(string prefix, byte[] payload)
    {
        if (!_connected || _peers.IsEmpty || payload == null || payload.Length == 0) return;
        var b64 = Convert.ToBase64String(payload);
        var data = prefix + b64;
        foreach (var (sid, _) in _peers)
            Emit("signal", new { to = sid, data });
    }

    public void SendCustomMessage(byte[] m) => BroadcastMarker("MSG:", m);
    public void SendHostSettings(byte[] s) => BroadcastMarker("HOST:", s);

    public void Disconnect()
    {
        _disposed = true;
        try { _p2p?.Dispose(); } catch { }
        _p2p = null;
        _pingTimer?.Dispose();
        _cts?.Cancel();
        var sws = _sws; _sws = null;
        if (sws == null) return;
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                if (sws.State == WebSocketState.Open)
                    sws.SendAsync(Encoding.UTF8.GetBytes("42[\"leave\"]"), WebSocketMessageType.Text).Wait(2000);
            }
            catch { }
            try { sws.CloseAsync().Wait(3000); } catch { }
            try { sws.Dispose(); } catch { }
        });
        InterstellarPlugin.Logger.LogInfo("[Net] closed");
    }
    public void Dispose() { Disconnect(); }
}
