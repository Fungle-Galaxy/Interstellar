/**
 * One Durable Object per room.
 *
 * Responsibilities, matching what the client actually consumes:
 *   - Engine.IO v3 handshake (`0{...}` open, `40` namespace connect, `2`/`3`)
 *   - room roster (`setClients`, `setClient`, `join`, `setHost`)
 *   - `VAD` fan-out
 *   - `signal` relay (P2P hellos/candidates, HB/RADIO/HOST/MSG markers)
 *   - `clientPeerConfig` with freshly minted TURN credentials
 *
 * It deliberately has no media path: voice is direct UDP or TURN relay, and the
 * public lobby directory has been removed. The Durable Object uses the
 * WebSocket Hibernation API, so an idle room costs almost nothing and the
 * per-socket state is rebuilt from the serialized attachment after a wake.
 */

import {
  EVENTS,
  Env,
  GLOBAL_ROOM,
  MAX_FRAME_CHARS,
  asInt,
  envInt,
  newSid,
  normalizeRoom,
} from "./shared";
import { encodeEvent, encodeOpen, parseSioPacket } from "./protocol";
import { TurnCacheBox, buildPeerConfig } from "./turn";

interface Attachment {
  sid: string;
  room: string | null;
  playerId: number | null;
  clientId: number | null;
  joined: boolean;
  connected: boolean;
  configSent: boolean;
}

interface Bucket {
  tokens: number;
  last: number;
  dropped: number;
}

interface Conn extends Attachment {
  bucket: Bucket;
}

const RATE_PER_SECOND = 40;
const RATE_BURST = 120;
const RATE_KILL_AFTER = 3000;

export class Room implements DurableObject {
  private readonly ctx: DurableObjectState;
  private readonly env: Env;
  private readonly roomKey: string;
  private readonly isGlobal: boolean;
  /** Hot cache only — rebuilt from attachments after hibernation. */
  private readonly hot = new Map<WebSocket, Conn>();
  private readonly turnCache: TurnCacheBox = { current: null };

  constructor(ctx: DurableObjectState, env: Env) {
    this.ctx = ctx;
    this.env = env;
    this.roomKey = ctx.id.name ?? GLOBAL_ROOM;
    this.isGlobal = this.roomKey === GLOBAL_ROOM;
  }

  async fetch(request: Request): Promise<Response> {
    if ((request.headers.get("Upgrade") ?? "").toLowerCase() !== "websocket") {
      return new Response("Expected a WebSocket upgrade", { status: 426 });
    }

    const pair = new WebSocketPair();
    const client = pair[0];
    const server = pair[1];

    this.ctx.acceptWebSocket(server);
    // Engine.IO v3 pings are the only traffic in a quiet room. Answer them at
    // the runtime level so an idle room can stay hibernated.
    this.ctx.setWebSocketAutoResponse(
      new WebSocketRequestResponsePair("2", "3"),
    );

    const attachment: Attachment = {
      sid: newSid(),
      room: null,
      playerId: null,
      clientId: null,
      joined: false,
      connected: false,
      configSent: false,
    };
    server.serializeAttachment(attachment);
    this.hot.set(server, {
      ...attachment,
      bucket: { tokens: RATE_BURST, last: Date.now(), dropped: 0 },
    });

    this.send(server, encodeOpen({ sid: attachment.sid }));
    return new Response(null, { status: 101, webSocket: client });
  }

  async webSocketMessage(
    ws: WebSocket,
    message: string | ArrayBuffer,
  ): Promise<void> {
    if (typeof message !== "string") return; // this protocol is text-only
    if (message.length > MAX_FRAME_CHARS) {
      this.kick(ws, 4009, "frame too large");
      return;
    }

    const conn = this.conn(ws);
    switch (message[0]) {
      case "2":
        this.send(ws, "3");
        return;
      case "1":
        this.kick(ws, 1000, "client close");
        return;
      case "4":
        await this.onSocketIo(ws, conn, message.slice(1));
        return;
      default:
        return;
    }
  }

  async webSocketClose(
    ws: WebSocket,
    _code: number,
    _reason: string,
    _wasClean: boolean,
  ): Promise<void> {
    const conn = this.conn(ws);
    this.leave(ws, conn, true);
    this.hot.delete(ws);
  }

