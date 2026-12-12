#pragma warning disable CS8602, CS8603, CS8618
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Interstellar.Game.UI;

public static class VoiceSettingsPanel
{
    private const float PanelW = 908f;
    private const float PanelH = 554f;
    private const float PanelScale = 1.3f;
    private const float RowH = 72f;
    private const float DeviceRowH = 142f;
    private const float HeaderH = 42f;
    private const float TopPad = 12f;
    private const float SmoothScrollRate = 18f;
    private const float ScrollbarMinThumbHeight = 30f;

    private static readonly string[] CategoryKeys =
    {
        "vc.cat.audio",
        "vc.cat.keybinds",
        "vc.cat.volume",
        "vc.settings.room",
        "vc.cat.connection",
        "vc.settings.advanced",
    };

    public const int CatAudio = 0;
    public const int CatKeybinds = 1;
    public const int CatVolume = 2;
    public const int CatRoom = 3;
    public const int CatConnection = 4;
    public const int CatAdvanced = 5;

    private static bool IsAndroid => Application.platform == RuntimePlatform.Android;

    private static readonly int[] CategoryMap = BuildCategoryMap();

    private static int[] BuildCategoryMap()
    {
        var map = Enumerable.Range(0, CategoryKeys.Length).ToArray();
        if (IsAndroid) map = map.Where(c => c != CatKeybinds).ToArray();
        return map;
    }

    private static SettingsUi.PanelShell? _shell;
    private static SettingsUi.CategoryRail? _rail;
    private static readonly List<SettingsUi.Row> _rows = new();
    private static SettingsUi.Row? _activeRow;
    private static float _scroll;
    private static float _scrollTarget;
    private static float _contentHeight;
    private static float _animT;
    private static int _visSignature = int.MinValue;
    private static bool _rebuildRequested;
    private static bool _speakerTestShown;
    private static RectTransform? _scrollbarRoot;
    private static RectTransform? _scrollbarThumb;
    private static Image? _scrollbarTrackImage;
    private static Image? _scrollbarThumbImage;
    private static bool _scrollbarDragging;
    private static float _scrollbarDragOffset;

    private static bool _panePending;
    private static bool _paneDragging;
    private static float _paneDownX;
    private static float _paneDownY;
    private static Vector2 _paneLastLocal;
    private static float PaneDragThreshold => Mathf.Clamp(Screen.height * 0.015f, 10f, 45f);

    private static bool ShellAlive => _shell != null && _shell.Root != null;
    private static bool _shown;
    public static bool IsOpen => ShellAlive && _shown;

    public static void Toggle()
    {
        if (_shown) Hide();
        else Show();
    }

    public static void Show()
    {
        SettingsUi.EnsureCanvas();
        SettingsUi.EnsureDriver();

        bool rebuilt = false;
        if (!ShellAlive)
        {
            Destroy();
            Build();
            rebuilt = true;
        }

        _shell!.Root.SetActive(true);
        _shell.Group.alpha = 1f;
        _shell.Group.interactable = true;
        _shell.Group.blocksRaycasts = true;
        _scroll = 0f;
        _scrollTarget = 0f;
        CancelScrollbarDrag();
        _panePending = false;
        _paneDragging = false;
        _shell.PaneRoot.anchoredPosition = Vector2.zero;
        _animT = 0f;
        _shown = true;

        ApplyPanelPresentation();
        if (!rebuilt) RebuildRows(true);

        SettingsUi.RaiseAbove(_shell.RootRect);

        SyncHosts();
    }

    public static void SelectCategory(int cat)
    {
        if (!IsOpen || _rail == null) return;
        int idx = Array.IndexOf(CategoryMap, cat);
        if (idx < 0) return;
        _rail.Select(idx);
    }

    public static bool IsOnCategory(int cat)
        => IsOpen && _rail != null && _rail.Selected >= 0
           && _rail.Selected < CategoryMap.Length
           && CategoryMap[_rail.Selected] == cat;

    private static void SyncHosts()
    {
        int cat = -1;
        if (_rail != null && _rail.Selected >= 0 && _rail.Selected < CategoryMap.Length)
            cat = CategoryMap[_rail.Selected];
        bool on = IsOpen;
        try { PlayerVolumeWindow.Instance?.SetPanelActive(on && cat == CatVolume); } catch { }
    }

    private static void Build()
    {
        _shell = new SettingsUi.PanelShell(
            "VC_SettingsPanel",
            Localization.Get("vc.settings.title"),
            PanelW,
            PanelH,
            HeaderClose);
        _rail = new SettingsUi.CategoryRail();
        _rail.Build(_shell.RailRoot, _shell.RailWidth, BuildCategoryLabels());
        _rail.OnSelect = _ =>
        {
            _rebuildRequested = false;
            SyncHosts();
            RebuildRows(true);
        };
        BuildScrollbar();
        RebuildRows(true);
    }

    private static string[] BuildCategoryLabels()
    {
        var labels = new string[CategoryMap.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int cat = CategoryMap[i];
            labels[i] = Localization.Get(CategoryKeys[cat]);
        }
        return labels;
    }

    private static void BuildScrollbar()
    {
        if (_shell == null) return;

        _scrollbarRoot = SettingsUi.Rect("SettingsScrollbar", _shell.PaneClip);
        _scrollbarRoot.Anchor(new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
        _scrollbarRoot.sizeDelta = new Vector2(18f, -16f);
        _scrollbarRoot.anchoredPosition = new Vector2(-9f, 0f);

        _scrollbarTrackImage = SettingsUi.Panel(
            "ScrollbarTrack",
            _scrollbarRoot,
            new Color32(26, 39, 55, 205),
            rounded: true,
            soft: true);
        _scrollbarTrackImage.rectTransform.Anchor(
            new Vector2(0.5f, 0f),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 0.5f));
        _scrollbarTrackImage.rectTransform.sizeDelta = new Vector2(4f, -4f);
        _scrollbarTrackImage.rectTransform.anchoredPosition = Vector2.zero;

        _scrollbarThumb = SettingsUi.Rect("ScrollbarThumbHit", _scrollbarRoot);
        _scrollbarThumb.Anchor(
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f));
        _scrollbarThumb.sizeDelta = new Vector2(18f, ScrollbarMinThumbHeight);
        _scrollbarThumb.anchoredPosition = Vector2.zero;

