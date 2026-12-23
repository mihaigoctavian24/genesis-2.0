// The fixture stack: a fake Supabase (the JWKS the proxy verifies tokens with) and a recorded API, both on the
// loopback interface and without dependencies, so Lighthouse, Playwright and the CSP smoke can open signed-in
// pages without real services. Nothing under src/ knows it exists.
//
//   node scripts/fixtures/stack.mjs          # FIXTURE_SUPABASE_PORT (54321) and FIXTURE_API_PORT (5080)
//
// Routes come from scripts/fixtures/data/*.ts: `routes` (an answer per method and path, optionally for one test
// user and/or one scenario) and `extend` (functions that change the shared answers, such as /me and /faculties).
import { createHash } from "node:crypto";
import { readdirSync } from "node:fs";
import { createServer } from "node:http";
import net from "node:net";
import { dirname, join } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import {
  apiPort,
  fixtureEnv,
  sessionCookieName,
  supabasePort,
  supabaseUrl,
  webPort,
} from "./env.mjs";
import { generateFixtureKey, keyFilePath, removeKeyFile, writeKeyFile } from "./session-cookie.mjs";

export { fixtureEnv, sessionCookieName };

const DATA_DIR = join(dirname(fileURLToPath(import.meta.url)), "data");
const ALLOWED_HEADERS =
  "Authorization, Content-Type, If-None-Match, If-Match, Idempotency-Key, X-Source, X-Fixture-Scenario, X-Correlation-Id";

/** `/api/v1/faculties/{id}` as a matcher; a parameter matches one segment. */
function compilePath(template) {
  const names = [];
  const source = template
    .split("/")
    .map((segment) => {
      const parameter = /^\{(.+)\}$/.exec(segment);
      if (parameter) {
        names.push(parameter[1]);
        return "([^/]+)";
      }
      return segment.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
    })
    .join("/");
  const literals = template
    .split("/")
    .filter((segment) => segment && !/^\{.+\}$/.test(segment)).length;
  return { regex: new RegExp(`^${source}/?$`), names, literals };
}

/** The data files, in name order, with their routes and extensions. */
export async function loadModules(dir = DATA_DIR) {
  const files = readdirSync(dir)
    .filter((name) => /\.(ts|mjs|js)$/.test(name) && !/\.test\./.test(name))
    .sort();
  const modules = [];
  for (const file of files) {
    const loaded = await import(pathToFileURL(join(dir, file)).href);
    modules.push({ file, routes: loaded.routes ?? [], extend: loaded.extend ?? [] });
  }
  return modules;
}

/**
 * The route table. Two files that declare the same method, path, user and scenario are a mistake that would make
 * the answer depend on load order, so the table refuses to build and names both files.
 */
export function buildTable(modules) {
  const seen = new Map();
  const routes = [];
  const extensions = [];
  for (const { file, routes: own, extend } of modules) {
    for (const route of own) {
      const key = [route.method, route.path, route.user ?? "", route.scenario ?? ""].join(" | ");
      if (seen.has(key)) {
        throw new Error(
          `duplicate fixture route ${route.method} ${route.path} (user: ${route.user ?? "-"}, scenario: ${route.scenario ?? "-"}) in ${seen.get(key)} and ${file}`,
        );
      }
      seen.set(key, file);
      routes.push({ ...route, file, ...compilePath(route.path) });
    }
    for (const extension of extend) {
      extensions.push({ ...extension, file, ...compilePath(extension.path) });
    }
  }
  return { routes, extensions };
}

/** The most specific route for a request: user and scenario matches beat a generic one, literal paths beat parameters. */
export function selectRoute(table, { method, pathname, user, scenario }) {
  let best = null;
  for (const route of table.routes) {
    if (route.method !== method) {
      continue;
    }
    const match = route.regex.exec(pathname);
    if (!match) {
      continue;
    }
    if (route.user !== undefined && route.user !== user) {
      continue;
    }
    if (route.scenario !== undefined && route.scenario !== scenario) {
      continue;
    }
    const score = (route.scenario === undefined ? 0 : 4) + (route.user === undefined ? 0 : 2);
    if (
      best === null ||
      score > best.score ||
      (score === best.score && route.literals > best.route.literals)
    ) {
      const params = Object.fromEntries(route.names.map((name, index) => [name, match[index + 1]]));
      best = { route, score, params };
    }
  }
  return best;
}

