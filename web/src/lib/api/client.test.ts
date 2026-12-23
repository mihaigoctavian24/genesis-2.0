import { afterEach, describe, expect, expectTypeOf, it, vi } from "vitest";
import { registerVerifier } from "@/lib/auth/mfa-bus";
import { maskFromWeeks } from "@/lib/week-mask";
import {
  ApiError,
  createApiClient,
  createUnauthenticatedHandler,
  refreshOutcome,
  type DeliveryPeriodDto,
  type GenesisProblem,
} from "./client";

const baseUrl = "https://api.test";
const meId = "2f6c0a0e-0000-4000-8000-000000000001";

function jsonResponse(body: unknown, status: number, contentType = "application/json") {
  return new Response(JSON.stringify(body), { status, headers: { "content-type": contentType } });
}

/** A fetch stand-in that records the requests it receives and answers with `respond()`. */
function fakeFetch(respond: () => Response) {
  const requests: Request[] = [];
  const fetch = (input: URL | RequestInfo, init?: RequestInit) => {
    requests.push(new Request(input, init));
    return Promise.resolve(respond());
  };
  return { fetch, requests };
}

describe("createApiClient", () => {
  it("sends the bearer token returned by getAccessToken", async () => {
    const { fetch, requests } = fakeFetch(() => jsonResponse({ id: meId }, 200));
    const client = createApiClient({ baseUrl, getAccessToken: () => "abc", fetch });

    await client.GET("/api/v1/me");

    expect(requests[0]?.url).toBe("https://api.test/api/v1/me");
    expect(requests[0]?.headers.get("Authorization")).toBe("Bearer abc");
  });

  it("sends no Authorization header when the token is null", async () => {
    const { fetch, requests } = fakeFetch(() => jsonResponse({ id: meId }, 200));
    const client = createApiClient({ baseUrl, getAccessToken: () => null, fetch });

    await client.GET("/api/v1/me");

    expect(requests[0]?.headers.has("Authorization")).toBe(false);
  });

  it("surfaces a problem body as a typed error", async () => {
    const problem: GenesisProblem = {
      status: 401,
      title: "Unauthorized",
      code: "auth.unauthorized",
      traceId: "0af7651916cd43dd8448eb211c80319c",
    };
    const { fetch } = fakeFetch(() => jsonResponse(problem, 401, "application/problem+json"));
    const client = createApiClient({ baseUrl, getAccessToken: () => null, fetch });

    const { data, error } = await client.GET("/api/v1/me");

    expect(data).toBeUndefined();
    expect(error?.code).toBe("auth.unauthorized");
    expect(error?.traceId).toBe(problem.traceId);
  });
});

describe("ApiError.from", () => {
  it("keeps a problem body as the typed problem", () => {
    const problem: GenesisProblem = { status: 401, code: "auth.unauthenticated", traceId: "abc" };

    const error = ApiError.from(new Response(null, { status: 401 }), problem);

    expect(error.problem).toEqual(problem);
    expect(error.status).toBe(401);
  });

  it("synthesises a problem from the status for a non-JSON body", async () => {
    const { fetch } = fakeFetch(
      () =>
        new Response("<html>502 Bad Gateway</html>", {
          status: 502,
          statusText: "Bad Gateway",
          headers: { "content-type": "text/html" },
        }),
    );
    const client = createApiClient({ baseUrl, getAccessToken: () => null, fetch });

    const { error, response } = await client.GET("/api/v1/me");
    const apiError = ApiError.from(response, error);

    expect(apiError.status).toBe(502);
    expect(apiError.problem.code).toBe("http.unexpected");
    expect(apiError.message).toBe("Bad Gateway");
  });

  it("synthesises a problem for an empty body", async () => {
    const { fetch } = fakeFetch(
      () => new Response(null, { status: 503, headers: { "content-length": "0" } }),
    );
    const client = createApiClient({ baseUrl, getAccessToken: () => null, fetch });

    const { error, response } = await client.GET("/api/v1/me");
    const apiError = ApiError.from(response, error);

    expect(apiError.status).toBe(503);
    expect(apiError.problem.code).toBe("http.unexpected");
    expect(apiError.message).toBe("HTTP 503");
  });
});

