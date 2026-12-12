/**
 * Worker entry point.
 *
 *   GET  /socket.io/?EIO=3&transport=websocket&room=<ROOM>
 *        → forwards the WebSocket to that room's Durable Object
 *   GET  /api/ice      → TURN/STUN config for non-WebSocket callers
 *                        (only when API_TOKEN is configured)
 *   GET  /health       → liveness probe
 *   GET  /             → tiny status page
 *
 * Voice media never touches this Worker: the client sends Opus over UDP,
 * direct or through TURN. Only its control plane lives here.
 */

import {
  Env,
  GLOBAL_ROOM,
  VERSION,
  isWebSocketUpgrade,
  jsonResponse,
  normalizeRoom,
  tokenEquals,
} from "./shared";
import { buildPeerConfig } from "./turn";

export { Room } from "./room";

const LANDING = `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Interstellar Edge Server</title>
<style>
  body{margin:0;min-height:100vh;display:grid;place-items:center;background:#0d0d1a;color:#e6e8f0;font:15px/1.6 system-ui,"Segoe UI",sans-serif}
  main{width:min(560px,90vw);padding:2rem;border:1px solid #ffffff1a;border-radius:14px;background:#ffffff08}
  h1{margin:0 0 .25rem;font-size:1.4rem} h1 span{color:#6ea8ff}
  p{margin:.4rem 0;color:#9aa4b8} code{color:#c8d4ff}
  a{color:#6ea8ff}
</style>
</head>
<body><main>
  <h1>Inter<span>stellar</span> Edge Server</h1>
  <p>Signalling and TURN-credential service for the Interstellar voice plugin.</p>
  <p>Voice media is peer-to-peer (direct UDP or TURN relay) and never traverses this server.</p>
  <p>Status: <a href="/health">/health</a> · WebSocket: <code>/socket.io/</code></p>
</main></body></html>`;

function corsHeaders(request: Request): Headers {
  const headers = new Headers();
  const origin = request.headers.get("Origin");
  if (origin) headers.set("Access-Control-Allow-Origin", origin);
  headers.set("Vary", "Origin");
  headers.set("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
  headers.set("Access-Control-Allow-Headers", "Authorization, Content-Type");
  return headers;
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const url = new URL(request.url);

    try {
      if (url.pathname === "/socket.io/" || url.pathname === "/socket.io") {
        return await handleSocket(request, env, url);
      }
      if (url.pathname === "/health") {
        return jsonResponse({
          ok: true,
          service: env.SERVER_NAME ?? "Interstellar Edge",
          version: VERSION,
          publicLobby: false,
          mediaPath: "p2p-or-turn",
          turnConfigured: Boolean(
            env.TURN_SERVERS ||
              env.TURN_SECRET ||
              env.CF_TURN_KEY_ID ||
              env.CF_TURN_KEY_SECRET,
          ),
          time: new Date().toISOString(),
        });
      }
      if (url.pathname === "/api/ice") {
        return await handleIce(request, env);
      }
      if (url.pathname === "/" && (request.method === "GET" || request.method === "HEAD")) {
        return new Response(request.method === "HEAD" ? null : LANDING, {
          headers: {
            "Content-Type": "text/html; charset=utf-8",
            "Cache-Control": "public, max-age=300",
            "X-Content-Type-Options": "nosniff",
          },
        });
      }
      return jsonResponse({ error: "not_found" }, { status: 404 });
    } catch (err) {
      console.error(`[edge] unhandled error: ${String(err)}`);
      return jsonResponse({ error: "internal_error" }, { status: 500 });
    }
  },
} satisfies ExportedHandler<Env>;

async function handleSocket(
  request: Request,
  env: Env,
  url: URL,
): Promise<Response> {
  if (!isWebSocketUpgrade(request)) {
    return jsonResponse(
      { error: "websocket_upgrade_required" },
      { status: 426 },
    );
  }

  // The client is Engine.IO v3 / Socket.IO 2.x. EIO=4 has a different open /
  // ping direction and would silently hang, so reject it explicitly.
  const eio = url.searchParams.get("EIO");
  if (eio && eio !== "3") {
    return jsonResponse(
      { error: "unsupported_engine_io_version", supported: "3" },
      { status: 400 },
    );
  }

  const rawRoom = url.searchParams.get("room");
  let room = GLOBAL_ROOM;
  if (rawRoom !== null) {
    const normalized = normalizeRoom(rawRoom);
    if (!normalized) {
      return jsonResponse({ error: "invalid_room" }, { status: 400 });
    }
    room = normalized;
  }

  if (env.ALLOWED_ORIGINS) {
    const origin = request.headers.get("Origin");
    const allowed = env.ALLOWED_ORIGINS.split(",")
      .map((value) => value.trim())
      .filter(Boolean);
    // Unity's WebSocket client sends no Origin header; only enforce when one
    // is actually present.
    if (origin && allowed.length > 0 && !allowed.includes(origin)) {
      return jsonResponse({ error: "origin_not_allowed" }, { status: 403 });
    }
  }

  const id = env.ROOMS.idFromName(room);
  return await env.ROOMS.get(id).fetch(request);
}

async function handleIce(request: Request, env: Env): Promise<Response> {
  const headers = corsHeaders(request);
  if (request.method === "OPTIONS") {
    return new Response(null, { status: 204, headers });
  }
  if (request.method !== "GET" && request.method !== "POST") {
    return jsonResponse({ error: "method_not_allowed" }, { status: 405, headers });
  }

  // Unauthenticated credential vending is a bandwidth bill waiting to happen:
  // keep this endpoint off unless an operator explicitly enables it.
  const token = env.API_TOKEN?.trim();
  if (!token) {
    return jsonResponse({ error: "not_found" }, { status: 404, headers });
  }
  const auth = request.headers.get("Authorization") ?? "";
  if (!auth.startsWith("Bearer ") || !tokenEquals(auth.slice(7).trim(), token)) {
    return jsonResponse({ error: "unauthorized" }, { status: 401, headers });
  }

  const label = `api-${crypto.randomUUID().replace(/-/g, "").slice(0, 12)}`;
  const config = await buildPeerConfig(env, label);
  return jsonResponse(config, { headers });
}
