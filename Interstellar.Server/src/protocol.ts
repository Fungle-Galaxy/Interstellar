/**
 * Engine.IO v3 / Socket.IO packet codec.
 *
 * The desktop client builds these frames by hand (ServerConnection.Emit):
 *   `40`                    namespace connect
 *   `42["event", ...]`      event
 *   `2` / `3`               engine ping / pong
 * and expects the server to answer `40`, `3` and `42[...]` in the same shape.
 */

import { PING_INTERVAL_MS, PING_TIMEOUT_MS } from "./shared";

export interface SioPacket {
  type: string;
  /** Socket.IO ack id (digits between the type and the JSON array). */
  ackId: string;
  event?: string;
  args?: unknown[];
}

export interface OpenOptions {
  sid: string;
  upgrades?: string[];
  pingInterval?: number;
  pingTimeout?: number;
}

export function encodeOpen(opts: OpenOptions): string {
  return (
    "0" +
    JSON.stringify({
      sid: opts.sid,
      upgrades: opts.upgrades ?? [],
      pingInterval: opts.pingInterval ?? PING_INTERVAL_MS,
      pingTimeout: opts.pingTimeout ?? PING_TIMEOUT_MS,
    })
  );
}

/** Parse the payload that follows the Engine.IO `4` message-type prefix. */
export function parseSioPacket(payload: string): SioPacket | null {
  if (!payload) return null;
  const type = payload[0];
  let rest = payload.slice(1);

  let ackId = "";
  while (rest.length > 0 && rest[0] >= "0" && rest[0] <= "9") {
    ackId += rest[0];
    rest = rest.slice(1);
  }

  // Default namespace only ("/"). `0/admin,{...}` carries the namespace before
  // the comma; there is nothing else this server serves.
  if (rest.startsWith("/")) {
    const comma = rest.indexOf(",");
    if (comma < 0) return { type, ackId };
    rest = rest.slice(comma + 1);
  }

  if (type === "2") {
    let parsed: unknown;
    try {
      parsed = JSON.parse(rest);
    } catch {
      return null;
    }
    if (!Array.isArray(parsed) || parsed.length === 0 || typeof parsed[0] !== "string") {
      return null;
    }
    return { type, ackId, event: parsed[0], args: parsed.slice(1) };
  }

  return { type, ackId };
}

/** `42["name", ...args]` */
export function encodeEvent(name: string, args: unknown[] = []): string {
  return "42" + JSON.stringify([name, ...args]);
}

/** `43<ackId>[...args]` */
export function encodeAck(ackId: string, args: unknown[] = []): string {
  return "43" + ackId + JSON.stringify(args);
}
