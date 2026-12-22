import { NextRequest } from "next/server";
import { beforeEach, describe, expect, it, vi } from "vitest";

type SetAll = (
  cookies: { name: string; value: string; options: Record<string, unknown> }[],
  headers: Record<string, string>,
) => void;

const state = {
  claims: null as object | null,
  refreshed: false,
  setAll: undefined as SetAll | undefined,
};

vi.mock("@supabase/ssr", () => ({
  createServerClient: (_url: string, _key: string, options: { cookies: { setAll: SetAll } }) => {
    state.setAll = options.cookies.setAll;
    return {
      auth: {
        getClaims: () => {
          if (state.refreshed) {
            state.setAll?.([{ name: "sb-auth-token", value: "fresh", options: { path: "/" } }], {
              "Cache-Control": "private, no-cache, no-store, must-revalidate, max-age=0",
            });
          }
          return Promise.resolve({ data: state.claims ? { claims: state.claims } : null });
        },
      },
    };
  },
}));

process.env.NEXT_PUBLIC_SUPABASE_URL = "http://127.0.0.1:54321";
process.env.NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY = "sb_publishable_test";
process.env.NEXT_PUBLIC_API_BASE_URL = "https://api.test";

const { proxy, config } = await import("./proxy");
const { unstable_doesMiddlewareMatch } = await import("next/experimental/testing/server");

function request(path: string) {
  return new NextRequest(`http://localhost:3000${path}`);
}

beforeEach(() => {
  state.claims = null;
  state.refreshed = false;
});

describe("proxy", () => {
  it("sends a visitor without claims to the sign-in page of the locale, with the original path", async () => {
    const response = await proxy(request("/ro/orar?week=3"));

    expect(response.status).toBe(307);
    const location = new URL(response.headers.get("location") ?? "");
    expect(location.pathname).toBe("/ro/login");
    expect(location.searchParams.get("next")).toBe("/ro/orar?week=3");
    expect(response.headers.get("Cache-Control")).toBe("private, no-store");
    expect(response.headers.get("Content-Security-Policy")).toBe(
      "default-src 'none'; frame-ancestors 'none'",
    );
  });

  it("uses the English sign-in page under /en", async () => {
    const response = await proxy(request("/en"));

    expect(new URL(response.headers.get("location") ?? "").pathname).toBe("/en/login");
  });

  it.each(["/ro/login", "/ro/~offline", "/en/login"])(
    "lets %s through without a session",
    async (path) => {
      const response = await proxy(request(path));

      expect(response.status).toBe(200);
      expect(response.headers.get("Reporting-Endpoints")).toBe('csp="/csp-report"');
    },
  );

  it("passes a request with verified claims and carries the refreshed cookies and cache headers", async () => {
    state.claims = { sub: "u1" };
    state.refreshed = true;

    const response = await proxy(request("/ro/orar"));

    expect(response.status).toBe(200);
    expect(response.cookies.get("sb-auth-token")?.value).toBe("fresh");
    expect(response.headers.get("Cache-Control")).toContain("no-store");
    expect(response.headers.get("Content-Security-Policy")).toContain("connect-src");
  });

  it("keeps refreshed cookies on the sign-in redirect", async () => {
    state.refreshed = true;

    const response = await proxy(request("/ro/orar"));

    expect(response.status).toBe(307);
    expect(response.cookies.get("sb-auth-token")?.value).toBe("fresh");
  });

  it("leaves the locale redirect of the bare root to next-intl", async () => {
    const response = await proxy(request("/"));

    expect(response.status).toBeGreaterThanOrEqual(300);
    expect(new URL(response.headers.get("location") ?? "").pathname).toMatch(/^\/(ro|en)$/);
  });

  it("forwards the refreshed cookies to this request's rendering (WR-04)", async () => {
    state.claims = { sub: "u1" };
    state.refreshed = true;
    const stale = new NextRequest("http://localhost:3000/ro/orar", {
      headers: { cookie: "sb-auth-token=stale" },
    });

    const response = await proxy(stale);

    expect(response.status).toBe(200);
    expect(response.headers.get("x-middleware-request-cookie")).toContain("sb-auth-token=fresh");
    expect(response.headers.get("x-middleware-request-cookie")).not.toContain("stale");
  });

  it("sends a signed-in visitor away from sign-in, to a safe next (IN-14)", async () => {
    state.claims = { sub: "u1" };

    const home = await proxy(request("/ro/login"));
    const next = await proxy(request("/en/login?next=%2Fen%2Forar"));
    const evil = await proxy(request("/ro/login?next=%2F%09%2Fevil.example"));

    expect(new URL(home.headers.get("location") ?? "").pathname).toBe("/ro");
    expect(new URL(next.headers.get("location") ?? "").pathname).toBe("/en/orar");
    const target = new URL(evil.headers.get("location") ?? "");
    expect(target.origin).toBe("http://localhost:3000");
    expect(target.pathname).toBe("/ro");
    expect(home.headers.get("Cache-Control")).toBe("private, no-store");
  });

  it("keeps the second-factor step of sign-in open to a signed-in visitor", async () => {
    state.claims = { sub: "u1" };

    const response = await proxy(request("/ro/login?step=mfa&next=%2Fro"));

    expect(response.status).toBe(200);
  });
});

