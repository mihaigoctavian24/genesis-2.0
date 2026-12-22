// Mints the session cookie of a test user in the format @supabase/ssr reads: `base64-` + base64url(JSON session),
// split into chunks of 3180 characters (`name.0`, `name.1`...). The access token is an ES256 JWT signed with the
// key the fixture stack generated at start and publishes in its JWKS.
import {
  createPublicKey,
  generateKeyPairSync,
  createPrivateKey,
  randomUUID,
  sign,
} from "node:crypto";
import { existsSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { sessionCookieName, supabasePort, supabaseUrl } from "./env.mjs";

const BASE64_PREFIX = "base64-";
const MAX_CHUNK_SIZE = 3180;
const DAY_SECONDS = 24 * 60 * 60;

/** The test users: the ids and addresses match the `/me` variants of data/base.ts. Every address is fictional. */
export const TEST_USERS = {
  sg: { id: "11111111-1111-4111-8111-000000000001", email: "sg@ura.example" },
  sf: { id: "11111111-1111-4111-8111-000000000002", email: "sf@ura.example" },
  admin: { id: "11111111-1111-4111-8111-000000000003", email: "admin@ura.example" },
  teacher: { id: "11111111-1111-4111-8111-000000000004", email: "teacher@ura.example" },
  student: { id: "11111111-1111-4111-8111-000000000005", email: "student@stud.ura.example" },
  dean: { id: "11111111-1111-4111-8111-000000000006", email: "dean@ura.example" },
  norole: { id: "11111111-1111-4111-8111-000000000007", email: "norole@ura.example" },
};

/** The key file the stack writes for the processes that mint cookies (Lighthouse's script, Playwright). */
export function keyFilePath(port = supabasePort()) {
  return process.env.FIXTURE_KEY_FILE ?? join(tmpdir(), `genesis-fixture-key-${port}.json`);
}

/** A fresh ES256 key with the `kid` its JWKS entry carries. */
export function generateFixtureKey() {
  const { privateKey, publicKey } = generateKeyPairSync("ec", { namedCurve: "P-256" });
  const kid = randomUUID();
  return {
    kid,
    privateKeyPem: privateKey.export({ type: "pkcs8", format: "pem" }),
    jwk: { ...publicKey.export({ format: "jwk" }), kid, alg: "ES256", use: "sig" },
  };
}

export function writeKeyFile(key, path = keyFilePath()) {
  writeFileSync(path, JSON.stringify({ kid: key.kid, privateKeyPem: key.privateKeyPem }), {
    mode: 0o600,
  });
}

export function removeKeyFile(path = keyFilePath()) {
  rmSync(path, { force: true });
}

export function readKey(path = keyFilePath()) {
  if (!existsSync(path)) {
    throw new Error(`the fixture stack is not running: no key file at ${path}`);
  }
  const { kid, privateKeyPem } = JSON.parse(readFileSync(path, "utf8"));
  const jwk = createPublicKey(createPrivateKey(privateKeyPem)).export({ format: "jwk" });
  return { kid, privateKeyPem, jwk: { ...jwk, kid, alg: "ES256", use: "sig" } };
}

const base64url = (value) => Buffer.from(value).toString("base64url");

function signJwt(claims, key) {
  const header = base64url(JSON.stringify({ alg: "ES256", typ: "JWT", kid: key.kid }));
  const payload = base64url(JSON.stringify(claims));
  const signature = sign("sha256", Buffer.from(`${header}.${payload}`), {
    key: createPrivateKey(key.privateKeyPem),
    dsaEncoding: "ieee-p1363",
  });
  return `${header}.${payload}.${base64url(signature)}`;
}

/**
 * The session of a test user: `{ ...session }` as the Supabase client stores it. `expires_at` is more than a day
 * ahead, so neither the proxy nor the browser tries to refresh it.
 */
export function mintSession({
  user = "sg",
  key = readKey(),
  aal = "aal2",
  supabase = supabaseUrl(),
  now = Math.floor(Date.now() / 1000),
} = {}) {
  const account = TEST_USERS[user];
  if (!account) {
    throw new Error(`unknown fixture user "${user}"; known: ${Object.keys(TEST_USERS).join(", ")}`);
  }
  const expiresAt = now + 2 * DAY_SECONDS;
  const accessToken = signJwt(
    {
      iss: `${supabase}/auth/v1`,
      sub: account.id,
      aud: "authenticated",
      role: "authenticated",
      iat: now,
      exp: expiresAt,
      aal,
      amr: [{ method: "totp", timestamp: now }],
      session_id: randomUUID(),
      email: account.email,
      app_metadata: {},
      user_metadata: {},
      fixture_user: user,
    },
    key,
  );
  return {
    access_token: accessToken,
    token_type: "bearer",
    expires_in: 2 * DAY_SECONDS,
    expires_at: expiresAt,
    refresh_token: `fixture-refresh-${user}`,
    user: {
      id: account.id,
      aud: "authenticated",
      role: "authenticated",
      email: account.email,
      app_metadata: {},
      user_metadata: {},
      created_at: new Date(now * 1000).toISOString(),
    },
  };
}

/** Splits the stored value the way @supabase/ssr does (the value is base64url, so URI encoding changes nothing). */
export function splitIntoChunks(name, value) {
  if (encodeURIComponent(value).length <= MAX_CHUNK_SIZE) {
    return [{ name, value }];
  }
  const chunks = [];
  for (let start = 0; start < value.length; start += MAX_CHUNK_SIZE) {
    chunks.push({
      name: `${name}.${chunks.length}`,
      value: value.slice(start, start + MAX_CHUNK_SIZE),
    });
  }
  return chunks;
}

/** The `[name, value]` pairs of the session cookie of a test user. */
export function sessionCookies(options = {}) {
  const session = mintSession(options);
  const stored = BASE64_PREFIX + base64url(JSON.stringify(session));
  return splitIntoChunks(sessionCookieName(options.supabase), stored).map(({ name, value }) => [
    name,
    value,
  ]);
}

/** Reads the cookies back the way @supabase/ssr does: joins the chunks, strips the prefix, parses the JSON. */
export function decodeSessionCookies(cookies, name = sessionCookieName()) {
  const byName = new Map(cookies);
  let joined = byName.get(name);
  if (!joined) {
    const parts = [];
    for (let index = 0; byName.has(`${name}.${index}`); index++) {
      parts.push(byName.get(`${name}.${index}`));
    }
    joined = parts.join("");
  }
  if (!joined.startsWith(BASE64_PREFIX)) {
    throw new Error("the session cookie does not start with base64-");
  }
  return JSON.parse(Buffer.from(joined.slice(BASE64_PREFIX.length), "base64url").toString("utf8"));
}
