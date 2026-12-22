import { NextRequest } from "next/server";
import { afterAll, beforeAll, describe, expect, it, vi } from "vitest";

type CookieOptions = { path?: string; sameSite?: string; secure?: boolean };

// The mocked Supabase client writes its session cookies the way @supabase/ssr does: the configured
// cookieOptions are merged under the library's own `path: "/"`.
vi.mock("@supabase/ssr", () => ({
  createServerClient: (
    _url: string,
    _key: string,
    options: {
      cookieOptions: CookieOptions;
      cookies: {
        setAll: (c: { name: string; value: string; options: CookieOptions }[], h: object) => void;
      };
    },
  ) => ({
    auth: {
      getClaims: () => {
        options.cookies.setAll(
          [
            {
              name: "sb-session-auth-token",
              value: "fresh",
              options: { path: "/", ...options.cookieOptions },
            },
          ],
          {},
        );
        return Promise.resolve({ data: { claims: { sub: "u1" } } });
      },
    },
  }),
}));

beforeAll(() => {
  vi.stubEnv("NODE_ENV", "production");
  vi.stubEnv("NEXT_PUBLIC_SUPABASE_URL", "https://auth.example.test");
  vi.stubEnv("NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY", "sb_publishable_test");
  vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", "https://api.example.test");
});
afterAll(() => {
  vi.unstubAllEnvs();
});

function attributes(setCookie: string): Map<string, string> {
  const [first, ...rest] = setCookie.split(";").map((part) => part.trim());
  const map = new Map<string, string>([["name", first?.split("=")[0] ?? ""]]);
  for (const part of rest) {
    const [key, value = ""] = part.split("=");
    map.set((key ?? "").toLowerCase(), value.toLowerCase());
  }
  return map;
}

describe("cookies the proxy sets (D-23)", () => {
  it("gives every Set-Cookie SameSite=Lax, Path=/ and Secure over HTTPS", async () => {
    vi.resetModules();
    const { proxy } = await import("@/proxy");

    const response = await proxy(new NextRequest("https://app.example.test/en/sg"));
    const cookies = response.headers.getSetCookie().map(attributes);
    const names = cookies.map((cookie) => cookie.get("name"));

    // The locale cookie and the session cookie are the proxy's; `theme` and `active_role` are written in the browser
    // with the same attributes (lib/theme/theme.ts `themeCookie`, the role switch).
    expect(names).toContain("NEXT_LOCALE");
    expect(names).toContain("sb-session-auth-token");
    for (const cookie of cookies) {
      expect(cookie.get("samesite"), `${cookie.get("name")} SameSite`).toBe("lax");
      expect(cookie.get("path"), `${cookie.get("name")} Path`).toBe("/");
      expect(cookie.has("secure"), `${cookie.get("name")} Secure`).toBe(true);
    }
  });

  it("builds the theme cookie with the same attributes", async () => {
    const { themeCookie } = await import("@/lib/theme/theme");

    const cookie = attributes(themeCookie("dark", true));

    expect(cookie.get("samesite")).toBe("lax");
    expect(cookie.get("path")).toBe("/");
    expect(cookie.has("secure")).toBe(true);
  });
});
