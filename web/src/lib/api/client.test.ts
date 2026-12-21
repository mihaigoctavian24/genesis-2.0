import { describe, expect, expectTypeOf, it } from "vitest";
import { maskFromWeeks } from "@/lib/week-mask";
import { ApiError, createApiClient, type DeliveryPeriodDto, type GenesisProblem } from "./client";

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
    };

    expectTypeOf(period.weeks).toEqualTypeOf<number[]>();
    expect(maskFromWeeks(period.weeks)).toBe(7n);
  });
});
