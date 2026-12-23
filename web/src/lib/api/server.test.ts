import { describe, expect, it } from "vitest";
import { createServerApi, serverQueryClient } from "./server";

function recordingFetch() {
  const requests: Request[] = [];
  const fetch = (input: URL | RequestInfo, init?: RequestInit) => {
    requests.push(new Request(input, init));
    return Promise.resolve(
      new Response("{}", { status: 200, headers: { "content-type": "application/json" } }),
    );
  };
  return { fetch, requests };
}

describe("createServerApi", () => {
  it("sends the session's bearer token and marks the call as server rendering", async () => {
    const { fetch, requests } = recordingFetch();
    const api = createServerApi({
      baseUrl: "https://api.test",
      getAccessToken: () => "tok",
      fetch,
    });

    await api.GET("/api/v1/me");

    expect(requests[0]?.url).toBe("https://api.test/api/v1/me");
    expect(requests[0]?.headers.get("Authorization")).toBe("Bearer tok");
    expect(requests[0]?.headers.get("X-Source")).toBe("ssr");
  });

  it("sends no Authorization without a session", async () => {
    const { fetch, requests } = recordingFetch();
    const api = createServerApi({ baseUrl: "https://api.test", getAccessToken: () => null, fetch });

    await api.GET("/api/v1/me");

    expect(requests[0]?.headers.has("Authorization")).toBe(false);
    expect(requests[0]?.headers.get("X-Source")).toBe("ssr");
  });
});

describe("serverQueryClient", () => {
  it("is a new client for every request", () => {
    expect(serverQueryClient()).not.toBe(serverQueryClient());
  });
});
