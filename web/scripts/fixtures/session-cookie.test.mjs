import { createPublicKey, verify } from "node:crypto";
import { combineChunks, stringFromBase64URL } from "@supabase/ssr";
import { describe, expect, it } from "vitest";
import { sessionCookieName } from "./env.mjs";
import {
  decodeSessionCookies,
  generateFixtureKey,
  mintSession,
  sessionCookies,
  splitIntoChunks,
  TEST_USERS,
} from "./session-cookie.mjs";

const key = generateFixtureKey();

function parts(token) {
  const [header, payload, signature] = token.split(".");
  return {
    header: JSON.parse(Buffer.from(header, "base64url").toString()),
    payload: JSON.parse(Buffer.from(payload, "base64url").toString()),
    signature: Buffer.from(signature, "base64url"),
    signed: Buffer.from(`${header}.${payload}`),
  };
}

describe("mintSession", () => {
  it("signs an ES256 token the published key verifies, for an address on the example domain", () => {
    const session = mintSession({ user: "sg", key });
    const { header, payload, signature, signed } = parts(session.access_token);
    expect(header).toMatchObject({ alg: "ES256", kid: key.kid });
    expect(payload).toMatchObject({
      aud: "authenticated",
      aal: "aal2",
      email: "sg@ura.example",
      fixture_user: "sg",
    });
    const publicKey = createPublicKey({ key: key.jwk, format: "jwk" });
    expect(verify("sha256", signed, { key: publicKey, dsaEncoding: "ieee-p1363" }, signature)).toBe(
      true,
    );
  });

  it("stays valid for more than a day, so nothing tries to refresh it", () => {
    const now = Math.floor(Date.now() / 1000);
    const session = mintSession({ user: "sf", key, now });
    expect(session.expires_at).toBeGreaterThanOrEqual(now + 24 * 60 * 60);
    expect(parts(session.access_token).payload.exp).toBe(session.expires_at);
  });

  it("knows every test user and refuses others", () => {
    for (const user of Object.keys(TEST_USERS)) {
      expect(mintSession({ user, key }).user.email).toMatch(/@(stud\.)?ura\.example$/);
    }
    expect(() => mintSession({ user: "nobody", key })).toThrow(/unknown fixture user/);
  });
});

describe("the cookie", () => {
  it("is named like the one @supabase/ssr derives from the URL, whatever the port", () => {
    expect(sessionCookieName("http://127.0.0.1:54321")).toBe("sb-127-auth-token");
    expect(sessionCookieName("http://127.0.0.1:54399")).toBe("sb-127-auth-token");
  });

  it("decodes with the logic of @supabase/ssr", async () => {
    const cookies = sessionCookies({ user: "student", key });
    const byName = new Map(cookies);
    const stored = await combineChunks(
      "sb-127-auth-token",
      async (name) => byName.get(name) ?? null,
    );
    expect(stored.startsWith("base64-")).toBe(true);
    const session = JSON.parse(stringFromBase64URL(stored.slice("base64-".length)));
    expect(session.user.email).toBe("student@stud.ura.example");
    expect(decodeSessionCookies(cookies)).toEqual(session);
  });

  it("splits a long value at 3180 characters and joins back through the real chunker", async () => {
    const value = `base64-${"a".repeat(7000)}`;
    const chunks = splitIntoChunks("sb-127-auth-token", value);
    expect(chunks.map((chunk) => chunk.name)).toEqual([
      "sb-127-auth-token.0",
      "sb-127-auth-token.1",
      "sb-127-auth-token.2",
    ]);
    expect(chunks.every((chunk) => chunk.value.length <= 3180)).toBe(true);
    const byName = new Map(chunks.map((chunk) => [chunk.name, chunk.value]));
    expect(await combineChunks("sb-127-auth-token", async (name) => byName.get(name) ?? null)).toBe(
      value,
    );
  });
});