        _scrollbarThumbImage = SettingsUi.Panel(
            "ScrollbarThumb",
            _scrollbarThumb,
            SettingsUi.TextMuted,
            rounded: true,
            soft: true);
        _scrollbarThumbImage.rectTransform.Anchor(
            new Vector2(0.5f, 0f),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 0.5f));
        _scrollbarThumbImage.rectTransform.sizeDelta = new Vector2(7f, -2f);
        _scrollbarThumbImage.rectTransform.anchoredPosition = Vector2.zero;

        _scrollbarRoot.SetAsLastSibling();
        UpdateScrollbarVisual();
    }

    public static void Hide()
    {
        SettingsUi.RebindRow.CancelCapture();
        CancelScrollbarDrag();
        _panePending = false;
        _paneDragging = false;
        VoiceDeviceTest.StopMicTest();
        _rebuildRequested = false;
        _speakerTestShown = false;
        _shown = false;
        _animT = 0f;
        _activeRow = null;
        if (_shell != null && _shell.Root != null)
        {
            _shell.Group.alpha = 0f;
            _shell.Group.interactable = false;
            _shell.Group.blocksRaycasts = false;
            _shell.Root.SetActive(false);
        }

        SyncHosts();
    }

    private static void HeaderClose()
    {
        SettingsUi.SwallowClick();
        Hide();
    }

    public static void ForceClose()
    {
        Hide();
    }

    private static void Destroy()
    {
        SettingsUi.RebindRow.CancelCapture();
        CancelScrollbarDrag();
        _panePending = false;
        _paneDragging = false;
        VoiceDeviceTest.StopMicTest();
        _shown = false;
        if (_shell != null)
        {
            if (_shell.Root != null) Object.Destroy(_shell.Root);
            _shell = null;
        }
        _rail = null;
        _rows.Clear();
        _activeRow = null;
        _scroll = 0f;
        _scrollTarget = 0f;
        _contentHeight = 0f;
        _visSignature = int.MinValue;
        _rebuildRequested = false;
        _scrollbarRoot = null;
        _scrollbarThumb = null;
        _scrollbarTrackImage = null;
        _scrollbarThumbImage = null;

        SyncHosts();
    }

    private sealed class Entry
    {
        public string Key = "";
        public float Height = RowH;
        public bool IsHeader;
        public Func<bool> Visible = () => true;
        public Func<RectTransform, float, float, SettingsUi.Row?> Build = (_, _, _) => null;
    }

    private static readonly Func<bool> Always = () => true;

    private static List<Entry> BuildCategory(int cat)
    {
        var defs = new List<Entry>();
        if ((uint)cat >= (uint)CategoryMap.Length)
            return defs;

        switch (CategoryMap[cat])
        {
            case CatAudio: BuildAudio(defs); break;
            case CatKeybinds: BuildKeybinds(defs); break;
            case CatVolume: BuildVolume(defs); break;
            case CatRoom: BuildRoom(defs); break;
            case CatConnection: BuildConnection(defs); break;
            case CatAdvanced: BuildAdvanced(defs); break;
        }
        return defs;
    }

    private static List<Entry> CollectVisible(int cat)
    {
        var all = BuildCategory(cat);
        var list = new List<Entry>();
        for (int i = 0; i < all.Count; i++)
        {
            var e = all[i];
            if (!e.IsHeader && !e.Visible()) continue;
            list.Add(e);
        }
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (!list[i].IsHeader) break;
            list.RemoveAt(i);
        }
        return list;
    }

    private static int Signature(List<Entry> entries)
    {
        int sig = entries.Count;
        for (int i = 0; i < entries.Count; i++)
            sig = sig * 31 + entries[i].Key.GetHashCode();
        sig = sig * 31 + VoiceConfig.MicrophoneDevices.Count;
        sig = sig * 31 + VoiceConfig.SpeakerDevices.Count;
        sig = sig * 31 + Interstellar.Network.IceConfig.Version;
        return sig;
    }

    private static void RebuildRows(bool resetScroll)
    {
        if (_shell == null) return;
        SettingsUi.RebindRow.CancelCapture();
        CancelScrollbarDrag();
        for (int i = _shell.PaneRoot.childCount - 1; i >= 0; i--)
            Object.Destroy(_shell.PaneRoot.GetChild(i).gameObject);
        _rows.Clear();
        _activeRow = null;

        var visible = CollectVisible(_rail!.Selected);

        float y = -TopPad;
        for (int i = 0; i < visible.Count; i++)
        {
            var e = visible[i];
            var row = e.Build(_shell.PaneRoot, _shell.PaneWidth, y);
            if (row != null) _rows.Add(row);
            bool nextIsRow = i < visible.Count - 1 && !visible[i + 1].IsHeader;
            if (!e.IsHeader && nextIsRow)
            {
                var div = SettingsUi.Panel("Div", _shell.PaneRoot, SettingsUi.Divider, false);
                div.rectTransform.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                div.rectTransform.sizeDelta = new Vector2(-20f, 1f);
                div.rectTransform.anchoredPosition = new Vector2(0f, y - e.Height + 1f);
            }
            y -= e.Height;
        }
        _contentHeight = -y;
        _visSignature = Signature(visible);

        ApplyScroll(resetScroll);

        if (visible.Count == 0)
        {
            var empty = SettingsUi.Text("Empty", _shell.PaneRoot, T("vc.settings.noOptions"), 16f,
                SettingsUi.TextMuted, TMPro.TextAlignmentOptions.Center);
            empty.rectTransform.Anchor(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            empty.rectTransform.sizeDelta = new Vector2(0f, 40f);
            empty.rectTransform.anchoredPosition = new Vector2(0f, -30f);
        }
    }

    private static string T(string key) => Localization.Get(key);

    private static string Help(string id)
        => Localization.Get("vc.settings.help." + id);

    private static void AddSection(List<Entry> defs, string key)
    {
        string title = T(key);
        defs.Add(new Entry
        {
            Key = "##" + key,
            Height = HeaderH,
            IsHeader = true,
            Visible = Always,
            Build = (pane, paneW, y) =>
            {
                SettingsUi.SectionHeader(key, pane, title, paneW, y, HeaderH);
                return null;
            }
        });
    }

    private static void AddSlider(
        List<Entry> defs,
        string key,
        Func<float> get,
        Action<float> set,
        float min,
        float max,
        Func<float, string> fmt,
        string help,
        Func<bool>? enabled = null,
        Func<bool>? visible = null)
    {
        string label = T(key);
        defs.Add(new Entry
        {
            Key = key,
            Visible = visible ?? Always,
            Build = (pane, paneW, y) => new SettingsUi.SliderRow(
                get, set, min, max, fmt, stacked: false, enabled: enabled)
                .Build(pane, label, paneW, y, RowH, help)
        });
    }

    private static void AddToggle(
        List<Entry> defs,
        string key,
        Func<bool> get,
        Action<bool> set,
        string help,
        Func<bool>? enabled = null,
        Func<bool>? visible = null)
    {
        string label = T(key);
        defs.Add(new Entry
        {
            Key = key,
            Visible = visible ?? Always,
            Build = (pane, paneW, y) => new SettingsUi.ToggleRow(get, set, enabled)
                .Build(pane, label, paneW, y, RowH, help)
        });
    }

    private static void AddStepper(
        List<Entry> defs,
        string key,
        Func<int> get,
        Action<int> set,
        Func<int> count,
        Func<int, string> labelOf,
        string help,
        float height = RowH,
        bool fullWidthValue = false)
    {
        string label = T(key);
        defs.Add(new Entry
        {
            Key = key,
            Height = height,
            Build = (pane, paneW, y) => new SettingsUi.StepperRow(
                get, set, count, labelOf, fullWidthValue: fullWidthValue)
                .Build(pane, label, paneW, y, height, help)
        });
    }

    private static void AddAction(
        List<Entry> defs,
        string key,
        string buttonText,
        Action onClick,
        string help,
        Func<bool>? visible = null)
    {
        string label = T(key);
        defs.Add(new Entry
        {
            Key = key,
            Visible = visible ?? Always,
            Build = (pane, paneW, y) => new SettingsUi.ActionRow(onClick)
                .Build(pane, label, buttonText, paneW, y, RowH, help)
        });
    }

    private static void AddRebind(
        List<Entry> defs,
        string key,
        Func<string> getChord,
        Action<string> setChord,
        Action clear,
        string help,
        Func<bool>? visible = null)
    {
        string label = T(key);
        defs.Add(new Entry
        {
            Key = key,
            Visible = visible ?? Always,
            Build = (pane, paneW, y) => new SettingsUi.RebindRow(getChord, setChord, clear)
                .Build(pane, label, paneW, y, RowH, help)
        });
    }

    private static void AddInfo(List<Entry> defs, string key, Func<bool>? visible = null)
    {
        string message = T(key);
        defs.Add(new Entry
        {
            Key = key,
            Visible = visible ?? Always,
            Build = (pane, paneW, y) => new SettingsUi.InfoRow()
                .Build(pane, message, paneW, y, RowH)
        });
    }

    private static readonly Func<float, string> Pct =
        v => $"<color=#22D3EE>{v * 100f:0}%</color>";
    private static readonly Func<float, string> Distance =
        v => $"<color=#22D3EE>{v:F1}m</color>";

    private static void BuildAudio(List<Entry> defs)
    {
        AddSlider(defs, "vc.settings.micVolume",
            () => VoiceConfig.MicVolume,
            v => { VoiceConfig.SetMicVolume(v); VoiceRoom.Current?.SetMicVolume(v); },
            0.1f, 3f, Pct,
            Help("micVolume"));
        AddSlider(defs, "vc.settings.masterVolume",
            () => VoiceConfig.MasterVolume,
            v => { VoiceConfig.SetMasterVolume(v); VoiceRoom.Current?.SetMasterVolume(v); },
            0.1f, 3f, Pct,
            Help("masterVolume"));
        AddSection(defs, "vc.cat.devices");
        if (VoiceConfig.DeviceSelectionSupported)
        {
            defs.Add(new Entry
            {
                Key = "vc.settings.microphone",
                Height = DeviceRowH,
                Build = (pane, paneW, y) => new SettingsUi.StepperRow(
                        () => DeviceIndex(VoiceConfig.MicrophoneDevice, VoiceConfig.MicrophoneDevices),
                        SelectMicrophone,
                        () => VoiceConfig.MicrophoneDevices.Count,
                        i => DeviceLabel(VoiceConfig.MicrophoneDevices, i),
                        fullWidthValue: true)
                    .Build(pane, T("vc.settings.microphone"), paneW, y, DeviceRowH,
                        Help("microphone"))
            });

            defs.Add(new Entry
            {
                Key = "vc.settings.speaker",
                Height = DeviceRowH,
                Build = (pane, paneW, y) => new SettingsUi.StepperRow(
                        () => DeviceIndex(VoiceConfig.SpeakerDevice, VoiceConfig.SpeakerDevices),
                        SelectSpeaker,
                        () => VoiceConfig.SpeakerDevices.Count,
                        i => DeviceLabel(VoiceConfig.SpeakerDevices, i),
                        fullWidthValue: true)
                    .Build(pane, T("vc.settings.speaker"), paneW, y, DeviceRowH,
                        Help("speaker"))
            });

            defs.Add(new Entry
            {
                Key = "vc.settings.micLevel",
                Build = (pane, paneW, y) => new SettingsUi.MeterRow(
                        () => VoiceDeviceTest.MicLevel,
                        v => $"<color=#22D3EE>{v * 100f:0}%</color>")
                    .Build(pane, T("vc.settings.micLevel"), paneW, y, RowH,
                        Help("micLevel"))
            });

            defs.Add(new Entry
            {
                Key = "vc.settings.micTest",
                Visible = () => !VoiceDeviceTest.RoomOwnsMicrophone,
                Build = (pane, paneW, y) => new SettingsUi.ActionRow(
                        () => { VoiceDeviceTest.ToggleMicTest(); _rebuildRequested = true; })
                    .Build(pane, T("vc.settings.micTest"),
                        VoiceDeviceTest.MicRunning
                            ? T("vc.settings.testStop")
                            : T("vc.settings.testStart"),
                        paneW, y, RowH,
                        Help("micTest"))
            });

            defs.Add(new Entry
            {
                Key = "vc.settings.speakerTest",
                Build = (pane, paneW, y) => new SettingsUi.ActionRow(
                        () => VoiceDeviceTest.PlaySpeakerTone())
                    .Build(pane, T("vc.settings.speakerTest"),
                        VoiceDeviceTest.SpeakerPlaying
                            ? T("vc.settings.testPlaying")
                            : T("vc.settings.testPlay"),
                        paneW, y, RowH,
                        Help("speakerTest"))
            });
        }
        else
        {
            AddInfo(defs, "vc.settings.noDeviceSupport");
        }
    }

    private static int DeviceIndex(string current, List<string> devices)
        => Mathf.Max(0, devices.IndexOf(current ?? ""));

    private static string DeviceLabel(List<string> devices, int i)
    {
        if (devices.Count == 0) return "--";
        string name = devices[Mathf.Clamp(i, 0, devices.Count - 1)];
        return string.IsNullOrEmpty(name) ? T("vc.settings.defaultDevice") : name;
    }

    private static void SelectMicrophone(int i)
    {
        var devices = VoiceConfig.MicrophoneDevices;
        if (devices.Count == 0) return;
        string name = devices[Mathf.Clamp(i, 0, devices.Count - 1)];
        VoiceConfig.SetMicrophoneDevice(name);
        VoiceRoom.Current?.SetMicrophone(name);
    }

    private static void SelectSpeaker(int i)
    {
        var devices = VoiceConfig.SpeakerDevices;
        if (devices.Count == 0) return;
        string name = devices[Mathf.Clamp(i, 0, devices.Count - 1)];
        VoiceConfig.SetSpeakerDevice(name);
        VoiceRoom.Current?.SetSpeaker(name);
    }

    private static bool IsHost
    {
        get
        {
            try
            {
                var inst = AmongUsClient.Instance;
                if (inst != null)
                    return inst.AmHost && inst.GameState == InnerNet.InnerNetClient.GameStates.Joined;
            }
            catch { }
            return false;
        }
    }

    private static void RoomChanged()
    {
        VoiceConfig.ApplyLocalHostSettingsToSynced();
        HudState.MarkRoomSettingsDirty();
    }

    private static void AddHostToggle(
        List<Entry> defs,
        string key,
        Func<bool> get,
        Action<bool> set,
        string help)
        => AddToggle(defs, key, get,
            v => { set(v); RoomChanged(); },
            help,
            enabled: () => IsHost);

    private static void BuildKeybinds(List<Entry> defs)
    {
        AddSection(defs, "vc.settings.keybinds.windows");

        AddRebind(defs, "vc.settings.keybinds.settings",
            () => VoiceConfig.GetChord(VoiceChord.SettingsPanel),
            v => VoiceConfig.SetChord(VoiceChord.SettingsPanel, v),
            () => VoiceConfig.ClearChord(VoiceChord.SettingsPanel),
            Help("keybinds.settings"));
        AddRebind(defs, "vc.settings.keybinds.playerVolume",
            () => VoiceConfig.GetChord(VoiceChord.PlayerVolume),
            v => VoiceConfig.SetChord(VoiceChord.PlayerVolume, v),
            () => VoiceConfig.ClearChord(VoiceChord.PlayerVolume),
            Help("keybinds.playerVolume"));
        AddSection(defs, "vc.settings.keybinds.quickActions");

        AddRebind(defs, "vc.settings.keybinds.cycleMic",
            () => VoiceConfig.GetChord(VoiceChord.CycleMic),
            v => VoiceConfig.SetChord(VoiceChord.CycleMic, v),
            () => VoiceConfig.ClearChord(VoiceChord.CycleMic),
            Help("keybinds.cycleMic"));
        AddRebind(defs, "vc.settings.keybinds.toggleSpeaker",
            () => VoiceConfig.GetChord(VoiceChord.ToggleSpeaker),
            v => VoiceConfig.SetChord(VoiceChord.ToggleSpeaker, v),
            () => VoiceConfig.ClearChord(VoiceChord.ToggleSpeaker),
            Help("keybinds.toggleSpeaker"));
    }

    private static void BuildVolume(List<Entry> defs)
    {
        AddToggle(defs, "vc.player.autoVolume",
            () => VoiceConfig.AutoVolume,
            v =>
            {
                VoiceConfig.AutoVolume = v;
                if (!v)
                {
                    try
                    {
                        foreach (var p in PlayerVolumeWindow.SnapshotPlayers())
                            VoiceConfig.SetPlayerVolume(p.PlayerName, p.Volume);
                    }
                    catch { }
                }
            },
            Help("playerAutoVolume"));
        var players = PlayerVolumeWindow.SnapshotPlayers();
        if (players.Count == 0)
        {
            bool inRoom = false;
            try { inRoom = VoiceRoom.Current != null; } catch { }
            if (inRoom)
                AddInfo(defs, "vc.playerVolume.noPlayers");
            else
                AddInfo(defs, "vc.playerVolume.noRoom");
            return;
        }

        for (int i = 0; i < players.Count; i++)
        {
            VoicePlayer p = players[i];
            string displayName = PlayerVolumeWindow.ResolveDisplayName(p);
            defs.Add(new Entry
            {
                Key = $"vol.{p.ClientId}.{p.PlayerId}.{displayName}",
                Build = (pane, paneW, y) =>
                    PlayerVolumeWindow.BuildRow(pane, p, displayName, paneW, y, RowH)
            });
        }
    }

    private static void BuildRoom(List<Entry> defs)
    {
        AddSection(defs, "vc.settings.room");

        AddSlider(defs, "vc.settings.maxChatDistance",
            () => VoiceConfig.HostMaxChatDistance,
            v => { VoiceConfig.SetHostMaxChatDistance(v); RoomChanged(); },
            1.5f, 20f, Distance,
            Help("maxChatDistance"),
            enabled: () => IsHost);

        AddHostToggle(defs, "vc.settings.wallsBlockSound",
            () => VoiceConfig.HostWallsBlockSound, v => VoiceConfig.SetHostWallsBlockSound(v),
            Help("wallsBlockSound"));
        AddHostToggle(defs, "vc.settings.onlyHearInSight",
            () => VoiceConfig.HostOnlyHearInSight, v => VoiceConfig.SetHostOnlyHearInSight(v),
            Help("onlyHearInSight"));
        AddHostToggle(defs, "vc.settings.impostorHearGhosts",
            () => VoiceConfig.HostImpostorHearGhosts, v => VoiceConfig.SetHostImpostorHearGhosts(v),
            Help("impostorHearGhosts"));
        AddHostToggle(defs, "vc.settings.onlyGhostsCanTalk",
            () => VoiceConfig.HostOnlyGhostsCanTalk, v => VoiceConfig.SetHostOnlyGhostsCanTalk(v),
            Help("onlyGhostsCanTalk"));
        AddHostToggle(defs, "vc.settings.hearInVent",
            () => VoiceConfig.HostHearInVent, v => VoiceConfig.SetHostHearInVent(v),
            Help("hearInVent"));
        AddHostToggle(defs, "vc.settings.hearVentPlayers",
            () => VoiceConfig.HostHearVentPlayers, v => VoiceConfig.SetHostHearVentPlayers(v),
            Help("hearVentPlayers"));
        AddHostToggle(defs, "vc.settings.ventPrivateChat",
            () => VoiceConfig.HostVentPrivateChat, v => VoiceConfig.SetHostVentPrivateChat(v),
            Help("ventPrivateChat"));
        AddHostToggle(defs, "vc.settings.commsSabotageMutes",
            () => VoiceConfig.HostCommsSabDisables, v => VoiceConfig.SetHostCommsSabDisables(v),
            Help("commsSabotageMutes"));
        AddHostToggle(defs, "vc.settings.cameraCanHear",
            () => VoiceConfig.HostCameraCanHear, v => VoiceConfig.SetHostCameraCanHear(v),
            Help("cameraCanHear"));
        AddHostToggle(defs, "vc.settings.impostorPrivateRadio",
            () => VoiceConfig.HostImpostorPrivateRadio, v => VoiceConfig.SetHostImpostorPrivateRadio(v),
            Help("impostorPrivateRadio"));
        AddHostToggle(defs, "vc.settings.onlyMeetingOrLobby",
            () => VoiceConfig.HostOnlyMeetingOrLobby, v => VoiceConfig.SetHostOnlyMeetingOrLobby(v),
            Help("onlyMeetingOrLobby"));
    }

    private static void BuildConnection(List<Entry> defs)
    {

        AddToggle(defs, "vc.settings.natFix",
            () => VoiceConfig.NatFix || Interstellar.Network.IceConfig.ForceRelayOnly,
            v =>
            {
                VoiceConfig.NatFix = v;
                VoiceRoom.Current?.RestartTransport("NAT fix " + (v ? "on" : "off"));
            },
            Help("natFix"));
        AddStepper(defs, "vc.settings.turnRegion",
            TurnRegionIndex,
            OnTurnRegionSelected,
            () => RegionOptions().Length,
            i => RegionOptions()[Mathf.Clamp(i, 0, RegionOptions().Length - 1)],
            Help("turnRegion"));
        AddAction(defs, "vc.settings.refreshConn",
            T("vc.settings.refreshConnBtn"),
            () => VoiceRoom.Current?.RestartTransport("manual refresh"),
            Help("refreshConn"));
    }

    private static string[] RegionOptions()
    {
        var regions = Interstellar.Network.IceConfig.Regions;
        var opts = new string[regions.Count + 1];
        opts[0] = T("vc.settings.turnRegion.auto");
        for (int i = 0; i < regions.Count; i++)
            opts[i + 1] = regions[i];
        return opts;
    }

    private static int TurnRegionIndex()
    {
        string cur = VoiceConfig.TurnRegion;
        if (string.IsNullOrEmpty(cur)) return 0;
        var opts = RegionOptions();
        for (int i = 1; i < opts.Length; i++)
            if (string.Equals(opts[i], cur, StringComparison.OrdinalIgnoreCase)) return i;
        return 0;
    }

    private static void OnTurnRegionSelected(int idx)
    {
        var opts = RegionOptions();
        int i = Mathf.Clamp(idx, 0, opts.Length - 1);
        string value = i <= 0 ? "" : opts[i];
        if (value == VoiceConfig.TurnRegion) return;
        VoiceConfig.TurnRegion = value;
        _rebuildRequested = true;
        VoiceRoom.Current?.RestartTransport("TURN region " + (value.Length == 0 ? "auto" : value));
    }

    private static void BuildAdvanced(List<Entry> defs)
    {
        AddToggle(defs, "vc.settings.noiseSuppression",
            () => VoiceConfig.NoiseSuppression,
            v =>
            {
                VoiceConfig.NoiseSuppression = v;
                if (IsAndroid) VoiceRoom.Current?.SetMicrophone("");
            },
            Help("noiseSuppression"));
        AddToggle(defs, "vc.settings.echoCancellation",
            () => VoiceConfig.EchoCancellation,
            v =>
            {
                VoiceConfig.EchoCancellation = v;
                if (IsAndroid) VoiceRoom.Current?.SetMicrophone("");
            },
            Help("echoCancellation"));
        AddToggle(defs, "vc.settings.vad",
            () => VoiceConfig.VADEnabled,
            v => VoiceConfig.VADEnabled = v,
            Help("vad"));
        AddToggle(defs, "vc.settings.androidDeviceAudio",
            () => VoiceConfig.AndroidDeviceAudio,
            v =>
            {
                VoiceConfig.AndroidDeviceAudio = v;
                VoiceRoom.Current?.SetMicrophone("");
            },
            Help("androidDeviceAudio"),
            visible: () => IsAndroid && AndroidJniRef.Available);

        AddToggle(defs, "vc.settings.androidDeviceAgc",
            () => VoiceConfig.AndroidDeviceAgc,
            v =>
            {
                VoiceConfig.AndroidDeviceAgc = v;
                VoiceRoom.Current?.SetMicrophone("");
            },
            Help("androidDeviceAgc"),
            enabled: () => VoiceConfig.AndroidDeviceAudio,
            visible: () => IsAndroid && AndroidJniRef.Available);

        AddToggle(defs, "vc.settings.androidFilterPlayback",
            () => VoiceConfig.AndroidFilterPlayback,
            v =>
            {
                VoiceConfig.AndroidFilterPlayback = v;
                VoiceRoom.Current?.SetSpeaker("");
            },
            Help("androidFilterPlayback"),
            visible: () => IsAndroid);

        AddSlider(defs, "vc.settings.buttonSize",
            () => VoiceConfig.HotkeyButtonScale,
            v => VoiceConfig.HotkeyButtonScale = v,
            0.5f, 2f,
            v => $"<color=#22D3EE>{v:F2}x</color>",
            Help("buttonSize"));
        AddSlider(defs, "vc.settings.buttonOffsetY",
            () => VoiceConfig.HotkeyButtonOffset,
            v => VoiceConfig.HotkeyButtonOffset = v,
            0f, 670f,
            v => $"<color=#22D3EE>{Mathf.RoundToInt(v)}px</color>",
            Help("buttonOffsetY"));
        AddStepper(defs, "vc.settings.speakPos",
            () => VoiceConfig.SpeakDisplayPos,
            v => VoiceConfig.SpeakDisplayPos = Mathf.Clamp(v, 0, 4),
            () => 5,
            i => SpeakPosLabel(Mathf.Clamp(i, 0, 4)),
            Help("speakPos"));
        AddSlider(defs, "vc.settings.bufferDelay",
            () => VoiceConfig.SpeakerBufferMs,
            v =>
            {
                VoiceConfig.SpeakerBufferMs = Mathf.RoundToInt(v / 10f) * 10;
                VoiceRoom.Current?.ApplySpeakerBuffer();
            },
            40f, 400f,
            v => $"<color=#22D3EE>{Mathf.RoundToInt(v)}ms</color>",
            Help("bufferDelay"));
    }

    private static readonly string[] SpeakPosKeys =
    {
        "vc.settings.speakPos.name", "vc.settings.speakPos.left", "vc.settings.speakPos.right",
        "vc.settings.speakPos.top", "vc.settings.speakPos.bottom",
    };
    private static string SpeakPosLabel(int i) => T(SpeakPosKeys[i]);

    public static void Tick()
    {
        if (_shell == null) return;
        if (_shell.Root == null) { Destroy(); return; }
        if (!_shown) return;

        if (!SettingsUi.IsCapturingKey && Input.GetKeyDown(KeyCode.Escape))
        {
            SettingsUi.SwallowClick();
            Hide();
            return;
        }

        float dt = Mathf.Max(0f, Time.unscaledDeltaTime);
        if (_animT < 1f)
            _animT = Mathf.Min(1f, _animT + dt / 0.22f);
        ApplyPanelPresentation();

        _shell.TickHeader();
        if (_shell == null || !_shown) return;
        _rail!.Tick();
        bool scrollbarOwnsPointer = HandleScrollInput();
        UpdateSmoothScroll(dt);
        HandleInput(scrollbarOwnsPointer);
        for (int i = 0; i < _rows.Count; i++) _rows[i].Tick(dt);

        if (IsOnCategory(CatVolume)) PlayerVolumeWindow.FeedMeters(_rows);

        if (_rebuildRequested)
        {
            _rebuildRequested = false;
            RebuildRows(false);
            return;
        }

        if (_speakerTestShown != VoiceDeviceTest.SpeakerPlaying)
        {
            _speakerTestShown = VoiceDeviceTest.SpeakerPlaying;
            _rebuildRequested = true;
        }

        if (Time.frameCount % 20 == 0) RefreshVisibilityIfChanged();
    }

    private static void RefreshVisibilityIfChanged()
    {
        if (_rail == null) return;
        if (_activeRow != null) return;
        var visible = CollectVisible(_rail.Selected);
        if (Signature(visible) == _visSignature) return;
        RebuildRows(false);
    }

    private static void ApplyPanelPresentation()
    {
        if (_shell == null) return;
        float scale = PanelScale * SettingsUi.AppearScale(_animT);
        _shell.RootRect.localScale = new Vector3(scale, scale, 1f);
        _shell.Group.alpha = Mathf.Clamp01(_animT / 0.6f);
    }

    private static void ApplyScroll(bool reset)
    {
        float maxScroll = MaxScroll();
        if (reset)
        {
            _scroll = 0f;
            _scrollTarget = 0f;
        }
        else
        {
            _scroll = Mathf.Clamp(_scroll, 0f, maxScroll);
            _scrollTarget = Mathf.Clamp(_scrollTarget, 0f, maxScroll);
        }
        _shell!.PaneRoot.anchoredPosition = new Vector2(0f, _scroll);
        UpdateScrollbarVisual();
    }

    private static float ViewHeight()
        => _shell != null ? _shell.PaneHeight - 24f : 0f;

    private static float MaxScroll()
        => VoiceSettingsScrollPolicy.MaxScroll(_contentHeight, ViewHeight());

    private static bool HandleScrollInput()
    {
        if (_shell == null)
        {
            _panePending = false;
            _paneDragging = false;
            CancelScrollbarDrag();
            return false;
        }

        bool scrollbarLive = _scrollbarRoot != null && _scrollbarRoot.gameObject.activeSelf;
        if (!scrollbarLive)
            CancelScrollbarDrag();

        if (scrollbarLive && _scrollbarDragging)
        {
            if (!Input.GetMouseButton(0))
            {
                CancelScrollbarDrag();
                return false;
            }
            if (TryGetScrollbarPointerFromTop(out float pointerFromTop))
                SetScrollFromThumbTop(pointerFromTop - _scrollbarDragOffset, snap: true);
            return true;
        }

        bool inputBusy = _activeRow != null || SettingsUi.IsCapturingKey;
        if (inputBusy)
            _scrollTarget = _scroll;
        if (scrollbarLive && _scrollbarRoot != null && !inputBusy
            && Input.GetMouseButtonDown(0) && SettingsUi.Contains(_scrollbarRoot))
        {
            if (!TryGetScrollbarPointerFromTop(out float pointerFromTop)) return true;
            float thumbTop = _scrollbarThumb != null ? -_scrollbarThumb.anchoredPosition.y : 0f;
            if (_scrollbarThumb != null && SettingsUi.Contains(_scrollbarThumb))
            {
                _scrollbarDragging = true;
                _scrollbarDragOffset = pointerFromTop - thumbTop;
            }
            else
            {
                float thumbHeight = _scrollbarThumb != null
                    ? _scrollbarThumb.rect.height
                    : ScrollbarMinThumbHeight;
                SetScrollFromThumbTop(pointerFromTop - thumbHeight * 0.5f, snap: false);
            }
            return true;
        }

        if (HandlePaneDrag(inputBusy))
            return true;

        if (!inputBusy && SettingsUi.Contains(_shell.PaneClip))
        {
            if (Input.GetMouseButtonDown(0))
                _scrollTarget = _scroll;
            float delta = Input.mouseScrollDelta.y;
            if (Mathf.Abs(delta) > 0.01f)
                _scrollTarget = Mathf.Clamp(_scrollTarget - delta * RowH, 0f, MaxScroll());
        }
        return false;
    }

    private static bool HandlePaneDrag(bool inputBusy)
    {
        if (_shell == null)
        {
            _panePending = false;
            _paneDragging = false;
            return false;
        }

        if (_paneDragging)
        {
            if (!Input.GetMouseButton(0))
            {
                _paneDragging = false;
                return false;
            }
            if (SettingsUi.LocalPoint(_shell!.PaneClip, out var local))
            {
                float dy = local.y - _paneLastLocal.y;
                _paneLastLocal = local;
                _scrollTarget = Mathf.Clamp(_scrollTarget + dy, 0f, MaxScroll());
                _scroll = _scrollTarget;
            }
            return true;
        }

        if (_panePending)
        {
            if (!Input.GetMouseButton(0))
            {
                _panePending = false;
                DispatchPressToRows();
                return true;
            }
            float dx = Input.mousePosition.x - _paneDownX;
            float dy = Input.mousePosition.y - _paneDownY;
            float threshold = PaneDragThreshold;
            if (Mathf.Abs(dy) > threshold && Mathf.Abs(dy) >= Mathf.Abs(dx))
            {
                _panePending = false;
                _paneDragging = true;
                if (SettingsUi.LocalPoint(_shell.PaneClip, out var start))
                    _paneLastLocal = start;
                return true;
            }
            if (Mathf.Abs(dx) > threshold)
            {
                _panePending = false;
                DispatchPressToRows();
                return true;
            }
            return true;
        }

        if (!inputBusy && MaxScroll() > 0.5f
            && Input.GetMouseButtonDown(0) && SettingsUi.Contains(_shell.PaneClip))
        {
            _panePending = true;
            _paneDownX = Input.mousePosition.x;
            _paneDownY = Input.mousePosition.y;
            _scrollTarget = _scroll;
            return true;
        }
        return false;
    }

    private static void DispatchPressToRows()
    {
        if (_shell == null || !SettingsUi.Contains(_shell.PaneClip)) return;
        for (int i = 0; i < _rows.Count; i++) _rows[i].OnMouseDown();
        _activeRow = FindDragging();
    }

    private static bool TryGetScrollbarPointerFromTop(out float pointerFromTop)
    {
        pointerFromTop = 0f;
        if (_scrollbarRoot == null || !SettingsUi.LocalPoint(_scrollbarRoot, out var local))
            return false;
        pointerFromTop = _scrollbarRoot.rect.yMax - local.y;
        return true;
    }

    private static void SetScrollFromThumbTop(float thumbTop, bool snap)
    {
        if (_scrollbarRoot == null || _scrollbarThumb == null) return;
        _scrollTarget = VoiceSettingsScrollPolicy.ScrollFromThumbTop(
            thumbTop,
            MaxScroll(),
            _scrollbarRoot.rect.height,
            _scrollbarThumb.rect.height);
        if (!snap) return;
        _scroll = _scrollTarget;
        if (_shell != null)
            _shell.PaneRoot.anchoredPosition = new Vector2(0f, _scroll);
        UpdateScrollbarVisual();
    }

    private static void UpdateSmoothScroll(float unscaledDeltaTime)
    {
        if (_shell == null) return;
        float maxScroll = MaxScroll();
        _scrollTarget = VoiceSettingsScrollPolicy.Clamp(_scrollTarget, maxScroll);
        _scroll = VoiceSettingsScrollPolicy.Clamp(_scroll, maxScroll);

        if (!_scrollbarDragging && !_paneDragging)
            _scroll = VoiceSettingsScrollPolicy.Advance(
                _scroll,
                _scrollTarget,
                SmoothScrollRate,
                unscaledDeltaTime);

        _shell.PaneRoot.anchoredPosition = new Vector2(0f, _scroll);
        UpdateScrollbarVisual();
    }

    private static void UpdateScrollbarVisual()
    {
        if (_scrollbarRoot == null || _scrollbarThumb == null) return;
        float maxScroll = MaxScroll();
        bool visible = maxScroll > 0.5f;
        if (_scrollbarRoot.gameObject.activeSelf != visible)
            _scrollbarRoot.gameObject.SetActive(visible);
        if (!visible)
        {
            CancelScrollbarDrag();
            return;
        }

        float trackHeight = Mathf.Max(1f, _scrollbarRoot.rect.height);
        float viewHeight = Mathf.Max(1f, ViewHeight());
        float thumbHeight = VoiceSettingsScrollPolicy.ThumbHeight(
            trackHeight,
            viewHeight,
            _contentHeight,
            ScrollbarMinThumbHeight);
        _scrollbarThumb.sizeDelta = new Vector2(18f, thumbHeight);
        float thumbTop = VoiceSettingsScrollPolicy.ThumbTopFromScroll(
            _scroll,
            maxScroll,
            trackHeight,
            thumbHeight);
        _scrollbarThumb.anchoredPosition = new Vector2(0f, -thumbTop);

        bool hover = SettingsUi.Contains(_scrollbarThumb) || SettingsUi.Contains(_scrollbarRoot);
        if (_scrollbarThumbImage != null)
        {
            Color target = _scrollbarDragging
                ? SettingsUi.Accent
                : hover ? SettingsUi.TextPrimary : SettingsUi.TextMuted;
            _scrollbarThumbImage.color = Color.Lerp(_scrollbarThumbImage.color, target, 0.24f);
        }
        if (_scrollbarTrackImage != null)
        {
            Color target = hover
                ? new Color32(38, 58, 78, 225)
                : new Color32(26, 39, 55, 205);
            _scrollbarTrackImage.color = Color.Lerp(_scrollbarTrackImage.color, target, 0.20f);
        }
    }

    private static void CancelScrollbarDrag()
    {
        _scrollbarDragging = false;
        _scrollbarDragOffset = 0f;
    }

    private static void HandleInput(bool pointerConsumed)
    {
        if (!Input.GetMouseButton(0))
        {
            if (_activeRow != null) { _activeRow.OnMouseUp(); _activeRow = null; }
            return;
        }
        if (Input.GetMouseButtonDown(0))
        {
            if (pointerConsumed) return;
            if (_shell == null || !SettingsUi.Contains(_shell.PaneClip)) return;
            for (int i = 0; i < _rows.Count; i++) _rows[i].OnMouseDown();
            _activeRow = FindDragging();
        }
        else if (_activeRow != null)
        {
            _activeRow.OnMouseDrag();
        }
    }

    private static SettingsUi.Row? FindDragging()
    {
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i].IsDragging) return _rows[i];
        return null;
    }
}

