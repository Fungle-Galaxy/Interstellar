using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

[HarmonyLib.HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class VoiceButtons
{
    private static readonly Vector2 CornerBase = new(30f, 72f);
    private static float _offsetY;

    private static readonly Vector2 PlateSize = new(154f, 267f);
    private static readonly Vector2 IconSize = new(89f, 78f);
    private static readonly Vector2 MicPos = new(29f, 146.5f);
    private static readonly Vector2 SpkPos = new(29f, 41.5f);

    private static GameObject? _root;
    private static Image? _micImg, _spkImg;
    private static Button? _micBtn, _spkBtn;
    private static bool _built, _hooked;
    private static int _visualKey = int.MinValue;
    private static float _scale = 1f;

    private static bool _micMuted, _speakerMuted;
    private static VoiceChannel _channel = VoiceChannel.All;
    public static bool IsSpeakerMuted => _speakerMuted;
    public static bool IsImpostorRadioOnly => _channel == VoiceChannel.Impostor;

    static void Postfix(HudManager __instance)
    {
        EnsureHooks();
        if (!_built) Build();
        Tick();
    }

    private static void EnsureHooks()
    {
        if (_hooked) return;
        _hooked = true;
        SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)((_, __) =>
        { try { Tick(); } catch { } });
    }

    private static void Build()
    {
        _built = true;
        var canvas = HudUi.EnsureCanvas();

        var root = HudUi.NewRect(canvas.transform, "VC_HotButtons");
        _root = root.gameObject;
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.pivot = Vector2.zero;
        root.sizeDelta = PlateSize;
        _scale = VoiceConfig.HotkeyButtonScale;
        _offsetY = ClampedOffset();
        root.localScale = Vector3.one * _scale;
        root.anchoredPosition = CornerBase + new Vector2(0f, _offsetY);

        var plate = LoadSprite("Interstellar.Resources.VoiceButtonsBG.png", 100f);
        if (plate != null)
        {
            var bg = HudUi.CreateImage(root, "VC_ButtonsBG", Vector2.zero, PlateSize, plate, Color.white);
            bg.raycastTarget = false;
        }

        _micImg = CreateIconButton(root, "VC_MicBtn", MicPos, CycleMic);
        _micBtn = _micImg.GetComponent<Button>();
        _spkImg = CreateIconButton(root, "VC_SpkBtn", SpkPos, ToggleSpeaker);
        _spkBtn = _spkImg.GetComponent<Button>();

        _visualKey = int.MinValue;
        RefreshVisuals();
    }

    private static Image CreateIconButton(Transform parent, string name, Vector2 pos, Action onClick)
    {
        var rt = HudUi.NewRect(parent, name);
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = Vector2.zero;
        rt.anchoredPosition = pos;
        rt.sizeDelta = IconSize;

        var img = rt.gameObject.AddComponent<Image>();
        img.preserveAspect = true;
        img.raycastTarget = true;

        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Button.Transition.SpriteSwap;
        Action handler = () => { try { onClick?.Invoke(); } catch { } };
        btn.onClick.AddListener(handler);
        return img;
    }

    private static void Tick()
    {
        if (_root == null) return;
        float s = VoiceConfig.HotkeyButtonScale;
        if (s != _scale) { _scale = s; _root.transform.localScale = Vector3.one * s; }
        float o = ClampedOffset();
        if (!Mathf.Approximately(o, _offsetY))
        {
            _offsetY = o;
            var rt = _root.GetComponent<RectTransform>();
            if (rt != null) rt.anchoredPosition = CornerBase + new Vector2(0f, o);
        }
        bool show = VoiceRoom.Current != null
            && SceneManager.GetActiveScene().name == "OnlineGame";
        if (_root.activeSelf != show) _root.SetActive(show);
        if (show) RefreshVisuals();
    }

    private static float ClampedOffset()
    {
        float max = Mathf.Max(0f,
            1080f - CornerBase.y - PlateSize.y * VoiceConfig.HotkeyButtonScale - 16f);
        return Mathf.Clamp(VoiceConfig.HotkeyButtonOffset, 0f, Mathf.Min(670f, max));
    }

    internal static void CycleMic()
    {
        bool impRadioOn = VoiceConfig.SyncedRoomSettings.ImpostorPrivateRadio;
        bool canImpMode = PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data?.Role?.IsImpostor == true && !PlayerControl.LocalPlayer.Data.IsDead && impRadioOn;
        if (!_micMuted && _channel == VoiceChannel.All) { if (canImpMode) _channel = VoiceChannel.Impostor; else _micMuted = true; }
        else if (_channel == VoiceChannel.Impostor) { _channel = VoiceChannel.All; _micMuted = true; }
        else { _micMuted = false; _channel = VoiceChannel.All; }
        ApplyMicState();
        RefreshVisuals();
    }

    internal static void ToggleSpeaker()
    {
        _speakerMuted = !_speakerMuted;
        var room = VoiceRoom.Current;
        if (room != null)
        {
            if (_speakerMuted) { room.SetMasterVolume(0f); room.SetSpeaker(null!); }
            else { room.SetSpeaker(VoiceConfig.SpeakerDevice); room.SetMasterVolume(VoiceConfig.MasterVolume); }
        }
        RefreshVisuals();
    }

    internal static void ApplyMicState() => VoiceRoom.Current?.SetMute(_micMuted, _channel == VoiceChannel.Impostor);
    internal static void ApplySpeakerState()
    {
        var room = VoiceRoom.Current;
        if (room == null) return;
        if (_speakerMuted) { room.SetMasterVolume(0f); room.SetSpeaker(null!); }
        else if (!room.HasSpeaker) { room.SetSpeaker(VoiceConfig.SpeakerDevice); room.SetMasterVolume(VoiceConfig.MasterVolume); }
    }

    static void RefreshVisuals()
    {
        if (_micImg == null || _spkImg == null) return;

        bool micOff = _micMuted;
        bool inChannel = _channel != VoiceChannel.All;
        int key = (micOff ? 1 : 0) | ((int)_channel << 1) | (_speakerMuted ? 8 : 0);
        if (key == _visualKey) return;
        _visualKey = key;

        Color channelColor = _channel == VoiceChannel.Impostor ? new Color(1f, 0.2f, 0.2f) : Color.white;
        Color micColor = micOff ? new Color(0.5f, 0.5f, 0.5f, 1f)
                       : inChannel ? channelColor
                       : Color.white;

        ApplyIcon(_micBtn, _micImg,
            LoadSprite(micOff ? "Interstellar.Resources.MicOff.png" : "Interstellar.Resources.MicOn.png", 100f),
            LoadSprite(micOff ? "Interstellar.Resources.MicOffOver.png" : "Interstellar.Resources.MicOnOver.png", 100f),
            micColor);

        ApplyIcon(_spkBtn, _spkImg,
            LoadSprite(_speakerMuted ? "Interstellar.Resources.SpeakerOff.png" : "Interstellar.Resources.SpeakerOn.png", 100f),
            LoadSprite(_speakerMuted ? "Interstellar.Resources.SpeakerOffOver.png" : "Interstellar.Resources.SpeakerOnOver.png", 100f),
            Color.white);
    }

    private static void ApplyIcon(Button? btn, Image? img, Sprite? normal, Sprite? over, Color tint)
    {
        if (img == null) return;
        img.sprite = normal;
        img.color = tint;
        if (btn == null) return;
        var st = btn.spriteState;
        st.highlightedSprite = over;
        st.pressedSprite = over;
        st.selectedSprite = over;
        btn.spriteState = st;
    }

    static readonly Dictionary<string, Sprite> _spriteCache = new();
    static Sprite? LoadSprite(string path, float ppu)
    {
        if (_spriteCache.TryGetValue(path, out var c)) return c;
        try
        {
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(path);
            if (s == null) return null;
            var t = new Texture2D(0, 0, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            using var m = new System.IO.MemoryStream(); s.CopyTo(m);
            t.LoadImage(m.ToArray(), false);
            var sp = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), ppu);
            sp.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontSaveInEditor;
            _spriteCache[path] = sp; return sp;
        }
        catch { return null; }
    }
}

public enum VoiceChannel
{
    All,
    Impostor,
}
