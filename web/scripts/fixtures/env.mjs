// The addresses of the fixture stack, derived in one place so the build, the cookie and the stack never disagree
// (the spelling of the hosts is baked into the browser bundle at build time).

const DEFAULT_SUPABASE_PORT = 54321;
const DEFAULT_API_PORT = 5080;
const DEFAULT_WEB_PORT = 3000;

function portOf(name, fallback) {
  const raw = process.env[name];
  if (raw === undefined || raw === "") {
    return fallback;
  }
  const port = Number(raw);
  if (!Number.isInteger(port) || port < 1 || port > 65_535) {
    throw new Error(`${name} must be a TCP port, got "${raw}"`);
  }
  return port;
}

export function supabasePort() {
  return portOf("FIXTURE_SUPABASE_PORT", DEFAULT_SUPABASE_PORT);
}

export function apiPort() {
  return portOf("FIXTURE_API_PORT", DEFAULT_API_PORT);
}

export function webPort() {
  return portOf("FIXTURE_WEB_PORT", DEFAULT_WEB_PORT);
}

export function supabaseUrl(port = supabasePort()) {
  return `http://127.0.0.1:${port}`;
}

export function apiUrl(port = apiPort()) {
  return `http://localhost:${port}`;
}

/**
 * The cookie name @supabase/ssr derives from the Supabase URL: `sb-<first label of the host>-auth-token`.
 * The port never takes part, so every fixture port gives the same name.
 */
export function sessionCookieName(url = supabaseUrl()) {
  return `sb-${new URL(url).hostname.split(".")[0]}-auth-token`;
}

/** The public settings a build or a server needs to talk to the fixture stack. */
export function fixtureEnv() {
  return {
    NEXT_PUBLIC_API_BASE_URL: apiUrl(),
    NEXT_PUBLIC_SUPABASE_URL: supabaseUrl(),
    NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY: "sb_publishable_ci_placeholder",
  };
}

/** The public pages are served and measured without a session: a signed-in visitor is sent away from sign-in. */
export function isAnonymousPath(pathname) {
  return /\/(login|~offline)(\/|$)/.test(pathname);
}
