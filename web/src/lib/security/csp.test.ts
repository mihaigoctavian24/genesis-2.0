import { describe, expect, it } from "vitest";
import { buildCspReportOnly, buildEnforcedCsp, CSP_HEADER, originOf } from "./csp";

const input = {
  apiOrigin: "https://api.example.test",
  supabaseOrigin: "https://auth.example.test",
};

const directive = (csp: string, name: string) =>
  csp.split("; ").find((d) => d === name || d.startsWith(`${name} `));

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
  });

  it("matches the prerendered output: no nonce and no strict-dynamic, which would report every script", () => {
    const csp = buildCspReportOnly(input);
    expect(directive(csp, "script-src")).toBe("script-src 'self' 'unsafe-inline'");
    expect(directive(csp, "style-src")).toBe("style-src 'self' 'unsafe-inline'");
    expect(csp).not.toContain("nonce-");
    expect(csp).not.toContain("strict-dynamic");
  });

  it("drops directives that do nothing in Report-Only and reports to both endpoints", () => {
    const csp = buildCspReportOnly(input);
    expect(csp).not.toContain("upgrade-insecure-requests");
    expect(directive(csp, "report-uri")).toBe("report-uri /csp-report");
    expect(directive(csp, "report-to")).toBe("report-to csp");
  });

  it("allows the API, its websocket form and Supabase in connect-src", () => {
    expect(directive(buildCspReportOnly(input), "connect-src")).toBe(
      "connect-src 'self' https://api.example.test wss://api.example.test https://auth.example.test",
    );
  });

  it("allows images from the API and Supabase Storage, where the institution logo is served (WR-10)", () => {
    expect(directive(buildCspReportOnly(input), "img-src")).toBe(
      "img-src 'self' data: blob: https://api.example.test https://auth.example.test",
    );
    expect(directive(buildCspReportOnly({}), "img-src")).toBe("img-src 'self' data: blob:");
  });

  it("never allows eval", () => {
    expect(buildCspReportOnly(input)).not.toContain("'unsafe-eval'");
  });

  it("adds no origin when the environment is unset", () => {
    expect(directive(buildCspReportOnly({}), "connect-src")).toBe("connect-src 'self'");
  });
});

describe("buildEnforcedCsp", () => {
  it("denies framing", () => {
    expect(buildEnforcedCsp({ upgradeInsecureRequests: false })).toBe("frame-ancestors 'none'");
  });

  it("upgrades insecure requests only when asked", () => {
    expect(buildEnforcedCsp({ upgradeInsecureRequests: true })).toBe(
      "frame-ancestors 'none'; upgrade-insecure-requests",
    );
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
