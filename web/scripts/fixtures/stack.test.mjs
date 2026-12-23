import { spawn } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import net from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { createServerClient } from "@supabase/ssr";
import { afterEach, describe, expect, it } from "vitest";
import { fixtureEnv } from "./env.mjs";
import { mintSession, readKey, sessionCookies, TEST_USERS } from "./session-cookie.mjs";
import { buildTable, loadModules, PortBusyError, selectRoute, startStack } from "./stack.mjs";

// Ports of their own, so a local Supabase on 54321 and a running stack on 5080 never take part.
let nextPort = 54_410;
const ports = () => ({ supabase: nextPort++, api: nextPort++, web: 3000 });

const started = [];
const temporary = [];
afterEach(async () => {
  while (started.length > 0) {
    await started.pop().close();
  }
  while (temporary.length > 0) {
    rmSync(temporary.pop(), { recursive: true, force: true });
  }
});

async function start(options = {}) {
  const chosen = ports();
  const stack = await startStack({ ...chosen, ...options });
  started.push(stack);
  return { stack, ...chosen, ...options };
}

function dataDir(files) {
  const dir = mkdtempSync(join(tmpdir(), "fixture-data-"));
  temporary.push(dir);
  for (const [name, source] of Object.entries(files)) {
    writeFileSync(join(dir, name), source);
  }
  return dir;
}

const api = (port, path, init = {}) => fetch(`http://127.0.0.1:${port}${path}`, init);

function bearer(user, key) {
  return { Authorization: `Bearer ${mintSession({ user, key }).access_token}` };
}

describe("the Supabase side", () => {
  it("publishes the public key and refuses to issue tokens", async () => {
    const { supabase } = await start();
    const jwks = await (await api(supabase, "/auth/v1/.well-known/jwks.json")).json();
    expect(jwks.keys).toHaveLength(1);
    expect(jwks.keys[0]).toMatchObject({ alg: "ES256", kty: "EC" });
    expect(jwks.keys[0].d).toBeUndefined();
    expect((await api(supabase, "/auth/v1/token", { method: "POST" })).status).toBe(400);
  });

  it("lets the real @supabase/ssr client verify a minted session against it", async () => {
    const { stack, supabase } = await start();
    const cookies = sessionCookies({
      user: "sf",
      key: readKey(stack.keyFile),
      supabase: `http://127.0.0.1:${supabase}`,
    }).map(([name, value]) => ({ name, value }));
    const client = createServerClient(`http://127.0.0.1:${supabase}`, "sb_publishable_test", {
      cookies: { getAll: () => cookies, setAll: () => {} },
    });
    const { data, error } = await client.auth.getClaims();
    expect(error).toBeNull();
    expect(data?.claims.email).toBe("sf@ura.example");
  });
});

describe("the API side", () => {
  it("answers /me for a bearer and 401 without one", async () => {
    const { stack, api: port } = await start();
    const key = readKey(stack.keyFile);
    const me = await api(port, "/api/v1/me", { headers: bearer("sg", key) });
    expect(me.status).toBe(200);
    expect((await me.json()).email).toBe("sg@ura.example");
    expect((await api(port, "/api/v1/me")).status).toBe(401);
    expect((await api(port, "/api/v1/institution")).status).toBe(200);
  });

  it("answers 304 to a matching If-None-Match", async () => {
    const { stack, api: port } = await start();
    const headers = bearer("sg", readKey(stack.keyFile));
    const first = await api(port, "/api/v1/faculties", { headers });
    const etag = first.headers.get("etag");
    expect(etag).toBeTruthy();
    const second = await api(port, "/api/v1/faculties", {
      headers: { ...headers, "If-None-Match": etag },
    });
    expect(second.status).toBe(304);
  });

  it("allows the web origin and only that", async () => {
    const { api: port } = await start();
    const allowed = await api(port, "/api/v1/institution", {
      headers: { Origin: "http://localhost:3000" },
    });
    expect(allowed.headers.get("access-control-allow-origin")).toBe("http://localhost:3000");
    const other = await api(port, "/api/v1/institution", {
      headers: { Origin: "http://evil.example" },
    });
    expect(other.headers.get("access-control-allow-origin")).toBeNull();
  });

  it("logs every request with the origin of the caller", async () => {
    const { stack, api: port } = await start();
    const headers = bearer("sg", readKey(stack.keyFile));
    await api(port, "/api/v1/me", { headers: { ...headers, "X-Source": "ssr" } });
    await api(port, "/api/v1/me", { headers });
    const log = await (await api(port, "/__log")).json();
    expect(log.map((entry) => [entry.path, entry.source])).toEqual([
      ["/api/v1/me", "ssr"],
      ["/api/v1/me", "browser"],
    ]);
    await api(port, "/__log", { method: "DELETE" });
    expect(await (await api(port, "/__log")).json()).toEqual([]);
  });

  it("gives every test user its own /me, matching the minted session", async () => {
    const { stack, api: port } = await start();
    const key = readKey(stack.keyFile);
    for (const [user, account] of Object.entries(TEST_USERS)) {
      const me = await (await api(port, "/api/v1/me", { headers: bearer(user, key) })).json();
      expect({ id: me.id, email: me.email }).toEqual(account);
    }
    const roles = async (user) =>
      (await (await api(port, "/api/v1/me", { headers: bearer(user, key) })).json()).roles.map(
        (grant) => grant.role,
      );
    expect(await roles("sg")).toEqual(["general_secretariat", "faculty_secretariat"]);
    expect(await roles("sf")).toEqual(["faculty_secretariat"]);
    expect(await roles("norole")).toEqual([]);
  });
});