describe("enforced CSP (D-22)", () => {
  const nonceOf = (response: Response) =>
    /'nonce-([^']+)'/.exec(response.headers.get("Content-Security-Policy") ?? "")?.[1];

  it("gives every signed-in page its own nonce, on the request and on the response", async () => {
    state.claims = { sub: "u1" };

    const first = await proxy(request("/ro"));
    const second = await proxy(request("/ro"));

    expect(nonceOf(first)).toBeTruthy();
    expect(nonceOf(first)).not.toBe(nonceOf(second));
    expect(first.headers.get("x-middleware-request-x-nonce")).toBe(nonceOf(first));
    expect(first.headers.get("x-middleware-request-content-security-policy")).toBe(
      first.headers.get("Content-Security-Policy"),
    );
  });

  it("enforces nonce and strict-dynamic on the signed-in area, without unsafe-inline for scripts", async () => {
    state.claims = { sub: "u1" };

    const response = await proxy(request("/ro/sg"));
    const script = (response.headers.get("Content-Security-Policy") ?? "")
      .split("; ")
      .find((d) => d.startsWith("script-src"));

    expect(script).toContain("'strict-dynamic'");
    expect(script).not.toContain("unsafe-inline");
    expect(response.headers.get("Cache-Control")).toBe("private, no-store");
  });

  it("keeps Trusted Types in a Report-Only policy of their own", async () => {
    state.claims = { sub: "u1" };

    const response = await proxy(request("/ro/sg"));

    expect(response.headers.get("Content-Security-Policy-Report-Only")).toBe(
      "require-trusted-types-for 'script'; report-uri /csp-report; report-to csp",
    );
  });

  it("serves the prerendered pages with hashes and no nonce", async () => {
    const response = await proxy(request("/ro/login"));
    const policy = response.headers.get("Content-Security-Policy") ?? "";

    expect(policy).toContain("script-src 'self'");
    expect(policy).not.toContain("nonce-");
    expect(response.headers.get("x-middleware-request-x-nonce")).toBeNull();
  });
});

describe("proxy matcher (IN-13)", () => {
  const matches = (url: string, headers: Record<string, string[]> = {}) =>
    unstable_doesMiddlewareMatch({ config, url, headers });

  it("skips prefetch requests, which must not mint a nonce", () => {
    expect(matches("/ro/sg", { "next-router-prefetch": ["1"] })).toBe(false);
    expect(matches("/ro/sg", { purpose: ["prefetch"] })).toBe(false);
    expect(matches("/ro/sg", { purpose: ["other"] })).toBe(true);
  });

  it("runs on pages, including paths with a dot in a segment", () => {
    for (const url of ["/", "/ro", "/ro/login", "/ro/users/ana.pop", "/ro/orar/v1.2", "/icons-x"]) {
      expect(matches(url)).toBe(true);
    }
  });

  it("skips framework files, the service worker, the CSP endpoint and static files", () => {
    for (const url of [
      "/_next/static/chunks/a.js",
      "/serwist/sw.js",
      "/csp-report",
      "/manifest.webmanifest",
      "/icons/icon-192.png",
      "/images/login-cover.jpg",
      "/favicon.ico",
    ]) {
      expect(matches(url)).toBe(false);
    }
  });
});