describe("ApiError carries the problem's members", () => {
  it("keeps code, status, field errors and named values", () => {
    const body: GenesisProblem = {
      code: "bookings.booking.slot_taken",
      traceId: "t-1",
      status: 409,
      errors: { interval: ["taken"] },
      params: { room: "A101", interval: "Ma 10:00–12:00" },
    };
    const error = ApiError.from(new Response(null, { status: 409 }), body);
    expect(error.code).toBe("bookings.booking.slot_taken");
    expect(error.status).toBe(409);
    expect(error.errors).toEqual({ interval: ["taken"] });
    expect(error.params).toEqual({ room: "A101", interval: "Ma 10:00–12:00" });
  });

  it("has no params when the problem has none", () => {
    const error = ApiError.from(new Response(null, { status: 500 }), "boom");
    expect(error.params).toBeUndefined();
    expect(error.errors).toBeUndefined();
  });
});

describe("week masks from the contract", () => {
  it("builds the mask from `weeks`, which the generated schema types as plain numbers", () => {
    const period: DeliveryPeriodDto = {
      id: "2f6c0a0e-0000-4000-8000-000000000002",
      code: "INT",
      label: "Intensiv",
      firstWeek: 1,
      lastWeek: 3,
      weekMask: 7,
      weeks: [1, 2, 3],
      isDefault: false,
      labelEn: null,
    };

    expectTypeOf(period.weeks).toEqualTypeOf<number[]>();
    expect(maskFromWeeks(period.weeks)).toBe(7n);
  });
});

const institutionBody = {
  name: "N",
  shortName: "S",
  logoUrl: null,
  allowedEmailDomains: ["ura.example"],
  studentEmailDomains: [],
};

