/**
 * Shared constants and tiny helpers for the edge server.
 *
 * Wire compatibility target: the Interstellar / BetterCrewLink client speaking
 * Engine.IO v3 + Socket.IO over a raw WebSocket, plus the `clientPeerConfig`
 * event that carries STUN/TURN servers.
 */

export const VERSION = "1.0.0";

/** Used when a connection does not carry `?room=` (old clients, health pokes). */
export const GLOBAL_ROOM = "__global__";

/** Engine.IO v3 timing. The client pings every 5 s and only uses these values
 * for its own no-data watchdog. */
export const PING_INTERVAL_MS = 25_000;
export const PING_TIMEOUT_MS = 20_000;

/** Hard ceiling for one WebSocket frame. Audio never rides this socket; the
 * largest legitimate payloads are P2P candidate lists and HOST: settings. */
export const MAX_FRAME_CHARS = 64 * 1024;

/** Default ceiling for one `signal` payload (characters, base64 included). */
export const DEFAULT_MAX_SIGNAL_CHARS = 32 * 1024;

/** Socket.IO event names used by the client. */
export const EVENTS = {
  id: "id",
  join: "join",
  leave: "leave",
  setHost: "setHost",
  setClient: "setClient",
  setClients: "setClients",
  vad: "VAD",
  signal: "signal",
  peerConfig: "clientPeerConfig",
  error: "error",
} as const;

export interface Env {
  ROOMS: DurableObjectNamespace;
  SERVER_NAME?: string;
  STUN_SERVERS?: string;
  TURN_SERVERS?: string;
  TURN_SECRET?: string;
  TURN_TTL_SECONDS?: string;
  FORCE_RELAY_ONLY?: string;
  CF_TURN_KEY_ID?: string;
  CF_TURN_KEY_SECRET?: string;
  MAX_ROOM_MEMBERS?: string;
  API_TOKEN?: string;
  ALLOWED_ORIGINS?: string;
  MAX_SIGNAL_BYTES?: string;
}

/** Subset of Env used by the TURN/config module (also handy in tests). */
export type ConfigEnv = Pick<
  Env,
  | "STUN_SERVERS"
  | "TURN_SERVERS"
  | "TURN_SECRET"
  | "TURN_TTL_SECONDS"
  | "FORCE_RELAY_ONLY"
  | "CF_TURN_KEY_ID"
  | "CF_TURN_KEY_SECRET"
>;

/**
 * Room codes arrive as Among Us' `GameId.ToString()` (a signed integer, e.g.
 * "-123456789") or as a 4/6-character BCL lobby code. Keep the alphabet tight
 * so a room name can never smuggle path/header characters into a DO name.
 */
export function normalizeRoom(raw: unknown): string | null {
  if (typeof raw !== "string") return null;
  const room = raw.trim().toUpperCase();
  if (room.length === 0 || room.length > 32) return null;
  if (!/^[A-Z0-9-]+$/.test(room)) return null;
  return room;
}

export function parseBool(raw: string | undefined): boolean {
  if (!raw) return false;
  return /^(1|true|yes|on)$/i.test(raw.trim());
}

export function envInt(
  env: object,
  name: string,
  fallback: number,
  min: number,
  max: number,
): number {
  const parsed = Number.parseInt(
    (env as Record<string, string | undefined>)[name] ?? "",
    10,
  );
  if (!Number.isFinite(parsed)) return fallback;
  return Math.min(max, Math.max(min, parsed));
}

export function asInt(raw: unknown, min: number, max: number): number | null {
  if (typeof raw !== "number" || !Number.isSafeInteger(raw)) return null;
  if (raw < min || raw > max) return null;
  return raw;
}

/** Random socket id. 32 hex chars, comparable in purpose to a socket.io sid. */
export function newSid(): string {
  return crypto.randomUUID().replace(/-/g, "");
}

export function bytesToBase64(bytes: Uint8Array): string {
  let binary = "";
  for (let i = 0; i < bytes.length; i++) binary += String.fromCharCode(bytes[i]);
  return btoa(binary);
}

export function jsonResponse(body: unknown, init: ResponseInit = {}): Response {
  const headers = new Headers(init.headers);
  headers.set("Content-Type", "application/json; charset=utf-8");
  headers.set("Cache-Control", "no-store");
  return new Response(JSON.stringify(body), { ...init, headers });
}

export function isWebSocketUpgrade(request: Request): boolean {
  return (request.headers.get("Upgrade") ?? "").toLowerCase() === "websocket";
}

/** Constant-time-ish comparison for the optional HTTP bearer token. */
export function tokenEquals(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}