describe("the port", () => {
  it("follows FIXTURE_SUPABASE_PORT in the stack, the build settings and the cookie name", async () => {
    const { supabase } = await start({ supabase: 54_399 });
    expect(supabase).toBe(54_399);
    expect((await api(54_399, "/auth/v1/.well-known/jwks.json")).status).toBe(200);
    const env = JSON.parse(
      await new Promise((resolve, reject) => {
        const child = spawn(
          process.execPath,
          [
            "--input-type=module",
            "-e",
            "import { fixtureEnv, sessionCookieName } from './scripts/fixtures/env.mjs'; console.log(JSON.stringify({ ...fixtureEnv(), cookie: sessionCookieName() }))",
          ],
          {
            cwd: fileURLToPath(new URL("../..", import.meta.url)),
            env: { ...process.env, FIXTURE_SUPABASE_PORT: "54399" },
          },
        );
        let out = "";
        child.stdout.on("data", (part) => (out += part));
        child.on("error", reject);
        child.on("exit", () => resolve(out));
      }),
    );
    expect(env.NEXT_PUBLIC_SUPABASE_URL).toBe("http://127.0.0.1:54399");
    expect(env.cookie).toBe("sb-127-auth-token");
    expect(fixtureEnv().NEXT_PUBLIC_API_BASE_URL).toBe("http://localhost:5080");
  });

  it("stops with a message that names the way out when the port is taken", async () => {
    const taken = ports();
    const blocker = net.createServer();
    await new Promise((resolve) => blocker.listen(taken.supabase, "127.0.0.1", resolve));
    try {
      const attempt = startStack(taken);
      await expect(attempt).rejects.toBeInstanceOf(PortBusyError);
      await expect(attempt).rejects.toThrow(
        `portul ${taken.supabase} e ocupat: rulează \`supabase stop\` sau setează FIXTURE_SUPABASE_PORT`,
      );
    } finally {
      blocker.close();
    }
  });
});

describe("composing the data files", () => {
  const route = (extra = "") =>
    `export const routes = [{ method: "GET", path: "/api/v1/things", body: [1] ${extra}}];\n`;

  it("refuses two files that declare the same route and names both", async () => {
    const dir = dataDir({ "a.mjs": route(), "b.mjs": route() });
    await expect(startStack({ ...ports(), dataDir: dir })).rejects.toThrow(/a\.mjs and b\.mjs/);
  });

  it("allows the same route for different users and scenarios", async () => {
    const modules = await loadModules(
      dataDir({
        "a.mjs": route(),
        "b.mjs": route(', user: "sf"'),
        "c.mjs": route(', scenario: "empty"'),
      }),
    );
    expect(() => buildTable(modules)).not.toThrow();
  });

  it("loads the shipped data files without a clash", async () => {
    const table = buildTable(await loadModules());
    expect(
      table.routes.filter((entry) => entry.path === "/api/v1/me").length,
    ).toBeGreaterThanOrEqual(7);
  });

  it("extends the shared answers instead of redeclaring them", async () => {
    const { api: port, stack } = await start({
      dataDir: dataDir({
        "a.mjs": `export const routes = [{ method: "GET", path: "/api/v1/faculties", body: [{ id: 1 }] }];\n`,
        "b.mjs": `export const extend = [{ method: "GET", path: "/api/v1/faculties", apply: (body) => [...body, { id: 2 }] }];\n`,
        "c.mjs": `export const extend = [{ method: "GET", path: "/api/v1/faculties", apply: (body) => [...body, { id: 3 }] }];\n`,
      }),
    });
    const body = await (
      await api(port, "/api/v1/faculties", { headers: bearer("sg", readKey(stack.keyFile)) })
    ).json();
    expect(body).toEqual([{ id: 1 }, { id: 2 }, { id: 3 }]);
  });

  it("picks the variant of the user, then the scenario, then the generic route", async () => {
    const { api: port, stack } = await start({
      dataDir: dataDir({
        "a.mjs": `export const routes = [
          { method: "GET", path: "/api/v1/x", body: "generic" },
          { method: "GET", path: "/api/v1/x", user: "sf", body: "sf" },
          { method: "GET", path: "/api/v1/x", scenario: "error500", status: 500, body: { code: "boom" } },
          { method: "GET", path: "/api/v1/x", user: "sf", scenario: "error500", status: 500, body: { code: "sf-boom" } },
        ];\n`,
      }),
    });
    const key = readKey(stack.keyFile);
    const get = async (user, scenario) => {
      const response = await api(port, "/api/v1/x", {
        headers: { ...bearer(user, key), ...(scenario ? { "X-Fixture-Scenario": scenario } : {}) },
      });
      return [response.status, await response.json()];
    };
    expect(await get("sg")).toEqual([200, "generic"]);
    expect(await get("sf")).toEqual([200, "sf"]);
    expect(await get("sg", "error500")).toEqual([500, { code: "boom" }]);
    expect(await get("sf", "error500")).toEqual([500, { code: "sf-boom" }]);
    const viaCookie = await api(port, "/api/v1/x", {
      headers: { ...bearer("sg", key), Cookie: "fixture_scenario=error500" },
    });
    expect(viaCookie.status).toBe(500);
  });

  it("prefers a literal path to a parameter one", () => {
    const table = buildTable([
      {
        file: "a",
        routes: [
          { method: "GET", path: "/api/v1/rooms/{id}", body: "param" },
          { method: "GET", path: "/api/v1/rooms/export", body: "literal" },
        ],
        extend: [],
      },
    ]);
    const pick = (pathname) =>
      selectRoute(table, { method: "GET", pathname, user: "sg", scenario: null });
    expect(pick("/api/v1/rooms/export").route.body).toBe("literal");
    expect(pick("/api/v1/rooms/abc")).toMatchObject({
      route: { body: "param" },
      params: { id: "abc" },
    });
  });
});
