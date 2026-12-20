import { describe, expect, it } from "vitest";
import { createApiClient, type GenesisProblem } from "./client";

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
