using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Interstellar.Game;

public static class HudState
{
    public static bool IsSpeakerMuted => VoiceButtons.IsSpeakerMuted;
    public static bool IsImpostorRadioOnly => VoiceButtons.IsImpostorRadioOnly;

    private static RoomSettings? _lastSentSettings;
    public static void MarkRoomSettingsDirty() => _lastSentSettings = null;

    private static TextMeshProUGUI? _serverInfoText;

    internal static void Init()
    {
        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)((_, __) =>
        {
            DestroyServerInfoText();
        });
    }

    internal static void UpdateHud()
    {
        var hud = HudManager.Instance;
        if (hud == null) return;
        EnsureServerInfoText(hud);
        UpdateServerInfoText();
    }

    internal static void ApplyMicState() => VoiceButtons.ApplyMicState();
    internal static void ApplySpeakerState() => VoiceButtons.ApplySpeakerState();
    internal static void CycleMicPublic() => VoiceButtons.CycleMic();
    internal static void ToggleSpeakerPublic() => VoiceButtons.ToggleSpeaker();

    internal static void TrySyncHostRoomSettings()
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
        if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Joined) return;

        var cur = VoiceConfig.SyncedRoomSettings;
        if (_lastSentSettings != null && cur.ContentEquals(_lastSentSettings)) return;

        VoiceRoom.Current?.SendHostSettings(cur);
        _lastSentSettings = new RoomSettings();
        _lastSentSettings.Apply(cur);
    }

    private static void DestroyServerInfoText()
    {
        if (_serverInfoText != null) { Object.Destroy(_serverInfoText.gameObject); _serverInfoText = null; }
    }

    private static void EnsureServerInfoText(HudManager hud)
    {
        if (_serverInfoText != null) return;
        var canvas = HudUi.EnsureCanvas();
        _serverInfoText = HudUi.CreateText(canvas.transform, "VC_ServerInfo", "",
            Vector2.zero, new Vector2(1400f, 36f), 18f, new Color(0.6f, 0.85f, 0.6f),
            align: TextAlignmentOptions.BottomLeft);
        Object.DontDestroyOnLoad(_serverInfoText.gameObject);
        var rt = _serverInfoText.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(30f, 20f);
    }

    private static void UpdateServerInfoText()
    {
        if (_serverInfoText == null) return;

        bool inLobby = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "OnlineGame";
        if (!inLobby) { _serverInfoText.text = ""; return; }

        var room = VoiceRoom.Current;
        if (room == null) { _serverInfoText.text = ""; return; }

        string serverUrl = ServerState.HasInfo ? ServerState.VoiceServerUrl : VoiceConfig.GetActiveServerURL();
        if (string.IsNullOrEmpty(serverUrl)) { _serverInfoText.text = ""; return; }

        int cur = 0;
        foreach (var _ in room.AllClients) cur++;
        int opt = ServerState.OptimalPlayers;
        var ok = new Color(0.6f, 0.85f, 0.6f);
        var warn = new Color(1f, 0.65f, 0.2f);

        Interstellar.Network.VoiceConnStatus.GetState(out var phase, out var attempt, out var retryIn);
        if (phase == Interstellar.Network.VoiceConnStatus.Phase.Connecting)
        {
            _serverInfoText.text = string.Format(
                Localization.Get("vc.hud.conn.connecting"),
                attempt, Interstellar.Network.VoiceConnStatus.MaxAttempts);
            _serverInfoText.color = ok;
            return;
        }
        if (phase == Interstellar.Network.VoiceConnStatus.Phase.Retrying)
        {
            _serverInfoText.text = string.Format(
                Localization.Get("vc.hud.conn.retry"),
                retryIn, attempt + 1, Interstellar.Network.VoiceConnStatus.MaxAttempts);
            _serverInfoText.color = warn;
            return;
        }
        if (phase == Interstellar.Network.VoiceConnStatus.Phase.Failed)
        {
            _serverInfoText.text = Localization.Get("vc.hud.conn.failed");
            _serverInfoText.color = new Color(1f, 0.35f, 0.35f);
            return;
        }

        var p2p = Interstellar.Network.P2P.P2pTransport.Active;
        string? progress = p2p != null ? p2p.DescribeProgress() : null;
        if (progress != null)
        {
            _serverInfoText.text = opt > 0 ? progress + "  " + cur + "/" + opt : progress + "  " + cur;
            _serverInfoText.color = ok;
            return;
        }

        string lead = TransportLabel();
        if (opt > 0)
        {
            _serverInfoText.text = lead + "  " + cur + "/" + opt;
            _serverInfoText.color = cur >= opt ? warn : ok;
        }
        else
        {
            _serverInfoText.text = lead + "  " + cur;
            _serverInfoText.color = ok;
        }
    }

    private static string TransportLabel()
    {
        if (VoiceConfig.NatFix || Interstellar.Network.IceConfig.ForceRelayOnly)
            return Localization.Get("vc.hud.natfix");
        return Localization.Get("vc.settings.transport.auto");
    }

    private static string ResolveServerName(string url) => VoiceConfig.GetServerLocationName(url);

    static string ShortenServerUrl(string url)
    {
        var host = url.Replace("ws://", "").Replace("wss://", "").Replace("/vc", "");
        var colon = host.LastIndexOf(':');
        if (colon > 0) host = host.Substring(0, colon);
        return host;
    }

    static readonly Dictionary<string, Sprite> _spriteCache = new();

    public static Sprite LoadSprite(string path)
    {
        if (_spriteCache.TryGetValue(path, out var cached)) return cached;
        try
        {
            var tex = new Texture2D(0, 0, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(path)!;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            tex.LoadImage(ms.ToArray(), false);
            var spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 900f);
            spr.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontSaveInEditor;
            _spriteCache[path] = spr;
            return spr;
        }
        catch { return null!; }
    }

    public static Sprite? LoadSpriteFromResources(string path, float pixelsPerUnit)
    {
        var key = path + "@" + pixelsPerUnit;
        if (_spriteCache.TryGetValue(key, out var cached)) return cached;
        try
        {
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(path);
            if (stream == null) return null;
            var tex = new Texture2D(0, 0, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            tex.LoadImage(ms.ToArray(), false);
            var spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
            spr.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontSaveInEditor;
            _spriteCache[key] = spr;
            return spr;
        }
        catch { return null; }
    }
}
