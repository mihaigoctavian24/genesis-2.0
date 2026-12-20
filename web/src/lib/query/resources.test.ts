import { afterEach, describe, expect, it, vi } from "vitest";
import { makeQueryClient } from "./client";
import { meQuery, staleTime } from "./resources";

describe("staleTime registry", () => {
  it("holds positive finite millisecond values", () => {
    for (const value of Object.values(staleTime)) {
      expect(Number.isFinite(value)).toBe(true);
      expect(value).toBeGreaterThan(0);
    }
  });

  it("sets the current user to 5 minutes and defines a default", () => {
    expect(staleTime.me).toBe(5 * 60_000);
    expect(staleTime.default).toBeGreaterThan(0);
  });

  it("feeds the query client default", () => {
    expect(makeQueryClient().getDefaultOptions().queries?.staleTime).toBe(staleTime.default);
  });

  it("keys the current user query and uses its registered freshness", () => {
    const options = meQuery();
    expect(options.queryKey).toEqual(["me"]);
    expect(options.staleTime).toBe(staleTime.me);
  });
});

describe("meQuery", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.unstubAllEnvs();
    vi.resetModules();
  });

  async function runWith(response: Response) {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", "https://api.test");
    vi.stubGlobal("fetch", () => Promise.resolve(response));
    vi.resetModules();
    const { meQuery: freshMeQuery } = await import("./resources");
    const { ApiError } = await import("@/lib/api/client");
    const queryFn = freshMeQuery().queryFn as () => Promise<unknown>;
    return { run: queryFn, ApiError };
  }

  it("throws an ApiError carrying the status for an empty error body", async () => {
    const { run, ApiError } = await runWith(new Response(null, { status: 401 }));

    const error: unknown = await run().catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as InstanceType<typeof ApiError>).status).toBe(401);
  });

  it("throws an ApiError for a non-JSON gateway page", async () => {
    const { run, ApiError } = await runWith(
      new Response("bad gateway", { status: 502, headers: { "content-type": "text/plain" } }),
    );

    const error: unknown = await run().catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as InstanceType<typeof ApiError>).problem.code).toBe("http.unexpected");
  });

  it("returns the body of a successful answer", async () => {
    const id = "2f6c0a0e-0000-4000-8000-000000000001";
    const { run } = await runWith(
      new Response(JSON.stringify({ id }), {
        status: 200,
        headers: { "content-type": "application/json" },
      }),
    );

    await expect(run()).resolves.toEqual({ id });
  });
});
