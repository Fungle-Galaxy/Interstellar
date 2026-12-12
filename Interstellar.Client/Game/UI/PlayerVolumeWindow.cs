#pragma warning disable CS8600, CS8602, CS8603, CS8618
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Interstellar.Game.UI;

public class PlayerVolumeWindow : MonoBehaviour
{
    public PlayerVolumeWindow(System.IntPtr ptr) : base(ptr) { }

    public static PlayerVolumeWindow? Instance { get; private set; }

    public bool ShowWindow { get; private set; }

    private const float VMin = 0f;
    private const float VMax = 2f;
    private const float SpeakingThreshold = 0.01f;

    void Awake() => Instance = this;

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!SettingsUi.SuppressGlobalHotkeys && VoiceConfig.ChordDown(VoiceChord.PlayerVolume))
            Toggle();
    }

    public void Toggle()
    {
        var win = SettingsWindow.Instance;
        if (win == null) return;
        if (win.ShowWindow && VoiceSettingsPanel.IsOnCategory(VoiceSettingsPanel.CatVolume))
            win.Close();
        else
            win.OpenCategory(VoiceSettingsPanel.CatVolume);
    }

    public void SetPanelActive(bool active) => ShowWindow = active;

    internal static List<VoicePlayer> SnapshotPlayers()
    {
        try
        {
            var room = VoiceRoom.Current;
            if (room == null) return new List<VoicePlayer>();
            return room.AllClients
                .Where(c => c.PlayerId != byte.MaxValue)
                .OrderBy(c => c.PlayerName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception e)
        {
            InterstellarPlugin.Logger?.LogWarning("[UI] volume: " + e.Message);
            return new List<VoicePlayer>();
        }
    }

    internal static SettingsUi.PlayerVolumeRow BuildRow(
        RectTransform pane, VoicePlayer p, string displayName, float paneW, float y, float height)
    {
        string pname = p.PlayerName;
        var pc = FindPlayerControl(p.PlayerId);

        var row = new SettingsUi.PlayerVolumeRow(
            () => p.Volume,
            v =>
            {
                p.SetVolume(v);
                VoiceConfig.SetPlayerVolume(pname, v);
            },
            () => VoiceConfig.SetPlayerVolume(pname, p.Volume),
            pc, VMin, VMax,
            () => !VoiceConfig.AutoVolume)
            .Build(pane, displayName, paneW, y, height);
        row.PlayerId = p.PlayerId;
        return row;
    }

    internal static void FeedMeters(List<SettingsUi.Row> rows)
    {
        VoicePlayer[] clients;
        try
        {
            var room = VoiceRoom.Current;
            clients = room == null
                ? Array.Empty<VoicePlayer>()
                : room.AllClients.Select(c => c).ToArray();
        }
        catch
        {
            return;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] is not SettingsUi.PlayerVolumeRow row) continue;

            VoicePlayer? player = null;
            for (int j = 0; j < clients.Length; j++)
                if (clients[j].PlayerId == row.PlayerId) { player = clients[j]; break; }

            if (player == null) { row.SetLevel(0f, false); continue; }

            float level = player.Level;
            row.SetLevel(level, level > SpeakingThreshold && player.IsAudible);
        }
    }

    internal static string ResolveDisplayName(VoicePlayer p)
    {
        string displayName = "...";
        if (p.IsMapped)
        {
            foreach (var pc in PlayerControl.AllPlayerControls)
            {
                if (pc != null && pc.PlayerId == p.PlayerId)
                {
                    var data = pc.Data;
                    if (data != null && !string.IsNullOrWhiteSpace(data.PlayerName))
                        displayName = data.PlayerName;
                    break;
                }
            }
        }
        if (displayName == "..." && !string.IsNullOrWhiteSpace(p.PlayerName))
            displayName = p.PlayerName;
        return displayName;
    }

    private static PlayerControl FindPlayerControl(byte playerId)
    {
        foreach (var pc in PlayerControl.AllPlayerControls)
            if (pc != null && pc.PlayerId == playerId) return pc;
        return null;
    }
}
