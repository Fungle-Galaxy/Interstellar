import { describe, expect, it } from "vitest";
import { buildPeerConfig } from "../src/turn";

async function hmac(secret: string, message: string): Promise<string> {
  const encoder = new TextEncoder();
  const key = await crypto.subtle.importKey(
    "raw",
    encoder.encode(secret),
    { name: "HMAC", hash: "SHA-1" },
    false,
    ["sign"],
  );
  const sig = new Uint8Array(
    await crypto.subtle.sign("HMAC", key, encoder.encode(message)),
  );
  let binary = "";
  for (const byte of sig) binary += String.fromCharCode(byte);
  return btoa(binary);
}

describe("clientPeerConfig", () => {
  it("keeps static TURN credentials even when TURN_SECRET is also set", async () => {
    const config = await buildPeerConfig(
      {
        TURN_SECRET: "global-secret",
        TURN_SERVERS: JSON.stringify([
          {
            urls: "turn:turn.example.com:3478",
            username: "test-user",
            credential: "static-password",
            region: "cn",
          },
        ]),
        STUN_SERVERS: "none",
      },
      "room-sid",
    );

    const turn = config.iceServers.find((server) =>
      JSON.stringify(server.urls).includes("turn:"),
    );
    expect(turn).toBeTruthy();
    expect(turn!.username).toBe("test-user");
    expect(turn!.credential).toBe("static-password");
    expect(turn!.region).toBe("cn");
  });

  it("mints HMAC credentials when the entry has no static pair", async () => {
    const config = await buildPeerConfig(
      {
        TURN_SECRET: "hmac-secret",
        TURN_SERVERS: JSON.stringify([
          { urls: "turn:turn.example.com:3478?transport=udp", region: "cn" },
        ]),
        STUN_SERVERS: "none",
      },
      "room-sid",
    );

    const turn = config.iceServers.find((server) =>
      JSON.stringify(server.urls).includes("turn:"),
    );
    expect(turn).toBeTruthy();
    expect(String(turn!.username)).toMatch(/^\d+:room-sid$/);
    expect(turn!.credential).toBe(
      await hmac("hmac-secret", String(turn!.username)),
    );
  });

  it("drops TLS/TCP TURN URLs the desktop client cannot use", async () => {
    const config = await buildPeerConfig(
      {
        TURN_SECRET: "hmac-secret",
        TURN_SERVERS: JSON.stringify([
          {
            urls: [
              "turns:turn.example.com:5349?transport=tcp",
              "turn:turn.example.com:3478?transport=tcp",
              "turn:turn.example.com:3478?transport=udp",
            ],
            region: "cn",
          },
        ]),
        STUN_SERVERS: "stun:stun.miwifi.com:3478,stun:stun.qq.com:3478",
      },
      "room-sid",
    );

    const serialized = JSON.stringify(config.iceServers);
    expect(serialized).toContain("turn:turn.example.com:3478?transport=udp");
    expect(serialized).not.toContain("turns:");
    expect(serialized).not.toContain("transport=tcp");
    expect(serialized).toContain("stun:stun.miwifi.com:3478");
  });
});