  async webSocketError(ws: WebSocket, _error: unknown): Promise<void> {
    const conn = this.conn(ws);
    this.leave(ws, conn, true);
    this.hot.delete(ws);
  }

  // ── Socket.IO ─────────────────────────────────────────────

  private async onSocketIo(
    ws: WebSocket,
    conn: Conn,
    payload: string,
  ): Promise<void> {
    const packet = parseSioPacket(payload);
    if (!packet) return;

    switch (packet.type) {
      case "0": {
        // Namespace CONNECT (`40` from the client). Idempotent: Engine.IO v3
        // servers never push it themselves, so the client always sends it.
        if (!conn.connected) {
          conn.connected = true;
          this.save(ws, conn);
        }
        this.send(ws, "40");
        if (!conn.configSent) {
          conn.configSent = true;
          this.save(ws, conn);
          await this.sendPeerConfig(ws, conn);
        }
        return;
      }
      case "1":
        this.kick(ws, 1000, "namespace disconnect");
        return;
      case "2":
        if (packet.event) {
          this.handleEvent(ws, conn, packet.event, packet.args ?? []);
        }
        return;
      default:
        return;
    }
  }

  private async sendPeerConfig(ws: WebSocket, conn: Conn): Promise<void> {
    const label = `${this.isGlobal ? "g" : this.roomKey}-${conn.sid}`;
    try {
      const config = await buildPeerConfig(this.env, label, this.turnCache);
      this.send(ws, encodeEvent(EVENTS.peerConfig, [config]));
    } catch (err) {
      console.warn(`[room] peer config failed: ${String(err)}`);
      // Still answer: an empty list makes the client fall back to its own STUN
      // defaults instead of waiting forever for clientPeerConfig.
      this.send(
        ws,
        encodeEvent(EVENTS.peerConfig, [
          { forceRelayOnly: false, iceServers: [] },
        ]),
      );
    }
  }

  private handleEvent(
    ws: WebSocket,
    conn: Conn,
    name: string,
    args: unknown[],
  ): void {
    switch (name) {
      case EVENTS.id:
        this.handleId(ws, conn, args);
        return;
      case EVENTS.join:
        this.handleJoin(ws, conn, args);
        return;
      case EVENTS.vad:
        this.handleVad(ws, conn, args);
        return;
      case EVENTS.signal:
        this.handleSignal(ws, conn, args);
        return;
      case EVENTS.setHost:
        this.handleSetHost(ws, conn, args);
        return;
      case EVENTS.leave:
        this.leave(ws, conn, true);
        return;
      default:
        // Public-lobby events (lobby / remove_lobby / join_lobby / lobbybrowser)
        // are intentionally unsupported: that feature was removed from both
        // sides. Unknown events are ignored, as socket.io does.
        return;
    }
  }

  private handleId(ws: WebSocket, conn: Conn, args: unknown[]): void {
    const playerId = asInt(args[0], 0, 255);
    const clientId = asInt(args[1], 0, 2_147_483_647);
    if (playerId === null || clientId === null) return;

    const changed = conn.playerId !== playerId || conn.clientId !== clientId;
    conn.playerId = playerId;
    conn.clientId = clientId;
    this.save(ws, conn);

    if (changed && conn.joined && conn.room) {
      this.broadcast(
        conn.room,
        EVENTS.setClient,
        [conn.sid, { playerId, clientId }],
        ws,
      );
    }
  }

