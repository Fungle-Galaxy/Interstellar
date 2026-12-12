using System;
using System.Collections.Generic;
using System.Net;

namespace Interstellar.Network.P2P;

internal sealed class P2pSession : IDisposable
{
    public readonly string Sid;
    public readonly int ClientId;
    public readonly P2pCrypto Crypto = new();
    public volatile bool Disposed;

    public bool HasPeerHello;
    public byte[]? PeerDirId;
    public string? PeerDirHex;
    public byte[]? PeerPublicKey;
    public int Generation;

    public readonly List<IPEndPoint> Targets = new();
    private readonly HashSet<string> _targetKeys = new(StringComparer.Ordinal);

    public string[]? PeerCandidates;

    public readonly List<IPEndPoint> Learned = new();

    public bool Connected;
    public IPEndPoint? Remote;
    public IPEndPoint? PeerRelayed;
    public bool ViaRelay;
    public bool TurnAnnounced;

    public long PunchRoundEndsAt;
    public long NextProbeAt;
    public int PunchRound;

    public long LastInbound;
    public long LastOutbound;
    public long LastHelloAt;
    public int HelloCount;

    public long CreatedAt = Environment.TickCount64;
    public int MediaFrames;
    public int MediaTx;
    public int StunRx;
    public int Probes;

    public P2pSession(string sid, int clientId)
    {
        Sid = sid;
        ClientId = clientId;
    }

    public bool AddTarget(IPEndPoint ep)
    {
        var key = ep.ToString();
        if (!_targetKeys.Add(key)) return false;
        Targets.Add(ep);
        return true;
    }

    public void ClearTargets()
    {
        Targets.Clear();
        _targetKeys.Clear();
    }

    public void ResetPeerIdentity()
    {
        HasPeerHello = false;
        PeerDirId = null;
        PeerDirHex = null;
        PeerPublicKey = null;
        PeerCandidates = null;
        Learned.Clear();
        ClearTargets();
        Connected = false;
        Remote = null;
        PeerRelayed = null;
        ViaRelay = false;
        TurnAnnounced = false;
        PunchRoundEndsAt = 0;
        PunchRound = 0;
    }

    public void RebuildTargets(Func<string, IPEndPoint?> parse, int maxTargets)
    {
        ClearTargets();
        if (PeerCandidates != null)
        {
            foreach (var raw in PeerCandidates)
            {
                if (Targets.Count >= maxTargets) break;
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var ep = parse(raw);
                if (ep != null) AddTarget(ep);
            }
        }
        foreach (var ep in Learned)
        {
            if (Targets.Count >= maxTargets) break;
            AddTarget(ep);
        }
        if (PeerRelayed != null && Targets.Count < maxTargets)
            AddTarget(PeerRelayed);
    }

    public void Dispose()
    {
        if (Disposed) return;
        Disposed = true;
        try { Crypto.Dispose(); } catch { }
    }
}
