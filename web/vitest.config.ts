import { fileURLToPath } from "node:url";
import { defineConfig } from "vitest/config";

export default defineConfig({
  resolve: {
    alias: { "@": fileURLToPath(new URL("./src", import.meta.url)) },
  },
  test: {
    environment: "node",
    // The lint-rule tests start a typed ESLint program over the whole project on their first call; on a shared CI
    // runner that took 7 s with the shell added, over the 5 s default.
    testTimeout: 30_000,
    server: { deps: { inline: ["next-intl"] } },
    include: ["src/**/*.test.{ts,tsx}", "scripts/**/*.test.mjs"],
    exclude: ["e2e/**", "node_modules/**", ".next/**"],
  },
});
