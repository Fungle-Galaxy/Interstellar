using HarmonyLib;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Interstellar.Patches;

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class PlayerNameSpeakingIconPatch
{
    private const float SpeakingThreshold = 0.01f;
    private const string SpeakingIconName = "VC_SpeakingIcon";
    private const string NoConnectIconName = "VC_NoConnectIcon";

    private static readonly Dictionary<byte, GameObject> SpeakingIconCache = new();
    private static readonly Dictionary<byte, GameObject> NoConnectIconCache = new();

    private static Sprite? _speakingSprite;
    private static Sprite? _noConnectSprite;

    static void Postfix()
    {
        var room = VoiceRoom.Current;
        if (room == null)
        {
            ClearAllIcons();
            return;
        }

        if (_speakingSprite == null)
            _speakingSprite = HudState.LoadSpriteFromResources(
                "Interstellar.Resources.Speaking.png", 100f);
        if (_noConnectSprite == null)
            _noConnectSprite = HudState.LoadSpriteFromResources(
                "Interstellar.Resources.NoConnect.png", 100f);

        var connectedIds = new HashSet<int>();
        foreach (var c in room.AllClients)
            if (c.PlayerId != byte.MaxValue)
                connectedIds.Add(c.ClientId);

        if (PlayerControl.LocalPlayer != null)
            connectedIds.Add(AmongUsClient.Instance?.ClientId ?? -1);

        var speakingIds = new HashSet<int>();
        foreach (var c in room.AllClients)
            if (c.PlayerId != byte.MaxValue && c.Level > SpeakingThreshold && c.IsAudible)
                speakingIds.Add(c.ClientId);

        if (PlayerControl.LocalPlayer != null
            && room.LocalMicLevel > SpeakingThreshold
            && !room.Mute)
            speakingIds.Add(AmongUsClient.Instance?.ClientId ?? -1);

        var processedIds = new HashSet<byte>();
        foreach (var pc in PlayerControl.AllPlayerControls)
        {
            if (pc == null) continue;
            byte id = pc.PlayerId;
            processedIds.Add(id);
            if (pc.cosmetics?.nameText == null) continue;

            int clientId = pc.OwnerId;

            bool isLocalPlayer = clientId == (AmongUsClient.Instance?.ClientId ?? -2);
            if (isLocalPlayer && room.Mute)
            {
                RemoveSpeakingIcon(id);
                RemoveNoConnectIcon(id);
                continue;
            }

            var nameRenderer = pc.cosmetics.nameText.GetComponent<Renderer>();
            bool nameHidden = !pc.cosmetics.nameText.gameObject.activeInHierarchy
                || (nameRenderer != null && !nameRenderer.isVisible);
            float nameAlpha = pc.cosmetics.nameText.alpha;
            float bodyAlpha = pc.cosmetics.currentBodySprite?.BodySprite?.color.a ?? 1f;
            if (nameHidden || pc.inVent || bodyAlpha < 0.01f || nameAlpha < 0.01f)
            {
                RemoveSpeakingIcon(id);
                RemoveNoConnectIcon(id);
                continue;
            }

            bool isConnected = connectedIds.Contains(clientId);
            bool isSpeaking = speakingIds.Contains(clientId)
                && VoiceConfig.SpeakDisplayPos == 0;

            if (!isConnected)
            {
                RemoveSpeakingIcon(id);
                EnsureNoConnectIcon(pc, id);
            }
            else if (isSpeaking)
            {
                RemoveNoConnectIcon(id);
                EnsureSpeakingIcon(pc, id);
            }
            else
            {
                RemoveSpeakingIcon(id);
                RemoveNoConnectIcon(id);
            }
        }

        CleanupCache(SpeakingIconCache, processedIds, RemoveSpeakingIcon);
        CleanupCache(NoConnectIconCache, processedIds, RemoveNoConnectIcon);
    }

    static void CleanupCache(Dictionary<byte, GameObject> cache, HashSet<byte> aliveIds, System.Action<byte> remove)
    {
        var toRemove = new List<byte>();
        foreach (var kv in cache)
            if (!aliveIds.Contains(kv.Key))
                toRemove.Add(kv.Key);
        foreach (var id in toRemove) remove(id);
    }

    static void EnsureSpeakingIcon(PlayerControl pc, byte playerId)
    {
        if (_speakingSprite == null) return;
        var nameParent = pc.cosmetics.nameText.transform.parent;
        if (nameParent == null) return;

        if (SpeakingIconCache.TryGetValue(playerId, out var existing))
        {
            if (existing == null || existing.transform.parent != nameParent)
            {
                if (existing != null) Object.Destroy(existing);
                SpeakingIconCache.Remove(playerId);
            }
            else { UpdateIconPosition(existing, pc); return; }
        }
        CreateIcon(pc, playerId, SpeakingIconName, _speakingSprite, SpeakingIconCache);
    }

    static void RemoveSpeakingIcon(byte playerId)
    {
        if (SpeakingIconCache.TryGetValue(playerId, out var go))
        {
            if (go != null) Object.Destroy(go);
            SpeakingIconCache.Remove(playerId);
        }
    }

    static void EnsureNoConnectIcon(PlayerControl pc, byte playerId)
    {
        if (_noConnectSprite == null) return;
        var nameParent = pc.cosmetics.nameText.transform.parent;
        if (nameParent == null) return;

        if (NoConnectIconCache.TryGetValue(playerId, out var existing))
        {
            if (existing == null || existing.transform.parent != nameParent)
            {
                if (existing != null) Object.Destroy(existing);
                NoConnectIconCache.Remove(playerId);
            }
            else { UpdateIconPosition(existing, pc); return; }
        }
        CreateIcon(pc, playerId, NoConnectIconName, _noConnectSprite, NoConnectIconCache);
    }

    static void RemoveNoConnectIcon(byte playerId)
    {
        if (NoConnectIconCache.TryGetValue(playerId, out var go))
        {
            if (go != null) Object.Destroy(go);
            NoConnectIconCache.Remove(playerId);
        }
    }

    static void CreateIcon(PlayerControl pc, byte playerId, string name, Sprite sprite, Dictionary<byte, GameObject> cache)
    {
        var nameText = pc.cosmetics.nameText;
        var go = new GameObject(name);
        go.transform.SetParent(nameText.transform.parent, false);
        go.layer = pc.gameObject.layer;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = nameText.sortingLayerID;
        sr.sortingOrder = nameText.sortingOrder;
        UpdateIconPosition(go, pc);
        cache[playerId] = go;
    }

    static void UpdateIconPosition(GameObject go, PlayerControl pc)
    {
        var nameText = pc.cosmetics.nameText;
        float offsetX = nameText.bounds.size.x / 2f + 0.4f;
        go.transform.localPosition = new Vector3(-offsetX, 0f, -1f);
        go.transform.localScale = new Vector3(0.5f, 0.5f, 1f);

        var sr = go.GetComponent<SpriteRenderer>();
        if (sr == null) return;
        sr.sortingLayerID = nameText.sortingLayerID;
        sr.sortingOrder = nameText.sortingOrder;
        sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(nameText.alpha * 0.7f));
    }

    static void ClearAllIcons()
    {
        foreach (var kv in SpeakingIconCache)
            if (kv.Value != null) Object.Destroy(kv.Value);
        SpeakingIconCache.Clear();
        foreach (var kv in NoConnectIconCache)
            if (kv.Value != null) Object.Destroy(kv.Value);
        NoConnectIconCache.Clear();
    }
}