/** The body of a selected route with the extensions of every file applied, in file order. */
export function bodyOf(table, selected, context, request) {
  const { route } = selected;
  let body = typeof route.body === "function" ? route.body(context) : route.body;
  for (const extension of table.extensions) {
    if (
      extension.method === request.method &&
      extension.regex.test(request.pathname) &&
      (extension.user === undefined || extension.user === context.user)
    ) {
      body = extension.apply(body, context);
    }
  }
  return body;
}

function claimsOf(authorization) {
  const token = /^Bearer (.+)$/i.exec(authorization ?? "")?.[1];
  const payload = token?.split(".")[1];
  if (!payload) {
    return null;
  }
  try {
    return JSON.parse(Buffer.from(payload, "base64url").toString("utf8"));
  } catch {
    return null;
  }
}

function cookieOf(header, name) {
  for (const part of (header ?? "").split(";")) {
    const [key, ...rest] = part.trim().split("=");
    if (key === name) {
      return decodeURIComponent(rest.join("="));
    }
  }
  return null;
}

function problem(status, code, title) {
  return { type: "about:blank", title, status, code, traceId: "fixture" };
}

/** True when something already accepts connections on the port (a local Supabase on 54321, for instance). */
function isBusy(port, host) {
  return new Promise((resolve) => {
    const socket = net.connect({ port, host });
    socket.once("connect", () => {
      socket.destroy();
      resolve(true);
    });
    socket.once("error", () => resolve(false));
  });
}

function listen(server, port, host) {
  return new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(port, host, () => {
      server.off("error", reject);
      resolve();
    });
  });
}

export class PortBusyError extends Error {
  constructor(port, variable) {
    super(`portul ${port} e ocupat: rulează \`supabase stop\` sau setează ${variable}`);
    this.name = "PortBusyError";
  }
}

/**
 * Starts both servers. Returns `{ close, log, env }`; `log` is the request log the API keeps in memory.
 * Options default to the environment (FIXTURE_SUPABASE_PORT, FIXTURE_API_PORT, FIXTURE_WEB_PORT).
 */
