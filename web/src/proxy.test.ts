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

const { proxy } = await import("./proxy");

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
    expect(response.headers.has("Content-Security-Policy-Report-Only")).toBe(true);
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
    expect(response.headers.get("Content-Security-Policy-Report-Only")).toContain("connect-src");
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
});