internal static class VoiceSettingsScrollPolicy
{
    internal static float MaxScroll(float contentHeight, float viewHeight)
        => Math.Max(0f, Sanitize(contentHeight) - Sanitize(viewHeight));

    internal static float Clamp(float value, float maxScroll)
        => Math.Clamp(Sanitize(value), 0f, Math.Max(0f, Sanitize(maxScroll)));

    internal static float Advance(float current, float target, float rate, float deltaTime)
    {
        current = Sanitize(current);
        target = Sanitize(target);
        rate = Math.Max(0f, Sanitize(rate));
        deltaTime = Math.Max(0f, Sanitize(deltaTime));
        if (rate <= 0f || deltaTime <= 0f) return current;
        float blend = 1f - MathF.Exp(-rate * deltaTime);
        float next = current + (target - current) * blend;
        return MathF.Abs(next - target) < 0.05f ? target : next;
    }

    internal static float ThumbHeight(
        float trackHeight,
        float viewHeight,
        float contentHeight,
        float minimumThumbHeight)
    {
        trackHeight = Math.Max(0f, Sanitize(trackHeight));
        viewHeight = Math.Max(1f, Sanitize(viewHeight));
        contentHeight = Math.Max(viewHeight, Sanitize(contentHeight));
        minimumThumbHeight = Math.Clamp(Sanitize(minimumThumbHeight), 0f, trackHeight);
        return Math.Clamp(trackHeight * viewHeight / contentHeight, minimumThumbHeight, trackHeight);
    }

    internal static float ThumbTopFromScroll(
        float scroll,
        float maxScroll,
        float trackHeight,
        float thumbHeight)
    {
        float travel = Math.Max(0f, Sanitize(trackHeight) - Sanitize(thumbHeight));
        maxScroll = Math.Max(0f, Sanitize(maxScroll));
        if (travel <= 0f || maxScroll <= 0f) return 0f;
        return travel * Clamp(scroll, maxScroll) / maxScroll;
    }

    internal static float ScrollFromThumbTop(
        float thumbTop,
        float maxScroll,
        float trackHeight,
        float thumbHeight)
    {
        float travel = Math.Max(0f, Sanitize(trackHeight) - Sanitize(thumbHeight));
        maxScroll = Math.Max(0f, Sanitize(maxScroll));
        if (travel <= 0f || maxScroll <= 0f) return 0f;
        return maxScroll * Math.Clamp(Sanitize(thumbTop) / travel, 0f, 1f);
    }

    private static float Sanitize(float value)
        => float.IsFinite(value) ? value : 0f;
}
