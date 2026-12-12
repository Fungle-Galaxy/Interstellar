import { exports } from "cloudflare:workers";
import { describe, expect, it } from "vitest";

interface CloseInfo {
  code: number;
  reason: string;
}

const worker = (
  exports as unknown as { default: { fetch: typeof fetch } }
).default;

interface Waiter {
  resolve: (value: string) => void;
  reject: (error: Error) => void;
  timer: ReturnType<typeof setTimeout>;
}

class Client {
  private readonly ws: WebSocket;
  private readonly queue: string[] = [];
  private readonly waiters: Waiter[] = [];
  readonly closed: Promise<CloseInfo>;
  private resolveClosed!: (info: CloseInfo) => void;

  private constructor(ws: WebSocket) {
    this.ws = ws;
    this.closed = new Promise<CloseInfo>((resolve) => {
      this.resolveClosed = resolve;
    });
    ws.accept();
    ws.addEventListener("message", (event: MessageEvent) => {
      const data = typeof event.data === "string" ? event.data : "";
      const waiter = this.waiters.shift();
      if (waiter) {
        clearTimeout(waiter.timer);
        waiter.resolve(data);
      } else {
        this.queue.push(data);
      }
    });
    ws.addEventListener("close", (event: CloseEvent) => {
      this.resolveClosed({ code: event.code, reason: event.reason });
      while (this.waiters.length > 0) {
        const waiter = this.waiters.shift()!;
        clearTimeout(waiter.timer);
        waiter.reject(new Error("socket closed"));
      }
    });
  }

  static async connect(room: string): Promise<Client> {
    const url = new URL("https://example.com/socket.io/");
    url.searchParams.set("EIO", "3");
    url.searchParams.set("transport", "websocket");
    url.searchParams.set("room", room);

    const response = await worker.fetch(url.toString(), {
      headers: { Upgrade: "websocket" },
    });
    expect(response.status).toBe(101);
    expect(response.webSocket).toBeTruthy();
    return new Client(response.webSocket!);
  }

  send(frame: string): void {
    this.ws.send(frame);
  }

  next(timeoutMs = 2000): Promise<string> {
    const queued = this.queue.shift();
    if (queued !== undefined) return Promise.resolve(queued);

    return new Promise<string>((resolve, reject) => {
      let waiter: Waiter;
      const timer = setTimeout(() => {
        const index = this.waiters.indexOf(waiter);
        if (index >= 0) this.waiters.splice(index, 1);
        reject(new Error("timeout waiting for frame"));
      }, timeoutMs);
      waiter = { resolve, reject, timer };
      this.waiters.push(waiter);
    });
  }

  close(): void {
    try {
      this.ws.close(1000, "test done");
    } catch {
      // Already closed.
    }
  }
}

async function waitEvent(
  client: Client,
  name: string,
  timeoutMs = 3000,
): Promise<unknown[]> {
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    const remaining = deadline - Date.now();
    if (remaining <= 0) throw new Error(`timeout waiting for event ${name}`);
    const frame = await client.next(remaining);
    if (!frame.startsWith("42")) continue;
    const payload = JSON.parse(frame.slice(2)) as unknown[];
    if (Array.isArray(payload) && payload[0] === name) return payload;
  }
}

interface Opened {
  client: Client;
  sid: string;
  config: Record<string, unknown>;
}

async function openClient(room: string): Promise<Opened> {
  const client = await Client.connect(room);
  const open = await client.next();
  expect(open[0]).toBe("0");
  const hello = JSON.parse(open.slice(1)) as { sid: string };

  client.send("40");
  expect(await client.next()).toBe("40");
  const configEvent = await waitEvent(client, "clientPeerConfig");

  return {
    client,
    sid: hello.sid,
    config: configEvent[1] as Record<string, unknown>,
  };
}

async function joinRoom(
  opened: Opened,
  room: string,
  playerId: number,
  clientId: number,
): Promise<Record<string, { playerId: number; clientId: number }>> {
  opened.client.send(`42["id",${playerId},${clientId}]`);
  opened.client.send(
    `42["join",${JSON.stringify(room)},${playerId},${clientId},false]`,
  );
  const roster = await waitEvent(opened.client, "setClients");
  return roster[1] as Record<string, { playerId: number; clientId: number }>;
}

function uniqueRoom(): string {
  return `T${Date.now().toString(36)}${Math.random().toString(36).slice(2, 8)}`
    .toUpperCase()
    .slice(0, 24);
}

async function hmacSha1Base64(secret: string, message: string): Promise<string> {
  const encoder = new TextEncoder();
  const key = await crypto.subtle.importKey(
    "raw",
    encoder.encode(secret),
    { name: "HMAC", hash: "SHA-1" },
    false,
    ["sign"],
  );
  const signature = new Uint8Array(
    await crypto.subtle.sign("HMAC", key, encoder.encode(message)),
  );
  let binary = "";
  for (const byte of signature) binary += String.fromCharCode(byte);
  return btoa(binary);
}

