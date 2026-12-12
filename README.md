# Interstellar

## 1. Project Overview

Interstellar is the first standalone voice plugin for **Among Us** loaded through **BepInEx 6 (IL2CPP)**. It adds real-time proximity voice to the game itself instead of asking players to run a separate voice client.

Interstellar was created to make voice chat feel like part of Among Us: the voice state follows the game (lobby, tasks, vents, meetings, ghosts, impostor radio), and the plugin uses the game's existing BepInEx installation. Audio is carried as Opus over UDP, protected with AES-256-GCM. Peers try a direct P2P path first and fall back to a TURN relay when a direct path cannot be established.

**Current limitations**

- Latency, echo cancellation and noise suppression are still maturing. The experience is not yet at the level of a dedicated voice application.
- Audio quality depends on the phone, headset, network and platform. Android in particular varies a lot between devices.
- Linux support is not officially verified.
- Echo on speaker playback is still limited by the device's own acoustic echo canceller. Headphones remain the most reliable solution.

**Advantages over CrewLink and BetterCrewLink**

- **Runs as part of Among Us.** Interstellar is loaded by BepInEx inside the game, so it shares the game's lifecycle, input, scene state and HUD. There is no second application to start, focus or keep in sync.
- **Much lower resource usage.** A separate TypeScript/Electron voice client carries its own runtime, UI process and audio stack. Interstellar adds only the plugin and its audio graph to the game process.
- **One control plane.** The client connects to a single configured signalling server. There is no server picker and no public lobby directory.
- **Game-aware audio.** Proximity, walls, vents, meetings, ghosts and impostor radio are decided by the plugin, not by an external overlay.

### What it does

- Real-time proximity voice with configurable hearing distance.
- Host-controlled room rules: walls, line of sight, vents, meetings, ghosts and impostor radio.
- P2P UDP with STUN hole punching.
- Automatic TURN fallback when a direct path fails.
- Optional NAT fix that relays every peer through TURN from the start.
- Short-lived TURN credentials issued by the control plane.
- In-game settings UI, player volume list and rebindable hotkeys.
- No public lobby: rooms are joined by the Among Us game code, not by a lobby browser.

### Build and install

**Requirements**

- Among Us with BepInEx 6 (IL2CPP, .NET 6).
- .NET 6 SDK for building.
- A microphone and speakers or headphones.

**Build the plugin**

```bash
dotnet build Interstellar.Client/Interstellar.Client.csproj -c Release
```

The build embeds NAudio and Concentus, so the output is a single self-contained plugin DLL:

```text
Interstellar.Client/bin/Release/net6.0/Interstellar.Client.dll
```

**Install**