export async function startStack({
  supabase = supabasePort(),
  api = apiPort(),
  web = webPort(),
  dataDir = DATA_DIR,
  keyFile = keyFilePath(supabase),
} = {}) {
  const table = buildTable(await loadModules(dataDir));
  const key = generateFixtureKey();

  for (const [port, host, variable] of [
    [supabase, "127.0.0.1", "FIXTURE_SUPABASE_PORT"],
    [api, "127.0.0.1", "FIXTURE_API_PORT"],
  ]) {
    if (await isBusy(port, host)) {
      throw new PortBusyError(port, variable);
    }
  }

  const origins = new Set([
    `http://localhost:${web}`,
    `http://127.0.0.1:${web}`,
    ...(process.env.FIXTURE_WEB_ORIGINS?.split(",") ?? []),
  ]);
  const log = [];
  let defaultScenario = null;

  function cors(request, response) {
    const origin = request.headers.origin;
    if (origin && origins.has(origin)) {
      response.setHeader("Access-Control-Allow-Origin", origin);
      response.setHeader("Vary", "Origin");
      response.setHeader("Access-Control-Allow-Headers", ALLOWED_HEADERS);
      response.setHeader("Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE, OPTIONS");
      response.setHeader("Access-Control-Expose-Headers", "ETag, X-Correlation-Id");
    }
  }

  function json(request, response, status, body, headers = {}) {
    cors(request, response);
    const text = body === undefined ? "" : JSON.stringify(body);
    response.writeHead(status, {
      "Content-Type": status >= 400 ? "application/problem+json" : "application/json",
      ...headers,
    });
    response.end(status === 304 || status === 204 ? undefined : text);
  }

  const supabaseServer = createServer((request, response) => {
    const { pathname } = new URL(request.url ?? "/", "http://fixture");
    if (request.method === "OPTIONS") {
      cors(request, response);
      response.writeHead(204).end();
    } else if (request.method === "GET" && pathname === "/auth/v1/.well-known/jwks.json") {
      json(request, response, 200, { keys: [key.jwk] });
    } else if (request.method === "POST" && pathname === "/auth/v1/token") {
      // A session is never renewed: the cookies are minted fresh for every run.
      json(request, response, 400, {
        error: "invalid_grant",
        error_description: "the fixture Supabase does not issue tokens",
      });
    } else if (request.method === "POST" && pathname === "/auth/v1/logout") {
      json(request, response, 204);
    } else {
      json(request, response, 404, { error: "not_found", error_description: pathname });
    }
  });

  async function readBody(request) {
    const chunks = [];
    for await (const part of request) {
      chunks.push(part);
    }
    return Buffer.concat(chunks).toString("utf8");
  }

  const apiHandler = async (request, response) => {
    const url = new URL(request.url ?? "/", "http://fixture");
    const { pathname } = url;
    const method = request.method ?? "GET";
    if (method === "OPTIONS") {
      cors(request, response);
      response.writeHead(204).end();
      return;
    }
    if (pathname === "/__log") {
      if (method === "DELETE") {
        log.length = 0;
      }
      json(request, response, 200, log);
      return;
    }
    if (pathname === "/__scenario" && method === "POST") {
      defaultScenario = JSON.parse((await readBody(request)) || "{}").scenario ?? null;
      json(request, response, 200, { scenario: defaultScenario });
      return;
    }

    const claims = claimsOf(request.headers.authorization);
    const user = claims?.fixture_user ?? "sg";
    const scenario =
      request.headers["x-fixture-scenario"] ??
      cookieOf(request.headers.cookie, "fixture_scenario") ??
      defaultScenario;
    const source = request.headers["x-source"] === "ssr" ? "ssr" : "browser";
    const entry = { method, path: pathname, query: url.search, source, user, scenario, status: 0 };
    log.push(entry);

    const selected = selectRoute(table, { method, pathname, user, scenario });
    if (!selected) {
      entry.status = 404;
      json(
        request,
        response,
        404,
        problem(404, "fixture.not_found", `no fixture for ${method} ${pathname}`),
      );
      return;
    }
    if (claims === null && selected.route.public !== true) {
      entry.status = 401;
      json(request, response, 401, problem(401, "auth.unauthenticated", "Unauthorized"));
      return;
    }

    const context = { params: selected.params, query: url.searchParams, user, scenario };
    const body = bodyOf(table, selected, context, { method, pathname });
    const status = selected.route.status ?? 200;
    const headers = {};
    if (method === "GET" && status === 200 && selected.route.etag !== false) {
      headers.ETag =
        selected.route.etag ??
        `"${createHash("sha256").update(JSON.stringify(body)).digest("hex").slice(0, 16)}"`;
      if (request.headers["if-none-match"] === headers.ETag) {
        entry.status = 304;
        json(request, response, 304, undefined, headers);
        return;
      }
    }
    entry.status = status;
    json(request, response, status, body, headers);
  };

  // `localhost` can resolve to either loopback family, so the API answers on both.
  const apiServers = [createServer(apiHandler), createServer(apiHandler)];
  const closers = [];
  async function closeAll() {
    for (const server of [supabaseServer, ...apiServers]) {
      if (server.listening) {
        await new Promise((resolve) => {
          server.close(() => resolve());
          server.closeAllConnections();
        });
      }
    }
    removeKeyFile(keyFile);
    for (const close of closers) {
      close();
    }
  }

  try {
    await listen(supabaseServer, supabase, "127.0.0.1");
    await listen(apiServers[0], api, "127.0.0.1");
    await listen(apiServers[1], api, "::1").catch(() => undefined);
    writeKeyFile(key, keyFile);
  } catch (error) {
    await closeAll();
    if (error?.code === "EADDRINUSE") {
      throw new PortBusyError(error.port ?? supabase, "FIXTURE_SUPABASE_PORT");
    }
    throw error;
  }

  return {
    log,
    keyFile,
    env: { ...fixtureEnv(), NEXT_PUBLIC_SUPABASE_URL: supabaseUrl(supabase) },
    close: closeAll,
  };
}

const isMain = process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url;
if (isMain) {
  try {
    const stack = await startStack();
    console.log(
      `fixture stack: Supabase on ${supabaseUrl()}, API on http://localhost:${apiPort()} (Ctrl-C to stop)`,
    );
    const stop = async () => {
      await stack.close();
      process.exit(0);
    };
    process.on("SIGINT", stop);
    process.on("SIGTERM", stop);
  } catch (error) {
    console.error(error instanceof Error ? error.message : error);
    process.exit(1);
  }
}