describe("room signalling", () => {
  it("completes the Engine.IO v3 handshake and mints a TURN credential", async () => {
    const room = uniqueRoom();
    const opened = await openClient(room);

    const iceServers = opened.config.iceServers as Array<
      Record<string, unknown>
    >;
    expect(Array.isArray(iceServers)).toBe(true);
    expect(opened.config.forceRelayOnly).toBe(false);

    const stun = iceServers.find((server) =>
      JSON.stringify(server.urls).includes("stun:"),
    );
    expect(stun).toBeTruthy();

    const turn = iceServers.find((server) =>
      JSON.stringify(server.urls).includes("turn:"),
    );
    expect(turn).toBeTruthy();
    expect(String(turn!.urls)).toContain("turn:turn.test:3478");
    expect(turn!.region).toBe("test");
    expect(String(turn!.username)).toMatch(/^\d+:/);
    expect(turn!.credential).toBe(
      await hmacSha1Base64(
        "test-secret-do-not-use",
        String(turn!.username),
      ),
    );

    const expiry = Number(String(turn!.username).split(":")[0]);
    const now = Math.floor(Date.now() / 1000);
    expect(expiry).toBeGreaterThan(now + 3000);
    expect(expiry).toBeLessThan(now + 3700);

    // Engine.IO v3 heartbeat: the client pings, the server answers `3`.
    opened.client.send("2");
    expect(await opened.client.next()).toBe("3");

    opened.client.close();
  });

  it("shares a roster, relays signals and drops a peer on disconnect", async () => {
    const room = uniqueRoom();

    const a = await openClient(room);
    const aRoster = await joinRoom(a, room, 1, 101);
    expect(aRoster).toEqual({});

    const b = await openClient(room);
    const bRoster = await joinRoom(b, room, 2, 202);
    expect(bRoster[a.sid]).toEqual({ playerId: 1, clientId: 101 });

    const joinEvent = await waitEvent(a.client, "join");
    expect(joinEvent[1]).toBe(b.sid);
    expect(joinEvent[2]).toEqual({ playerId: 2, clientId: 202 });

    // Signal relay carries P2P hellos / candidate lists.
    b.client.send(
      `42["signal",{"to":${JSON.stringify(a.sid)},"data":"P2P:e30="}]`,
    );
    const signal = await waitEvent(a.client, "signal");
    expect(signal[1]).toEqual({ from: b.sid, data: "P2P:e30=" });

    // VAD fan-out reaches the other peer (and echoes to the sender).
    a.client.send('42["VAD",true]');
    const vad = await waitEvent(b.client, "VAD");
    expect(vad[1]).toMatchObject({
      activity: true,
      client: { playerId: 1, clientId: 101 },
      socketId: a.sid,
    });
    const selfVad = await waitEvent(a.client, "VAD");
    expect(selfVad[1]).toMatchObject({ activity: true });

    // Closing one socket must repair the other side's roster; otherwise the
    // client keeps signalling into a dead sid until its heartbeat watchdog.
    b.client.close();
    const pruned = await waitEvent(a.client, "setClients");
    expect(pruned[1]).toEqual({});

    a.client.close();
  });

  it("replaces an older socket that reconnects with the same client id", async () => {
    const room = uniqueRoom();
    const first = await openClient(room);
    await joinRoom(first, room, 1, 101);

    const second = await openClient(room);
    const roster = await joinRoom(second, room, 1, 101);
    expect(roster).toEqual({});

    const closed = await Promise.race([
      first.client.closed,
      new Promise<never>((_, reject) =>
        setTimeout(() => reject(new Error("old socket was not closed")), 2000),
      ),
    ]);
    expect(closed.code).toBe(4002);

    second.client.close();
  });

  it("keeps rooms isolated", async () => {
    const roomA = uniqueRoom();
    const roomB = uniqueRoom();

    const a = await openClient(roomA);
    await joinRoom(a, roomA, 1, 101);

    const b = await openClient(roomB);
    const bRoster = await joinRoom(b, roomB, 2, 202);
    expect(bRoster).toEqual({});

    b.client.send(
      `42["signal",{"to":${JSON.stringify(a.sid)},"data":"P2P:e30="}]`,
    );
    await expect(a.client.next(300)).rejects.toThrow(/timeout/);

    a.client.close();
    b.client.close();
  });

  it("rejects an oversized signal without killing the control socket", async () => {
    const room = uniqueRoom();
    const a = await openClient(room);
    await joinRoom(a, room, 1, 101);

    const huge = "x".repeat(40 * 1024);
    a.client.send(
      `42["signal",{"to":"does-not-exist","data":${JSON.stringify(huge)}}]`,
    );

    // The frame is under the hard 64 KiB frame cap, but over the signal cap;
    // the socket must stay usable for the next real message.
    a.client.send('42["VAD",false]');
    const vad = await waitEvent(a.client, "VAD");
    expect(vad[1]).toMatchObject({ activity: false });

    a.client.close();
  });
});

describe("HTTP surface", () => {
  it("reports health without exposing the lobby feature", async () => {
    const response = await worker.fetch("https://example.com/health");
    expect(response.status).toBe(200);
    const body = (await response.json()) as Record<string, unknown>;
    expect(body.ok).toBe(true);
    expect(body.publicLobby).toBe(false);
    expect(body.mediaPath).toBe("p2p-or-turn");
  });

  it("keeps /api/ice disabled unless a token is configured", async () => {
    const response = await worker.fetch("https://example.com/api/ice");
    expect(response.status).toBe(404);
  });
});
