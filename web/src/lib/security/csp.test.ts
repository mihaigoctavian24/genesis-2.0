import { describe, expect, it } from "vitest";
import { buildCspReportOnly, CSP_HEADER, originOf } from "./csp";

const input = {
  nonce: "bm9uY2U=",
  apiOrigin: "https://api.example.test",
  supabaseOrigin: "https://auth.example.test",
};

describe("buildCspReportOnly", () => {
  it("uses the Report-Only header name", () => {
    expect(CSP_HEADER).toBe("Content-Security-Policy-Report-Only");
  });

  it("carries the worker, manifest and framing directives", () => {
    const csp = buildCspReportOnly(input);
    expect(csp).toContain("worker-src 'self'");
    expect(csp).toContain("manifest-src 'self'");
    expect(csp).toContain("frame-ancestors 'none'");
    expect(csp).toContain("object-src 'none'");
    expect(csp).toContain("upgrade-insecure-requests");
  });

  it("embeds the nonce in script and style sources", () => {
    const csp = buildCspReportOnly(input);
    expect(csp).toContain("script-src 'self' 'nonce-bm9uY2U=' 'strict-dynamic'");
    expect(csp).toContain("style-src 'self' 'nonce-bm9uY2U='");
  });

  it("allows the API, its websocket form and Supabase in connect-src", () => {
    const connect = buildCspReportOnly(input)
      .split("; ")
      .find((directive) => directive.startsWith("connect-src"));
    expect(connect).toBe(
      "connect-src 'self' https://api.example.test wss://api.example.test https://auth.example.test",
    );
  });

  it("never allows eval", () => {
    expect(buildCspReportOnly(input)).not.toContain("'unsafe-eval'");
  });

  it("adds no origin when the environment is unset", () => {
    const connect = buildCspReportOnly({ nonce: "n" })
      .split("; ")
      .find((directive) => directive.startsWith("connect-src"));
    expect(connect).toBe("connect-src 'self'");
  });
});

describe("originOf", () => {
  it("returns undefined for unset or malformed values", () => {
    expect(originOf(undefined)).toBeUndefined();
    expect(originOf("")).toBeUndefined();
    expect(originOf("not a url")).toBeUndefined();
  });

  it("strips path and query", () => {
    expect(originOf("https://api.example.test/v1?x=1")).toBe("https://api.example.test");
  });
});
