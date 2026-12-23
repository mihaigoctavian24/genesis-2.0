// Starts the fixture stack and then the standalone web server on top of it; used by Lighthouse CI and Playwright
// as the server command. The web build must have been made with the fixture stack's addresses
// (`npm run build:fixture`, or the same values in the environment as CI sets).
import { spawn } from "node:child_process";
import { webPort } from "./fixtures/env.mjs";
import { startStack } from "./fixtures/stack.mjs";

let stack;
try {
  stack = await startStack();
} catch (error) {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
}

const server = spawn("bash", ["scripts/start-standalone.sh", String(webPort())], {
  stdio: "inherit",
});

let stopping = false;
async function stop(code) {
  if (stopping) {
    return;
  }
  stopping = true;
  server.kill("SIGTERM");
  await stack.close();
  process.exit(code);
}
process.on("SIGINT", () => void stop(0));
process.on("SIGTERM", () => void stop(0));
server.on("exit", (code) => void stop(code ?? 0));
