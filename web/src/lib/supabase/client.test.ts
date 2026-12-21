import { afterEach, describe, expect, it, vi } from "vitest";

const createBrowserClient = vi.fn<(...args: unknown[]) => object>(() => ({ kind: "browser" }));
const createServerClient = vi.fn<(...args: unknown[]) => object>(() => ({ kind: "server" }));
vi.mock("@supabase/ssr", () => ({ createBrowserClient, createServerClient }));
vi.mock("next/headers", () => ({
  cookies: () => Promise.resolve({ getAll: () => [], set: vi.fn() }),
}));

function optionsOf(mock: typeof createBrowserClient): { cookieOptions: Record<string, unknown> } {
  const call = mock.mock.calls.at(-1);
  return call?.[2] as { cookieOptions: Record<string, unknown> };
}

afterEach(() => {
  vi.unstubAllEnvs();
  vi.resetModules();
  vi.clearAllMocks();
});

function configure(nodeEnv: string) {
  vi.stubEnv("NODE_ENV", nodeEnv);
  vi.stubEnv("NEXT_PUBLIC_SUPABASE_URL", "http://127.0.0.1:54321");
  vi.stubEnv("NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY", "sb_publishable_test");
}

describe("env helpers", () => {
  it("name the missing variable", async () => {
    vi.stubEnv("NEXT_PUBLIC_SUPABASE_URL", "");
    vi.stubEnv("NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY", "");
    const { supabaseUrl, supabasePublishableKey } = await import("./env");

    expect(() => supabaseUrl()).toThrow("NEXT_PUBLIC_SUPABASE_URL");
    expect(() => supabasePublishableKey()).toThrow("NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY");
  });
});

describe("session client factories", () => {
  it("mark the cookies Secure in production, Lax, and not HttpOnly", async () => {
    configure("production");
    const { createBrowserSupabase } = await import("./client");
    const { createServerSupabase } = await import("./server");
    const { createProxySupabase } = await import("./proxy");

    createBrowserSupabase();
    await createServerSupabase();
    createProxySupabase({ cookies: { getAll: () => [] } } as never, {} as never);

    for (const mock of [createBrowserClient, createServerClient]) {
      const { cookieOptions } = optionsOf(mock);
      expect(cookieOptions.secure).toBe(true);
      expect(cookieOptions.sameSite).toBe("lax");
      expect(cookieOptions.httpOnly).toBeUndefined();
    }
    expect(createServerClient).toHaveBeenCalledTimes(2);
  });

  it("leave the cookies without Secure outside production", async () => {
    configure("development");
    const { createBrowserSupabase } = await import("./client");

    createBrowserSupabase();

    expect(optionsOf(createBrowserClient).cookieOptions.secure).toBe(false);
  });

  it("keep one browser client per page", async () => {
    configure("development");
    const { createBrowserSupabase } = await import("./client");

    expect(createBrowserSupabase()).toBe(createBrowserSupabase());
    expect(createBrowserClient).toHaveBeenCalledTimes(1);
  });
});

describe("isPublicPath", () => {
  it("covers the sign-in and offline pages of every locale only", async () => {
    const { isPublicPath } = await import("./proxy");

    for (const path of ["/ro/login", "/en/login", "/ro/~offline", "/en/~offline"]) {
      expect(isPublicPath(path)).toBe(true);
    }
    for (const path of ["/ro", "/ro/orar", "/ro/loginx", "/login", "/fr/login"]) {
      expect(isPublicPath(path)).toBe(false);
    }
  });
});