describe("session recovery", () => {
  const problem = (code: string, status: number) =>
    jsonResponse({ status, title: code, code, traceId: "t" }, status, "application/problem+json");

  /** Answers from a script, one entry per request, and records the requests. */
  function scripted(...answers: (() => Response)[]) {
    let index = 0;
    return fakeFetch(() => {
      const answer = answers[Math.min(index, answers.length - 1)];
      index += 1;
      return answer!();
    });
  }

  let unregister: (() => void) | undefined;
  afterEach(() => unregister?.());

  it("refreshes once on a 401 and retries with the new token", async () => {
    const { fetch, requests } = scripted(
      () => problem("auth.unauthenticated", 401),
      () => jsonResponse({ id: meId }, 200),
    );
    const refresh = vi.fn(() => Promise.resolve({ kind: "token" as const, token: "fresh" }));
    const onUnauthenticated = vi.fn();
    const client = createApiClient({
      baseUrl,
      getAccessToken: () => "old",
      refresh,
      onUnauthenticated,
      fetch,
    });

    const { data } = await client.GET("/api/v1/me");

    expect(data?.id).toBe(meId);
    expect(refresh).toHaveBeenCalledTimes(1);
    expect(requests).toHaveLength(2);
    expect(requests[0]?.headers.get("Authorization")).toBe("Bearer old");
    expect(requests[1]?.headers.get("Authorization")).toBe("Bearer fresh");
    expect(onUnauthenticated).not.toHaveBeenCalled();
  });

  it("retries at most once and then navigates to sign-in on a second 401", async () => {
    const { fetch, requests } = scripted(() => problem("auth.unauthenticated", 401));
    const refresh = vi.fn(() => Promise.resolve({ kind: "token" as const, token: "fresh" }));
    const onUnauthenticated = vi.fn();
    const client = createApiClient({
      baseUrl,
      getAccessToken: () => "old",
      refresh,
      onUnauthenticated,
      fetch,
    });

    const { error, response } = await client.GET("/api/v1/me");

    expect(requests).toHaveLength(2);
    expect(refresh).toHaveBeenCalledTimes(1);
    expect(onUnauthenticated).toHaveBeenCalledTimes(1);
    expect(response.status).toBe(401);
    expect(ApiError.from(response, error).problem.code).toBe("auth.unauthenticated");
  });

  it("goes to sign-in without a retry when the session cannot be renewed", async () => {
    const { fetch, requests } = scripted(() => problem("auth.unauthenticated", 401));
    const onUnauthenticated = vi.fn();
    const client = createApiClient({
      baseUrl,
      getAccessToken: () => "old",
      refresh: () => Promise.resolve({ kind: "gone" as const }),
      onUnauthenticated,
      fetch,
    });

    await client.GET("/api/v1/me");

    expect(requests).toHaveLength(1);
    expect(onUnauthenticated).toHaveBeenCalledTimes(1);
  });

  it("does not try to refresh a request that carried no token", async () => {
    const { fetch, requests } = scripted(() => problem("auth.unauthenticated", 401));
    const refresh = vi.fn(() => Promise.resolve({ kind: "token" as const, token: "fresh" }));
    const client = createApiClient({
      baseUrl,
      getAccessToken: () => null,
      refresh,
      onUnauthenticated: vi.fn(),
      fetch,
    });

    await client.GET("/api/v1/me");

    expect(refresh).not.toHaveBeenCalled();
    expect(requests).toHaveLength(1);
  });

  it("re-sends a request body intact on retry", async () => {
    const { fetch, requests } = scripted(
      () => problem("auth.unauthenticated", 401),
      () => jsonResponse({}, 200),
    );
    const client = createApiClient({
      baseUrl,
      getAccessToken: () => "old",
      refresh: () => Promise.resolve({ kind: "token" as const, token: "fresh" }),
      fetch,
    });

    await client.PUT("/api/v1/institution", {
      body: {
        name: "N",
        shortName: "S",
        logoUrl: null,
        allowedEmailDomains: ["ura.example"],
        studentEmailDomains: [],
      },
    });

    expect(requests).toHaveLength(2);
    const bodies = await Promise.all(requests.map((r) => r.text()));
    expect(bodies[1]).toBe(bodies[0]);
    expect(bodies[1]).toContain("ura.example");
  });

  it("asks the MFA bus on 403 auth.mfa_required and retries once when verified", async () => {
    const { fetch, requests } = scripted(
      () => problem("auth.mfa_required", 403),
      () => jsonResponse({ id: meId }, 200),
    );
    let token = "aal1";
    unregister = registerVerifier(() => {
      token = "aal2";
      return Promise.resolve(true);
    });
    const client = createApiClient({ baseUrl, getAccessToken: () => token, fetch });

    const { response } = await client.PUT("/api/v1/institution", { body: institutionBody });

    expect(response.status).toBe(200);
    expect(requests).toHaveLength(2);
    expect(requests[1]?.headers.get("Authorization")).toBe("Bearer aal2");
  });

  it("surfaces auth.mfa_required when the verification is refused", async () => {
    const { fetch, requests } = scripted(() => problem("auth.mfa_required", 403));
    unregister = registerVerifier(() => Promise.resolve(false));
    const client = createApiClient({ baseUrl, getAccessToken: () => "aal1", fetch });

    const { error, response } = await client.PUT("/api/v1/institution", {
      body: institutionBody,
    });

    expect(requests).toHaveLength(1);
    expect(ApiError.from(response, error).problem.code).toBe("auth.mfa_required");
  });

  it("does not ask for a verification on another 403", async () => {
    const { fetch, requests } = scripted(() => problem("auth.forbidden", 403));
    const verifier = vi.fn(() => Promise.resolve(true));
    unregister = registerVerifier(verifier);
    const client = createApiClient({ baseUrl, getAccessToken: () => "aal1", fetch });

    await client.PUT("/api/v1/institution", { body: institutionBody });

    expect(verifier).not.toHaveBeenCalled();
    expect(requests).toHaveLength(1);
  });

  it("does not open the dialog by itself for a read (IN-12)", async () => {
    const { fetch, requests } = scripted(() => problem("auth.mfa_required", 403));
    const verifier = vi.fn(() => Promise.resolve(true));
    unregister = registerVerifier(verifier);
    const client = createApiClient({ baseUrl, getAccessToken: () => "aal1", fetch });

    const { response } = await client.GET("/api/v1/me");

    expect(verifier).not.toHaveBeenCalled();
    expect(requests).toHaveLength(1);
    expect(response.status).toBe(403);
  });

  it("asks for the second factor after a refresh when the retried action needs it (IN-12)", async () => {
    const { fetch, requests } = scripted(
      () => problem("auth.unauthenticated", 401),
      () => problem("auth.mfa_required", 403),
      () => jsonResponse({}, 200),
    );
    let token = "old";
    unregister = registerVerifier(() => {
      token = "aal2";
      return Promise.resolve(true);
    });
    const client = createApiClient({
      baseUrl,
      getAccessToken: () => token,
      refresh: () => {
        token = "fresh";
        return Promise.resolve({ kind: "token" as const, token });
      },
      fetch,
    });

    const { response } = await client.PUT("/api/v1/institution", { body: institutionBody });

    expect(response.status).toBe(200);
    expect(requests.map((r) => r.headers.get("Authorization"))).toEqual([
      "Bearer old",
      "Bearer fresh",
      "Bearer aal2",
    ]);
    const bodies = await Promise.all(requests.map((r) => r.text()));
    expect(new Set(bodies).size).toBe(1);
  });

  it("keeps the session and surfaces the 401 when the refresh failed transiently (WR-06)", async () => {
    const { fetch, requests } = scripted(() => problem("auth.unauthenticated", 401));
    const onUnauthenticated = vi.fn();
    const client = createApiClient({
      baseUrl,
      getAccessToken: () => "old",
      refresh: () => Promise.resolve({ kind: "retry" as const }),
      onUnauthenticated,
      fetch,
    });

    const { response } = await client.GET("/api/v1/me");

    expect(response.status).toBe(401);
    expect(requests).toHaveLength(1);
    expect(onUnauthenticated).not.toHaveBeenCalled();
  });
});

