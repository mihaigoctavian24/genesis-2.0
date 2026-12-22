import { afterEach, describe, expect, it, vi } from "vitest";
import { makeQueryClient } from "./client";
import { institutionQuery, meQuery, staleTime } from "./resources";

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

  it("declares a window for every resource family of the data screens", () => {
    expect(staleTime).toMatchObject({
      reference: 15 * 60_000,
      calendar: 5 * 60_000,
      dashboard: 30_000,
      occupancy: 30_000,
      bookings: 15_000,
      checklist: 30_000,
      users: 60_000,
      offerings: 60_000,
      imports: 5_000,
      rules: 60_000,
    });
  });

  it("feeds the query client default", () => {
    expect(makeQueryClient().getDefaultOptions().queries?.staleTime).toBe(staleTime.default);
  });

  it("registers a long freshness window for the institution record", () => {
    const options = institutionQuery();
    expect(options.queryKey).toEqual(["institution"]);
    expect(options.staleTime).toBe(staleTime.institution);
    expect(staleTime.institution).toBeGreaterThanOrEqual(staleTime.me);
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

describe("institutionQuery", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.unstubAllEnvs();
    vi.resetModules();
  });

  it("calls GET /institution without an Authorization header", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", "https://api.test");
    const seen: Request[] = [];
    vi.stubGlobal("fetch", (input: Request) => {
      seen.push(input);
      return Promise.resolve(
        new Response(JSON.stringify({ shortName: "URA" }), {
          status: 200,
          headers: { "content-type": "application/json" },
        }),
      );
    });
    vi.resetModules();
    const { institutionQuery: fresh } = await import("./resources");

    const run = fresh().queryFn as () => Promise<unknown>;
    await expect(run()).resolves.toEqual({ shortName: "URA" });

    expect(seen[0]?.url).toBe("https://api.test/api/v1/institution");
    expect(seen[0]?.headers.has("Authorization")).toBe(false);
  });
});

describe("retryUnlessDecided (IN-15)", () => {
  it("does not retry 401 and 403, retries other failures twice", async () => {
    const { ApiError } = await import("@/lib/api/client");
    const { retryUnlessDecided } = await import("./resources");
    const problem = (status: number) =>
      new ApiError({ status, title: "x", code: "x", traceId: "t" }, status);

    expect(retryUnlessDecided(0, problem(401))).toBe(false);
    expect(retryUnlessDecided(0, problem(403))).toBe(false);
    expect(retryUnlessDecided(0, new TypeError("Failed to fetch"))).toBe(true);
    expect(retryUnlessDecided(1, problem(503))).toBe(true);
    expect(retryUnlessDecided(2, problem(503))).toBe(false);
  });
});