- **Windows:** copy `Interstellar.Client.dll` into `BepInEx/plugins/`.
- **Starlight (Android):** install through the Starlight mod page: [Interstellar Voice Chat on Starlight](https://starlight.allofus.dev/mods/com.interstellar.voice).
- **Linux:** not officially tested; the Windows plugin may work under a compatible BepInEx 6 IL2CPP setup, but this is not supported yet.

### Client architecture

```text
Interstellar.Client/
├── InterstellarPlugin.cs  plugin entry point
├── SceneHook.cs           scene hook
├── RoomUpdateDriver.cs    room lifecycle driver
├── Game/                  Among Us integration, configuration and HUD state
│   └── UI/                settings window, HUD widgets and shared UI toolkit
├── Voice/                 voice connection, room facade, microphone, speaker and players
├── Audio/                 mixer, routing graph and endpoint
│   ├── Dsp/               jitter buffer, resampling and audio preprocessor
│   └── Routing/           audio nodes, routers, meters and filters
├── Network/               signalling socket, ICE configuration and connection status
│   ├── P2P/               hole punching, sessions, STUN and crypto
│   └── Turn/              TURN allocation and relay client
├── Patches/               Harmony patches for menus, HUD and input
├── Android/               Android capture, playback and Starlight bridge
└── Resources/             embedded sprites and locales
```

The client uses one direction per layer: UI and game integration call into `Voice`; `Voice` owns a `VoiceConnection` and an `AudioManager`; `Network` only transports signalling and media packets; `Audio` never references Among Us UI types.


## 2. Supported Platforms

| Platform | Status | Notes |
| --- | --- | --- |
| **Windows** | Supported | BepInEx 6 (IL2CPP, .NET 6). Primary development and test platform. |
| **Starlight (Android)** | Supported | Install from the [Starlight mod page](https://starlight.allofus.dev/mods/com.interstellar.voice). Clicking the link opens the Starlight page directly. |
| **Linux** | Unclear | Not officially tested. A compatible BepInEx 6 IL2CPP setup may work, but there is no support commitment. |
| **Standalone Android** | Not supported | Android is supported through Starlight only. A plain BepInEx Android install is not a supported target. |

The **voice server** runs on Cloudflare Workers + Durable Objects and does not depend on the player's platform. The TURN relay is a separate UDP service and can run anywhere with a public IP.

## 3. Contributors

Thanks to every developer, translator, tester and community member who helped this project.

**Core acknowledgement**

- **Nebula (by Daily1016)** — provided the inspiration for the plugin and part of the original code base.

**Community and infrastructure**

- **FangkuaiYa** — provides the TURN node in Beijing, China.
- **BetterCrewLink community** — provides the TURN node in Germany.
- Everyone who reported bugs, tested Android builds, translated strings or contributed code.

**Third-party projects**

- [NAudio](https://github.com/naudio/NAudio) — Windows audio I/O.
- [Concentus](https://github.com/lostromb/concentus) — .NET Opus codec.
- [BetterCrewLink](https://github.com/OhMyGuus/BetterCrewLink) — voice protocol reference.

**TURN server contributions**

If you want to provide a TURN server for Interstellar, contact **2683748223@qq.com**.


## 4. Server Architecture

Interstellar's control plane is a **TypeScript** service running on **Cloudflare Workers + Durable Objects**. It handles room creation/join, roster updates, VAD forwarding, P2P signalling and TURN credential vending. Voice media never goes through it.

```text
Among Us client
  │
  ├── wss://<host>/socket.io/?EIO=3&transport=websocket&room=<GameId>
  │        │
  │        ▼
  │   Cloudflare Worker
  │     • routes /socket.io/, /health and optional /api/ice
  │     • one Durable Object per room
  │
  └── UDP Opus (direct P2P, or TURN relay when direct fails)
           │
           ├── another player (direct)
           └── coturn / Cloudflare Realtime TURN (relay)
```

### 4.1 Components

- **Worker entry** — routes WebSocket upgrades, `/health` and the optional token-protected `/api/ice` endpoint.
- **Room Durable Object** — one instance per room. Owns the roster, handles `join`, `setClients`, `setClient`, `VAD`, `signal`, `setHost` and `leave`, and evicts duplicate `clientId` connections.
- **Protocol module** — Engine.IO v3 / Socket.IO 2.x packet codec over a raw WebSocket.
- **TURN module** — builds `clientPeerConfig`, filters URLs the client cannot use, mints coturn HMAC credentials and optionally fetches Cloudflare Realtime TURN credentials.

### 4.2 Connection mechanism

1. The client joins the room over the WebSocket control plane.
2. Peers exchange public keys and ICE candidates through `signal` events.
3. Both sides try direct UDP hole punching against local and STUN-derived candidates.
4. If a direct path fails, or **NAT fix** is enabled, audio is relayed through the lowest-latency TURN server advertised in `clientPeerConfig`.
5. Media is Opus over UDP, sealed with AES-256-GCM. Exactly one path is used per peer.

### 4.3 TURN nodes

Current public TURN locations:

| Region | Provider | Notes |
| --- | --- | --- |
| **Germany** | BetterCrewLink community | Community-provided relay. |
| **Beijing, China** | FangkuaiYa | Low-latency relay for players in mainland China. |

TURN servers are advertised per connection. Credentials never live in the client config file. If you want to donate a TURN node, contact **2683748223@qq.com**.

Cloudflare Workers cannot listen on UDP, so the TURN relay must be an external service: a coturn VPS or Cloudflare Realtime TURN. The Worker only issues credentials and signalling data.

### 4.4 Deploying the control plane

**Requirements:** Node.js 22+, pnpm, a Cloudflare account.

```bash
cd Interstellar.Server
pnpm install
pnpm exec wrangler login
```

**Option A — self-hosted coturn (recommended for controllable latency)**

```bash
cd Interstellar.Server/coturn
cp turnserver.conf.example turnserver.conf
# Edit static-auth-secret, external-ip and the relay port range.
docker compose up -d
```

Allow **UDP 3478** and the configured relay range (default `49152-49300`) through the firewall.

Configure the Worker secrets:

```bash
pnpm exec wrangler secret put TURN_SECRET
pnpm exec wrangler secret put TURN_SERVERS
```

`TURN_SECRET` must match coturn's `static-auth-secret`. `TURN_SERVERS` is a JSON array:

```json
[
  {
    "urls": "turn:turn.example.com:3478?transport=udp",
    "region": "cn"
  }
]
```

You can list multiple regions; `region` is passed through to the client's Auto / pinned TURN selection. An entry may also carry its own `secret`, or a static `username` + `credential` pair for migration. Static entries take precedence over the global `TURN_SECRET`.

**Option B — Cloudflare Realtime TURN**

Create a TURN key in the Cloudflare dashboard, then:

```bash
pnpm exec wrangler secret put CF_TURN_KEY_ID
pnpm exec wrangler secret put CF_TURN_KEY_SECRET
```

The Worker exchanges these for short-lived ICE servers and caches the result for a few minutes. The TURN key secret is never sent to clients. This is a metered service separate from the Workers free plan.

**Deploy**

```bash
pnpm exec wrangler deploy
curl https://<your-worker-host>/health
```

Bind a custom domain in **Cloudflare Dashboard → Workers → your Worker → Settings → Domains & Routes** for a stable client URL. For a step-by-step Cloudflare / DNSPod / EdgeOne domain walkthrough, see [`Interstellar.Server/docs/DOMAIN.md`](Interstellar.Server/docs/DOMAIN.md) (Chinese).

### 4.5 Environment variables

Set secrets with `wrangler secret put`; never commit them.

| Name | Required | Purpose |
| --- | --- | --- |
| `TURN_SERVERS` | For coturn | JSON array of TURN entries. Only UDP `turn:` URLs are advertised; `turns:` and `transport=tcp` are dropped. |
| `TURN_SECRET` | For coturn | Shared coturn `static-auth-secret` used for HMAC-SHA1 credentials. |
| `CF_TURN_KEY_ID` | For Cloudflare TURN | Realtime TURN key ID. |
| `CF_TURN_KEY_SECRET` | For Cloudflare TURN | Realtime TURN key secret. |
| `TURN_TTL_SECONDS` | No | Credential lifetime. Default `43200` (12 hours); must exceed the longest game session. |
| `FORCE_RELAY_ONLY` | No | `true` forces every client through TURN. |
| `STUN_SERVERS` | No | Comma-separated STUN list. Set `none` to disable server-provided STUN. |
| `MAX_ROOM_MEMBERS` | No | Per-room member cap. Default `20`. |
| `MAX_SIGNAL_BYTES` | No | Maximum characters in one `signal.data`. Default `32768`. |
| `API_TOKEN` | No | Enables `GET /api/ice` with `Authorization: Bearer <token>`. Unset means the endpoint is disabled. |
| `ALLOWED_ORIGINS` | No | Comma-separated Origin allowlist for requests that send an `Origin` header. |
| `SERVER_NAME` | No | Name shown by `/health`. |

Non-secret defaults live in `Interstellar.Server/wrangler.toml`. Secrets must be set with `wrangler secret put` and must not appear in the repository.

### 4.6 Protocol summary

Client to server:

| Event | Parameters | Purpose |
| --- | --- | --- |
| `id` | `playerId, clientId` | Bind the socket identity. |
| `join` | `code, playerId?, clientId?, isHost?` | Join or resync a room. |
| `VAD` | `activity` | Broadcast voice activity. |
| `signal` | `{to, data}` | Forward a signalling payload to one peer in the same room. |
| `setHost` | `code, clientId` | Update the host identity. |
| `leave` | — | Leave the room. |

Server to client:

| Event | Purpose |
| --- | --- |
| `clientPeerConfig` | `{forceRelayOnly, iceServers}` sent after connect. |
| `setClients` | Current room roster; also resent after a disconnect to repair stale rosters. |
| `setClient` | One peer's identity changed. |
| `join` | A new peer joined. |
| `VAD` | Voice activity with peer and socket identity. |
| `signal` | `{from, data}` forwarded from one peer. |

The client connects with `EIO=3`; the server sends the Engine.IO open packet, the client sends `40`, and the server replies `40`. The client pings every 5 seconds; the Durable Object auto-answers `2` with `3` through WebSocket hibernation. The `room` query parameter determines the Durable Object name. A socket cannot join a room different from the one in its URL.

Public-lobby events (`lobby`, `remove_lobby`, `lobbybrowser`, `join_lobby`, `new_lobbies`) are not implemented. Rooms are not enumerable.

### 4.7 Security model

- **Short-lived TURN credentials:** coturn uses `use-auth-secret`; `username` is `<expiry>:<room>-<sid>` and `credential` is `base64(HMAC-SHA1(TURN_SECRET, username))`.
- **Cloudflare TURN secrets stay server-side:** the Worker exchanges the key for temporary credentials.
- **Room isolation:** one Durable Object per room; `signal` is only forwarded inside that room.
- **Duplicate-client eviction:** a new socket with the same `clientId` closes the old one.
- **Rate and size limits:** per-socket message rate, frame size and signal size limits.
- **No public lobby:** there is no room directory and no `/lobbies` endpoint.
- **`/api/ice` is opt-in:** it returns 404 unless `API_TOKEN` is configured.

This is not Among Us account authentication. Anyone who knows the server address and room code can join the room and obtain short-lived TURN credentials. For production, add Cloudflare Rate Limiting/WAF rules, coturn quotas (`max-bps`, `user-quota`, `total-quota`) and monitor TURN egress.

### 4.8 Local development and tests

```bash
cd Interstellar.Server
pnpm dev          # wrangler dev with a local Durable Object
pnpm test         # protocol, room and TURN tests
pnpm typecheck
```

Copy `.dev.vars.example` to `.dev.vars` for local secrets. `.dev.vars` is ignored by Git.

### 4.9 Why Cloudflare and not EdgeOne Pages

A voice room socket lives for tens of minutes to hours and needs one authoritative stateful object per room. Cloudflare Durable Objects provide exactly that, plus WebSocket hibernation so idle rooms are cheap.

EdgeOne Pages Node Functions have a 30-second wall-clock limit per invocation and no equivalent of a per-room stateful singleton. Multiple instances cannot reliably share room state, and long-lived WebSocket room sockets do not fit that model. EdgeOne edge functions also lack a Durable Object equivalent. For this architecture, Cloudflare is the practical choice; EdgeOne can only front a stateless HTTP endpoint, not replace the room runtime.

## 5. Configuration

The client config is written to:

```text
BepInEx/config/com.interstellar.voice.cfg
```

The settings below match the current code. Most audio options are also editable in the in-game settings panel; `ServerUrl`, `StunServers` and the TURN override fields are config-file only.

```ini
[VoiceChat]
# Control-plane URL. Empty uses the bundled default deployment.
# Set this to your own Worker URL for a private deployment.
ServerUrl =
MicrophoneDevice =
SpeakerDevice =
MasterVolume = 1.0
MicVolume = 1.0
HotkeyButtonScale = 1.0
HotkeyButtonOffset = 335
SpeakDisplayPos = 0
SpeakerBufferMs = 120
NoiseSuppression = true
EchoCancellation = true
VADEnabled = true

# Android only: try device AudioRecord with AEC/NS/AGC first.
# Falls back to Starlight capture automatically.
AndroidDeviceAudio = true
AndroidDeviceAgc = true
# Android only: use Unity's OnAudioFilterRead playback path.
# Set false to force the older AudioClip callback.
AndroidFilterPlayback = false

# New Android configs default to true; an existing value wins.
AutoVolume = false
PlayerAutoVolume =
PlayerVolumes =

[VoiceChat.P2P]
# Relay every peer through TURN from the start.
NatFix = false
# Empty = Auto (race every advertised relay, keep the lowest latency).
TurnRegion =
# Fallback STUN list used only when the server sends none.
# The built-in default contains 14 public STUN servers.
StunServers = stun:stun.l.google.com:19302,stun:stun1.l.google.com:19302
# Optional local TURN override. Leave empty for normal server-provided TURN.
TurnServerUrl =
TurnUsername =
TurnCredential =

[VoiceChat.Keybinds]
SettingsPanel = F11
PlayerVolume = F3
CycleMic = M
ToggleSpeaker = N
# Internal one-shot migration marker for the old F1 default.
PanelHotkeyDefaultMigrated = false

[VoiceChat.Room]
MaxChatDistance = 6
WallsBlockSound = true
OnlyHearInSight = false
ImpostorHearGhosts = false
OnlyGhostsCanTalk = false
HearInVent = true
HearVentPlayers = true
VentPrivateChat = false
CommsSabDisables = true
CameraCanHear = true
ImpostorPrivateRadio = false
OnlyMeetingOrLobby = false
```

### 5.1 Key settings

- **`ServerUrl`** — control-plane address. Empty means the bundled default. A bare host such as `voice.example.com` is accepted; `https` and `wss` are normalised automatically. There is no server picker in the UI.
- **`MasterVolume` / `MicVolume`** — `0.1` to `3.0`. Values above `1.0` are real gain, not a no-op.
- **`SpeakerBufferMs`** — jitter-buffer cushion in milliseconds, `40` to `400`. Default `120`; raise to `160-220` on unstable mobile networks.
- **`NoiseSuppression` / `EchoCancellation` / `VADEnabled`** — software audio processing. Android device effects are used first when available.
- **`AndroidDeviceAudio` / `AndroidDeviceAgc`** — Android capture options. `AndroidDeviceAudio = false` forces Starlight capture. `AndroidDeviceAgc = false` keeps device AEC/NS but lets software RMS AGC handle level.
- **`AndroidFilterPlayback`** — Android playback path. Default `false` uses the 100ms `AudioClip` buffer; `true` attempts Unity's `OnAudioFilterRead` first and falls back if it never receives callbacks.
- **`AutoVolume`** — per-player automatic level control. New Android configs default to `true`; older configs keep their stored value.
- **`NatFix`** — skips hole punching and relays every peer through TURN. Use it only when direct connectivity keeps failing.
- **`TurnRegion`** — empty means Auto. A pinned region must match a region tag advertised by the server.
- **`TurnServerUrl` / `TurnUsername` / `TurnCredential`** — optional private TURN override. Leave empty in the normal case; server TURN credentials arrive per connection.
- **Room settings** — host-controlled and synced to the lobby. They are not per-client preferences.

### 5.2 Settings UI

Six categories:

- **Audio** — microphone/speaker selection, Mic Volume, Master Volume, processing and device tests.
- **Keybinds** — rebindable chords. Hidden on Android because chords require a hardware keyboard.
- **Player Volume** — per-player volume and Auto Volume.
- **Room** — proximity, walls, vents, meetings, ghosts and impostor radio. Host settings sync to the lobby.
- **Connection** — NAT fix, TURN region and **Refresh connection**. Changing NAT fix or TURN region re-joins the voice room.
- **Advanced** — noise suppression, echo cancellation, VAD, Speaker Buffer Delay, Android-only audio switches, HUD button size/offset and diagnostics.

### 5.3 Keyboard shortcuts

| Key | Action |
| --- | --- |
| `F11` | Open/close the voice settings panel |
| `F3` | Jump to the player volume list |
| `M` | Cycle microphone mode: Global → Impostor Radio → Muted |
| `N` | Toggle speaker output |

All four are rebindable. Modifier chords (`Ctrl`, `Shift`, `Alt`, `Cmd`) are supported, and either side of a modifier counts.

### 5.4 HUD and connection status

The bottom-left HUD contains microphone and speaker buttons. Their size and vertical position are controlled by `HotkeyButtonScale` and `HotkeyButtonOffset`.

While connecting, the status chip narrates the current step (allocating TURN, waiting for peers, exchanging relay announcements, binding channels). Once all peers are connected it shows the real path in use, for example:

```text
P2P · direct 2/2
P2P · relay 2/2
P2P · direct/relay 1+1
```

### 5.5 Removed features and legacy keys

- The public lobby and its browser were removed from both client and server.
- `PublicLobby`, `PublicTitle` and `PublicLanguage` are ignored.
- There is no server picker; one deployment serves the room.
- TURN credentials never live in the config file in the normal setup.

## 6. Language Support

Interstellar ships three locales:

| Language | Code | Status |
| --- | --- | --- |
| English | `en` | Complete, source locale |
| Simplified Chinese | `zh-Hans` | Complete |
| Traditional Chinese | `zh-Hant` | Complete |

English is the canonical source. Code only references locale keys; the English text lives once in `Resources/Locales/en.xml`. Unsupported game languages fall back to English. To add another language, open an issue with the locale code and translation set.

## 7. FAQ / Troubleshooting

### 7.1 The microphone and speaker buttons overlap the HUD

The buttons are fully adjustable:

- **Settings → Advanced → Mic/Speaker Button Size** (`HotkeyButtonScale`, `0.50-2.00`).
- **Settings → Advanced → Mic/Speaker Button Offset** (`HotkeyButtonOffset`, `0-670`).
- **`SpeakDisplayPos`** moves the speaking highlight between the nameplate and the four screen edges.

If the buttons still cover something important, move them vertically first, then reduce their size.

### 7.2 Voice disconnects or stops after a while

1. Open **Settings → Connection → Refresh connection**. This rebuilds the voice socket and the P2P transport without restarting the game.
2. If the disconnect repeats on a strict NAT, enable **NAT fix**.
3. If only one relay region is unstable, pin **TURN region** to another advertised region.
4. Check the server: `GET /health` should return `ok: true` and `turnConfigured: true`.
5. Check the log for `[Net] Disconnected`, `[P2P]` errors and `[TURN]` failures.

Changing NAT fix, TURN region or server URL re-joins the voice room; a short interruption is expected.

### 7.3 I cannot hear anyone, or nobody can hear me

Work through the direction of the failure:

- **Nobody can hear me:**
  - Check the microphone selected in **Settings → Audio**.
  - Check Windows microphone privacy permissions and the system input level.
  - Press `M`; the microphone may be muted.
  - Raise **Mic Volume**; values up to `3.0` are valid.
  - On Android, check that Starlight has microphone permission.
  - If the Android microphone is silent, set `AndroidDeviceAudio = false` to force Starlight capture.
- **I cannot hear anyone:**
  - Check the speaker/headset selected in **Settings → Audio**.
  - Press `N`; the speaker may be muted.
  - Raise **Master Volume**.
  - On Android, `AndroidFilterPlayback` is off by default because Starlight's injected `OnAudioFilterRead` does not support the array parameter. Leave it off unless you are testing another loader.
  - Check that the peer is actually connected and sending (`[P2P] media tx/rx`).
- **Only one peer is affected:** that peer's TURN/P2P path may have failed. Enable NAT fix for the room, or refresh the connection.
- **Everyone is affected:** check the control plane and TURN service before changing client audio settings.

### 7.4 P2P hole punching fails

P2P can fail on symmetric NAT, carrier-grade NAT, restrictive corporate/hotel networks, some VPNs and networks that block UDP.

- Enable **NAT fix** to relay through TURN from the start.
- Pin a different **TURN region** if the nearest relay is unhealthy.
- Test without a VPN.
- Check `[P2P] STUN answers X/14`; zero or very low means UDP/STUN is blocked.
- Check `[P2P] connected ... [TURN]` to confirm a relay path succeeded.

TURN is a relay, not a magic fix for packet loss. If the relay itself is far away, latency will be higher.

### 7.5 Echo or feedback

- Use headphones. This removes the physical speaker-to-microphone path and is the most reliable fix.
- Keep **Echo Cancellation** enabled.
- Lower speaker volume; echo cancellers perform worse at high playback levels.
- On Android, device AEC depends on the phone vendor. Some phones only cancel the voice-call stream, not game/media playback. If echo remains with speakers, use headphones.
- Starlight does not expose Unity's Java bridge, so the device `AudioRecord` AEC path may not initialize; the plugin falls back to Starlight capture and software processing.

### 7.6 Audio is choppy, delayed or robotic

- Raise **Speaker Buffer Delay** (`SpeakerBufferMs`) from `120` to `160-220`.
- On Android, try toggling **Android Audio Filter** off and on to compare playback paths.
- Prefer 5 GHz Wi-Fi or a stable wired connection.
- Change the TURN region if the relay is far away.
- Close background downloads and other voice applications.
- Check `[Diag]` for `un` (underruns), `buf` and `idle` values.
- Check `[Spk]` for callback/fallback messages.

### 7.7 My microphone is too quiet or too loud

- Set the Windows input level first, then adjust **Mic Volume** in the plugin.
- Enable **Auto Volume** if different players are much louder or quieter than each other.
- On Android, disable **Android Device AGC** if quiet and loud syllables pump; software RMS AGC takes over.
- Avoid pushing Mic Volume to `3.0` as a first step; it also amplifies room noise.

### 7.8 My keybind does not work

- Open **Settings → Keybinds** and check for a conflict with another mod or the game.
- The default panel key is `F11`; older configs are migrated from `F1` once.
- On Android, keyboard chords are hidden because a hardware keyboard is usually unavailable.
- If the panel does not open at all, check `BepInEx/LogOutput.log` for plugin load errors.

### 7.9 I need to reset my configuration

Close the game, back up and delete:

```text
BepInEx/config/com.interstellar.voice.cfg
```

The file is recreated with defaults on the next launch. Deleting it also removes per-player volume history and room preferences.

### 7.10 Which logs should I attach to a bug report?

**Windows**

```text
BepInEx/LogOutput.log
```

**Android / Starlight**

Use the loader's log export or the BepInEx log file under the Starlight data directory.

Normal logs are limited to lifecycle, warnings and failures. Per-peer, per-packet and buffer details are written at Debug level and are usually only needed for diagnostics.

Useful markers:

| Marker | Meaning |
| --- | --- |
| `[VC] Interstellar ...` | Plugin version and build fingerprint |
| `[VC] room ...` | Voice room started |
| `[Net] closed` | Signalling socket closed |
| `[Ice] server config` | STUN/TURN config received |
| `[P2P] turn ...` | TURN relay selected |
| `[P2P] <cid> via ...` | Validated peer path; `turn` means relayed |
| `[TURN]` | Relay allocation errors |
| `[Mic]` | Capture start, device selection and failures |
| `[Spk]` | Playback path and fallback warnings |
| `[UI]` | Settings and HUD failures |
| `[Test]` | Microphone/speaker test failures |
| `[Diag]` | Debug-only counters and buffer state |

### 7.11 The server is unreachable or TURN is not configured

- `GET /health` should return `ok: true`.
- `turnConfigured: true` means at least one TURN source is configured.
- `[Ice] server config` should show a non-zero TURN count.
- Check that `TURN_SERVERS` / `TURN_SECRET` or `CF_TURN_KEY_ID` / `CF_TURN_KEY_SECRET` are set as Worker secrets.
- Check that the coturn firewall allows UDP `3478` and the relay port range.
- If you use a custom domain, verify DNS and the Cloudflare Worker route.