  private handleJoin(ws: WebSocket, conn: Conn, args: unknown[]): void {
    if (!conn.connected) return;

    const code = normalizeRoom(
      typeof args[0] === "number" ? String(args[0]) : args[0],
    );
    if (!code) {
      this.send(ws, encodeEvent(EVENTS.error, [{ code: "invalid_room" }]));
      return;
    }
    if (!this.isGlobal && code !== this.roomKey) {
      // The socket was routed to another room's Durable Object. Never let one
      // socket observe two rooms.
      this.kick(ws, 4003, "room mismatch");
      return;
    }

    // BCL clients send the join triple; the Interstellar client sends `id`
    // first. Accept either, but require an identity before joining.
    if (conn.clientId === null) {
      const playerId = asInt(args[1], 0, 255);
      const clientId = asInt(args[2], 0, 2_147_483_647);
      if (playerId !== null && clientId !== null) {
        conn.playerId = playerId;
        conn.clientId = clientId;
        this.save(ws, conn);
      }
    }
    if (conn.clientId === null) {
      this.kick(ws, 4004, "missing identity");
      return;
    }

    if (conn.joined && conn.room === code) {
      // `join` doubles as the client's resync request; answer with a fresh
      // roster instead of creating a duplicate membership.
      this.sendSetClients(ws, code);
      return;
    }
    if (conn.joined && conn.room) this.leave(ws, conn, true);

    // A reconnecting client must not leave a dead socket behind under the same
    // client id: the old socket would keep receiving signals nobody reads.
    // Do this before the capacity check so a full room cannot lock out the
    // player who is already its member.
    for (const other of this.members(code)) {
      if (other === ws) continue;
      const otherConn = this.conn(other);
      if (otherConn.clientId === conn.clientId) {
        this.leave(other, otherConn, true);
        this.kick(other, 4002, "replaced by a newer connection");
      }
    }

    const maxMembers = envInt(this.env, "MAX_ROOM_MEMBERS", 20, 1, 50);
    if (this.members(code).length >= maxMembers) {
      this.kick(ws, 4001, "room full");
      return;
    }

    conn.joined = true;
    conn.room = code;
    this.save(ws, conn);

    const client = {
      playerId: conn.playerId ?? 0,
      clientId: conn.clientId,
    };
    this.broadcast(code, EVENTS.join, [conn.sid, client], ws);
    this.sendSetClients(ws, code);

    console.log(
      `[room] join room=${code} sid=${conn.sid} pid=${client.playerId} cid=${client.clientId} members=${this.members(code).length}`,
    );
  }

  private handleVad(ws: WebSocket, conn: Conn, args: unknown[]): void {
    const activity = args[0];
    if (typeof activity !== "boolean" || !conn.joined || !conn.room) return;
    if (!this.takeToken(ws, conn)) return;

    const client = {
      playerId: conn.playerId ?? 0,
      clientId: conn.clientId ?? 0,
    };
    // Include the sender, matching the Go server: the client treats its own
    // VAD echo as a no-op.
    this.broadcast(conn.room, EVENTS.vad, [
      { activity, client, socketId: conn.sid },
    ]);
  }

  private handleSignal(ws: WebSocket, conn: Conn, args: unknown[]): void {
    if (!conn.joined || !conn.room) return;
    if (!this.takeToken(ws, conn)) return;

    const raw = args[0];
    if (!raw || typeof raw !== "object") return;
    const signal = raw as Record<string, unknown>;
    const to = signal.to;
    const data = signal.data;
    if (typeof to !== "string" || to.length === 0 || to.length > 64) return;
    if (typeof data !== "string") return;
    const maxSignal = envInt(this.env, "MAX_SIGNAL_BYTES", 32 * 1024, 1024, 65536);
    if (data.length > maxSignal) return;

    const target = this.findBySid(conn.room, to);
    if (!target || target === ws) return;

    this.send(target, encodeEvent(EVENTS.signal, [{ from: conn.sid, data }]));
  }

  private handleSetHost(ws: WebSocket, conn: Conn, args: unknown[]): void {
    if (!conn.joined || !conn.room) return;
    const code = normalizeRoom(
      typeof args[0] === "number" ? String(args[0]) : args[0],
    );
    const clientId = asInt(args[1], 0, 2_147_483_647);
    if (!code || code !== conn.room || clientId === null) return;
    this.broadcast(code, EVENTS.setHost, [clientId], ws);
  }

  // ── Room bookkeeping ─────────────────────────────────────

  private leave(ws: WebSocket, conn: Conn, notify: boolean): void {
    const room = conn.room;
    if (!conn.joined || !room) return;

    conn.joined = false;
    conn.room = null;
    this.save(ws, conn);
    if (!notify) return;

    for (const member of this.members(room)) {
      this.sendSetClients(member, room);
    }
    console.log(`[room] leave room=${room} sid=${conn.sid}`);
  }

