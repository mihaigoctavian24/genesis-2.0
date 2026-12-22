// Runs a command with the fixture stack's public settings in its environment: `node scripts/fixtures/with-env.mjs npm run build`.
import { spawn } from "node:child_process";
import { fixtureEnv } from "./env.mjs";

const [command, ...args] = process.argv.slice(2);
if (!command) {
  console.error("usage: with-env.mjs <command> [args...]");
  process.exit(2);
}
const child = spawn(command, args, { stdio: "inherit", env: { ...process.env, ...fixtureEnv() } });
child.on("exit", (code, signal) => process.exit(code ?? (signal ? 1 : 0)));
