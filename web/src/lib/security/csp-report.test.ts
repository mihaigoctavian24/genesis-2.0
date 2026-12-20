import { describe, expect, it } from "vitest";
import { clientKey, createRateLimiter, readCappedBody, sanitizeReportedUrl } from "./csp-report";

function streamOf(chunks: string[]): ReadableStream<Uint8Array> {
  const encoder = new TextEncoder();
  return new ReadableStream({
    start(controller) {
      for (const chunk of chunks) {
        controller.enqueue(encoder.encode(chunk));
      }
      controller.close();
    },
  });
}

describe("readCappedBody", () => {
  it("returns a body under the cap", async () => {
    await expect(readCappedBody(streamOf(['{"a":', "1}"]), 64)).resolves.toEqual({
      ok: true,
      text: '{"a":1}',
    });
  });

  it("stops reading a chunked body as soon as it passes the cap", async () => {
    let pulled = 0;
    const endless = new ReadableStream<Uint8Array>({
      pull(controller) {
        pulled += 1;
        controller.enqueue(new Uint8Array(1024));
      },
    });

    await expect(readCappedBody(endless, 4 * 1024)).resolves.toEqual({ ok: false });
    expect(pulled).toBeLessThan(10);
  });

  it("treats a missing body as empty", async () => {
    await expect(readCappedBody(null, 10)).resolves.toEqual({ ok: true, text: "" });
  });
});

describe("sanitizeReportedUrl", () => {
  it("drops the query string and fragment", () => {
    expect(sanitizeReportedUrl("https://app.test/ro/auth/callback?code=secret#frag")).toBe(
      "https://app.test/ro/auth/callback",
    );
  });

  it("keeps CSP keywords and reduces opaque URLs to their scheme", () => {
    expect(sanitizeReportedUrl("inline")).toBe("inline");
    expect(sanitizeReportedUrl("data:text/javascript,alert(1)")).toBe("data:");
    expect(sanitizeReportedUrl(undefined)).toBeUndefined();
  });

  it("drops values that are neither URLs nor keywords", () => {
    expect(sanitizeReportedUrl("not a url ?token=x")).toBeUndefined();
  });
});

describe("createRateLimiter", () => {
  it("limits each key and the total within a window, then resets", () => {
    let now = 0;
    const allow = createRateLimiter({
      perKey: 2,
      total: 3,
      windowMs: 1000,
      maxKeys: 10,
      now: () => now,
    });

    expect([allow("a"), allow("a"), allow("a")]).toEqual([true, true, false]);
    expect([allow("b"), allow("c")]).toEqual([true, false]);

    now = 1000;
    expect(allow("a")).toBe(true);
  });

  it("bounds the number of tracked keys", () => {
    const allow = createRateLimiter({
      perKey: 5,
      total: 100,
      windowMs: 1000,
      maxKeys: 2,
      now: () => 0,
    });

    expect([allow("a"), allow("b"), allow("c"), allow("a")]).toEqual([true, true, false, true]);
  });
});

describe("clientKey", () => {
  it("uses the first forwarded address", () => {
    expect(clientKey(new Headers({ "x-forwarded-for": "203.0.113.7, 10.0.0.1" }))).toBe(
      "203.0.113.7",
    );
    expect(clientKey(new Headers())).toBe("unknown");
  });
});
