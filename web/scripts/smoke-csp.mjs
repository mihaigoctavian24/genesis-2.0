// Checks that every page answers with the enforced Content-Security-Policy (script-src without 'unsafe-inline'),
// then loads it in headless Chrome and fails on any violation, so the policy keeps matching what the app really
// renders and a report in production means a real deviation.
// Chrome comes from CHROME_PATH or the usual install locations; it is driven over the DevTools protocol.
//
// Signed-in pages: CSP_SESSION=1 gives every path but the public ones (sign-in, offline) the session cookie of a test
// user (FIXTURE_USER, `sg` by default) minted against the running fixture stack, so CSP_PATHS may list them.
// Dialogs and drawers: CSP_ACTIONS is JSON, `{ "/ro/path": ["selector to click", ...] }`; the selectors are clicked in
// order once the page has loaded, and the violations are read after the last one, so what the dialogs load counts.
import { spawn } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

const base = process.env.BASE_URL ?? "http://localhost:3000";
const paths = (
  process.env.CSP_PATHS ?? "/ro/login,/en/login,/ro/login?invitation=1,/ro/~offline"
).split(",");
const actions = JSON.parse(process.env.CSP_ACTIONS ?? "{}");
const withSession = process.env.CSP_SESSION === "1";
const { isAnonymousPath } = withSession ? await import("./fixtures/env.mjs") : {};
const { sessionCookies } = withSession ? await import("./fixtures/session-cookie.mjs") : {};

/** The session cookies of a path: none for the public pages, and none at all unless CSP_SESSION=1. */
function cookiesOf(path) {
  if (!withSession || isAnonymousPath(new URL(path, base).pathname)) {
    return [];
  }
  return sessionCookies({ user: process.env.FIXTURE_USER ?? "sg" });
}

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
  await cdp.send("Network.enable", {}, sessionId);
  await cdp.send("Network.clearBrowserCookies", {}, sessionId);
  const cookies = cookiesOf(path).map(([name, value]) => ({
    name,
    value,
    url: new URL(base).origin,
  }));
  if (cookies.length > 0) {
    await cdp.send("Network.setCookies", { cookies }, sessionId);
  }
  await cdp.send("Page.addScriptToEvaluateOnNewDocument", { source: recorder }, sessionId);
  const loaded = new Promise((resolve) =>
    cdp.on((m) => m.sessionId === sessionId && m.method === "Page.loadEventFired" && resolve()),
  );
  await cdp.send("Page.navigate", { url: new URL(path, base).toString() }, sessionId);
  await Promise.race([loaded, sleep(15_000)]);
  await sleep(1_500); // let hydration and late scripts run
  for (const selector of actions[path] ?? []) {
    const { result: clicked } = await cdp.send(
      "Runtime.evaluate",
      {
        expression: `(() => { const el = document.querySelector(${JSON.stringify(selector)}); if (!el) return false; el.click(); return true; })()`,
        returnByValue: true,
      },
      sessionId,
    );
    if (clicked.value !== true) {
      await cdp.send("Target.closeTarget", { targetId });
      throw new Error(`${path}: nothing matches the action selector ${selector}`);
    }
    await sleep(800); // the dialog opens, and what it loads is part of the page
  }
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
  // The Trusted Types probe is Report-Only on purpose: Next.js itself writes to a sink, and its reports are the
  // to-do list for enforcing them later. Everything else, enforced or reported, is a deviation.
  return violations.filter((v) => v.directive !== "require-trusted-types-for");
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

/** The enforced header of a path, and the problems with it. */
async function headerProblems(path) {
  const cookie = cookiesOf(path)
    .map(([name, value]) => `${name}=${value}`)
    .join("; ");
  const response = await fetch(new URL(path, base), {
    redirect: "manual",
    headers: cookie ? { Cookie: cookie } : {},
  });
  const policy = response.headers.get("content-security-policy") ?? "";
  const script = policy.split(/;\s*/).find((directive) => directive.startsWith("script-src"));
  const problems = [];
  if (!script) {
    problems.push("no enforced script-src");
  } else if (script.includes("'unsafe-inline'")) {
    problems.push(`script-src allows unsafe-inline: ${script}`);
  }
  if (!response.headers.has("content-security-policy-report-only")) {
    problems.push("no Report-Only Trusted Types probe");
  }
  return problems;
}

let failed = false;
try {
  const cdp = await connect(await devtoolsUrl(profile));
  for (const path of paths) {
    const problems = await headerProblems(path);
    if (problems.length > 0) {
      failed = true;
      console.error(`FAIL ${path}: ${problems.join("; ")}`);
      continue;
    }
    console.log(`ok   ${path}: enforced Content-Security-Policy, no unsafe-inline for scripts`);
    let violations;
    try {
      violations = await violationsOf(cdp, path);
    } catch (error) {
      failed = true;
      console.error(`FAIL ${error instanceof Error ? error.message : error}`);
      continue;
    }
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