  private sendSetClients(ws: WebSocket, room: string): void {
    const roster: Record<string, { playerId: number; clientId: number }> = {};
    for (const member of this.members(room)) {
      if (member === ws) continue;
      const attachment = this.att(member);
      if (!attachment) continue;
      roster[attachment.sid] = {
        playerId: attachment.playerId ?? 0,
        clientId: attachment.clientId ?? 0,
      };
    }
    this.send(ws, encodeEvent(EVENTS.setClients, [roster]));
  }

  private members(room: string): WebSocket[] {
    const out: WebSocket[] = [];
    for (const ws of this.ctx.getWebSockets()) {
      const attachment = this.att(ws);
      if (attachment?.joined && attachment.room === room) out.push(ws);
    }
    return out;
  }

  private findBySid(room: string, sid: string): WebSocket | undefined {
    for (const ws of this.members(room)) {
      if (this.att(ws)?.sid === sid) return ws;
    }
    return undefined;
  }

  private broadcast(
    room: string,
    event: string,
    args: unknown[],
    except?: WebSocket,
  ): void {
    const frame = encodeEvent(event, args);
    for (const ws of this.members(room)) {
      if (ws === except) continue;
      this.send(ws, frame);
    }
  }

  private takeToken(ws: WebSocket, conn: Conn): boolean {
    const now = Date.now();
    const bucket = conn.bucket;
    const elapsed = Math.max(0, now - bucket.last);
    bucket.last = now;
    bucket.tokens = Math.min(
      RATE_BURST,
      bucket.tokens + (elapsed / 1000) * RATE_PER_SECOND,
    );

    if (bucket.tokens >= 1) {
      bucket.tokens -= 1;
      return true;
    }

    bucket.dropped++;
    if (bucket.dropped === 50 || bucket.dropped % 500 === 0) {
      console.warn(
        `[room] rate limit sid=${conn.sid} dropped=${bucket.dropped}`,
      );
    }
    if (bucket.dropped > RATE_KILL_AFTER) {
      this.kick(ws, 4008, "rate limit exceeded");
    }
    return false;
  }

  // ── WebSocket helpers ────────────────────────────────────

  private send(ws: WebSocket, data: string): void {
    if (ws.readyState !== 1) return;
    try {
      ws.send(data);
    } catch {
      // The peer vanished between the readyState check and send().
    }
  }

  private kick(ws: WebSocket, code: number, reason: string): void {
    try {
      ws.close(code, reason.slice(0, 120));
    } catch {
      // Already closing.
    }
  }

  private conn(ws: WebSocket): Conn {
    const existing = this.hot.get(ws);
    if (existing) return existing;

    const attachment = this.att(ws);
    const base: Attachment = attachment ?? {
      sid: newSid(),
      room: null,
      playerId: null,
      clientId: null,
      joined: false,
      connected: false,
      configSent: false,
    };
    const conn: Conn = {
      ...base,
      bucket: { tokens: RATE_BURST, last: Date.now(), dropped: 0 },
    };
    this.hot.set(ws, conn);
    return conn;
  }

  private att(ws: WebSocket): Attachment | null {
    try {
      const value = ws.deserializeAttachment() as Partial<Attachment> | null;
      if (!value || typeof value.sid !== "string") return null;
      return {
        sid: value.sid,
        room: typeof value.room === "string" ? value.room : null,
        playerId:
          typeof value.playerId === "number" ? value.playerId : null,
        clientId:
          typeof value.clientId === "number" ? value.clientId : null,
        joined: value.joined === true,
        connected: value.connected === true,
        configSent: value.configSent === true,
      };
    } catch {
      return null;
    }
  }

  private save(ws: WebSocket, conn: Conn): void {
    const attachment: Attachment = {
      sid: conn.sid,
      room: conn.room,
      playerId: conn.playerId,
      clientId: conn.clientId,
      joined: conn.joined,
      connected: conn.connected,
      configSent: conn.configSent,
    };
    try {
      ws.serializeAttachment(attachment);
    } catch {
      // A closing socket can reject attachment writes; the hot map still has
      // the state for the remainder of this invocation.
    }
  }
}
