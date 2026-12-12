import { cloudflareTest } from "@cloudflare/vitest-plugin";
import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    testTimeout: 15_000,
  },
  plugins: [
    cloudflareTest({
      wrangler: { configPath: "./wrangler.toml" },
      miniflare: {
        bindings: {
          SERVER_NAME: "Interstellar Edge Test",
          TURN_SECRET: "test-secret-do-not-use",
          TURN_SERVERS: JSON.stringify([
            {
              urls: "turn:turn.test:3478?transport=udp",
              region: "test",
            },
          ]),
          TURN_TTL_SECONDS: "3600",
          MAX_ROOM_MEMBERS: "4",
        },
      },
    }),
  ],
});