describe("refreshOutcome (WR-06)", () => {
  it("returns the new token", () => {
    expect(refreshOutcome("t", null)).toEqual({ kind: "token", token: "t" });
  });

  it("treats a refused refresh token or a missing session as gone", () => {
    expect(refreshOutcome(undefined, null)).toEqual({ kind: "gone" });
    expect(refreshOutcome(undefined, { name: "AuthSessionMissingError" })).toEqual({
      kind: "gone",
    });
    expect(
      refreshOutcome(undefined, {
        name: "AuthApiError",
        status: 400,
        code: "refresh_token_not_found",
      }),
    ).toEqual({ kind: "gone" });
    expect(refreshOutcome(undefined, { name: "AuthApiError", status: 401 })).toEqual({
      kind: "gone",
    });
  });

  it("treats network errors and server errors as transient", () => {
    expect(refreshOutcome(undefined, { name: "AuthRetryableFetchError", status: 0 })).toEqual({
      kind: "retry",
    });
    expect(refreshOutcome(undefined, { name: "AuthRetryableFetchError", status: 503 })).toEqual({
      kind: "retry",
    });
    expect(refreshOutcome(undefined, { name: "AuthUnknownError" })).toEqual({ kind: "retry" });
  });
});

describe("createUnauthenticatedHandler (WR-07)", () => {
  it("ends the local session before navigating, once for concurrent 401s", async () => {
    const order: string[] = [];
    const signOut = vi.fn(() => {
      order.push("signOut");
      return Promise.resolve();
    });
    const navigate = vi.fn(() => {
      order.push("navigate");
      return true;
    });
    const handle = createUnauthenticatedHandler(signOut, navigate);

    handle();
    handle();
    handle();
    await vi.waitFor(() => expect(navigate).toHaveBeenCalled());

    expect(signOut).toHaveBeenCalledTimes(1);
    expect(navigate).toHaveBeenCalledTimes(1);
    expect(order).toEqual(["signOut", "navigate"]);
  });

  it("still navigates when the local sign-out fails", async () => {
    const navigate = vi.fn(() => true);
    const handle = createUnauthenticatedHandler(() => Promise.reject(new Error("x")), navigate);

    handle();

    await vi.waitFor(() => expect(navigate).toHaveBeenCalledTimes(1));
  });
});
