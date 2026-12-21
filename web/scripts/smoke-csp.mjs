// Loads pages in headless Chrome and fails when the Report-Only CSP reports any violation, so the policy
// keeps matching what the app really renders and a report in production means a real deviation.
// Chrome comes from CHROME_PATH or the usual install locations; it is driven over the DevTools protocol.
import { spawn } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

const base = process.env.BASE_URL ?? "http://localhost:3000";
const paths = (
  process.env.CSP_PATHS ?? "/ro/login,/en/login,/ro/login?invitation=1,/ro/~offline"
).split(",");

function chromePath() {
  const candidates = [
    process.env.CHROME_PATH,
    "/usr/bin/google-chrome",
    "/usr/bin/google-chrome-stable",
    "/usr/bin/chromium",
    "/usr/bin/chromium-browser",
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
  ];
  const found = candidates.find((path) => path && existsSync(path));
  if (!found) {
    throw new Error("Chrome not found; set CHROME_PATH");
  }
  return found;
}

// A cold Chrome on a shared CI runner can take well over 10 s to open its DevTools port.
const CHROME_START_TIMEOUT_MS = Number(process.env.CHROME_START_TIMEOUT_MS ?? 60_000);

async function devtoolsUrl(profile) {
  const file = join(profile, "DevToolsActivePort");
  const deadline = Date.now() + CHROME_START_TIMEOUT_MS;
  while (Date.now() < deadline) {
    if (chrome.exitCode !== null) {
      throw new Error(
        `Chrome exited with code ${chrome.exitCode} before opening its DevTools port`,
      );
    }
    if (existsSync(file)) {
      const [port, path] = readFileSync(file, "utf8").split("\n");
      if (port && path) {
        return `ws://127.0.0.1:${port}${path}`;
      }
    }
    await sleep(100);
  }
  throw new Error(`Chrome did not open its DevTools port within ${CHROME_START_TIMEOUT_MS} ms`);
}

function connect(url) {
  const socket = new WebSocket(url);
  let nextId = 0;
  const pending = new Map();
  const listeners = [];
  socket.addEventListener("message", (event) => {
    const message = JSON.parse(String(event.data));
    if (message.id !== undefined && pending.has(message.id)) {
      const { resolve, reject } = pending.get(message.id);
      pending.delete(message.id);
      if (message.error) {
        reject(new Error(message.error.message));
      } else {
        resolve(message.result);
      }
    } else {
      for (const listener of listeners) {
        listener(message);
      }
    }
  });
  return new Promise((resolve, reject) => {
    socket.addEventListener("error", () => reject(new Error("DevTools connection failed")));
    socket.addEventListener("open", () =>
      resolve({
        send(method, params = {}, sessionId) {
          const id = ++nextId;
          socket.send(JSON.stringify({ id, method, params, sessionId }));
          return new Promise((res, rej) => pending.set(id, { resolve: res, reject: rej }));
        },
        on(listener) {
          listeners.push(listener);
        },
        close() {
          socket.close();
        },
      }),
    );
  });
}

const recorder = `
  window.__cspViolations = [];
  document.addEventListener("securitypolicyviolation", (e) => {
    window.__cspViolations.push({ directive: e.effectiveDirective, blocked: e.blockedURI, disposition: e.disposition });
  });
`;

async function violationsOf(cdp, path) {
  const { targetId } = await cdp.send("Target.createTarget", { url: "about:blank" });
  const { sessionId } = await cdp.send("Target.attachToTarget", { targetId, flatten: true });
  await cdp.send("Page.enable", {}, sessionId);
  await cdp.send("Page.addScriptToEvaluateOnNewDocument", { source: recorder }, sessionId);
  const loaded = new Promise((resolve) =>
    cdp.on((m) => m.sessionId === sessionId && m.method === "Page.loadEventFired" && resolve()),
  );
  await cdp.send("Page.navigate", { url: new URL(path, base).toString() }, sessionId);
  await Promise.race([loaded, sleep(15_000)]);
  await sleep(1_500); // let hydration and late scripts run
  const { result } = await cdp.send(
    "Runtime.evaluate",
    { expression: "JSON.stringify(window.__cspViolations ?? null)", returnByValue: true },
    sessionId,
  );
  await cdp.send("Target.closeTarget", { targetId });
  const violations = JSON.parse(result.value);
  if (violations === null) {
    throw new Error(`${path}: the violation recorder did not run`);
  }
  return violations;
}

const profile = mkdtempSync(join(tmpdir(), "smoke-csp-"));
const chrome = spawn(
  chromePath(),
  [
    "--headless=new",
    "--no-first-run",
    "--no-default-browser-check",
    "--disable-gpu",
    "--no-sandbox",
    "--remote-debugging-port=0",
    `--user-data-dir=${profile}`,
    "about:blank",
  ],
  { stdio: "ignore" },
);

let failed = false;
try {
  const cdp = await connect(await devtoolsUrl(profile));
  for (const path of paths) {
    const violations = await violationsOf(cdp, path);
    if (violations.length === 0) {
      console.log(`ok   ${path}: no CSP violation`);
    } else {
      failed = true;
      console.error(`FAIL ${path}: ${violations.length} CSP violation(s)`);
      for (const v of violations) {
        console.error(`     ${v.disposition} ${v.directive} ${v.blocked}`);
      }
    }
  }
  cdp.close();
} finally {
  chrome.kill();
  await sleep(200);
  rmSync(profile, { recursive: true, force: true });
}

if (failed) {
  console.error(`\nCSP smoke check failed against ${base}`);
  process.exit(1);
}
console.log(`\nCSP smoke check passed against ${base}`);
