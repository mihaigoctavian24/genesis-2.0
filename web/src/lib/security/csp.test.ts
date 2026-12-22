import { describe, expect, it } from "vitest";
import {
  buildEnforcedAppCsp,
  buildEnforcedCsp,
  buildStaticCsp,
  buildTrustedTypesProbe,
  CSP_ENFORCED_HEADER,
  CSP_REPORT_ONLY_HEADER,
  originOf,
} from "./csp";

const input = {
  apiOrigin: "https://api.example.test",
  supabaseOrigin: "https://auth.example.test",
};

const directive = (csp: string, name: string) =>
  csp.split("; ").find((d) => d === name || d.startsWith(`${name} `));

const nonce = "bm9uY2UtdGVzdA==";
const app = (extra: Partial<Parameters<typeof buildEnforcedAppCsp>[0]> = {}) =>
  buildEnforcedAppCsp({ ...input, nonce, ...extra });
const hashes = ["sha256-AAA=", "sha256-BBB="];
const page = (extra: Partial<Parameters<typeof buildStaticCsp>[0]> = {}) =>
  buildStaticCsp({ ...input, hashes, ...extra });

describe("header names", () => {
  it("separates the enforced header from the Report-Only one", () => {
    expect(CSP_ENFORCED_HEADER).toBe("Content-Security-Policy");
    expect(CSP_REPORT_ONLY_HEADER).toBe("Content-Security-Policy-Report-Only");
  });
});

describe("buildEnforcedAppCsp", () => {
  it("allows scripts by the request's nonce and strict-dynamic, never by unsafe-inline", () => {
    const script = directive(app(), "script-src") ?? "";
    expect(script).toBe(`script-src 'self' 'nonce-${nonce}' 'strict-dynamic'`);
    expect(script).not.toContain("unsafe-inline");
    expect(script).not.toContain("unsafe-eval");
  });

  it("allows styles by nonce and inline style attributes as the one exception (D-37)", () => {
    const csp = app();
    expect(directive(csp, "style-src")).toBe(`style-src 'self' 'nonce-${nonce}'`);
    expect(directive(csp, "style-src-attr")).toBe("style-src-attr 'unsafe-inline'");
  });

  it("carries the worker, manifest and framing directives", () => {
    const csp = app();
    expect(csp).toContain("worker-src 'self'");
    expect(csp).toContain("manifest-src 'self'");
    expect(csp).toContain("frame-ancestors 'none'");
    expect(csp).toContain("base-uri 'none'");
    expect(csp).toContain("object-src 'none'");
  });

  it("allows the API, its websocket form and Supabase in connect-src", () => {
    expect(directive(app(), "connect-src")).toBe(
      "connect-src 'self' https://api.example.test wss://api.example.test https://auth.example.test",
    );
    expect(directive(app({ apiOrigin: undefined, supabaseOrigin: undefined }), "connect-src")).toBe(
      "connect-src 'self'",
    );
  });

  it("allows images from the API and Supabase Storage, where the institution logo is served (WR-10)", () => {
    expect(directive(app(), "img-src")).toBe(
      "img-src 'self' data: blob: https://api.example.test https://auth.example.test",
    );
  });

  it("allows eval only in development", () => {
    expect(directive(app({ dev: true }), "script-src")).toContain("'unsafe-eval'");
    expect(app({ dev: false })).not.toContain("'unsafe-eval'");
  });

  it("reports to both endpoints and upgrades insecure requests only when asked", () => {
    expect(directive(app(), "report-uri")).toBe("report-uri /csp-report");
    expect(directive(app(), "report-to")).toBe("report-to csp");
    expect(app()).not.toContain("upgrade-insecure-requests");
    expect(app({ upgradeInsecureRequests: true })).toContain("upgrade-insecure-requests");
  });
});

describe("buildStaticCsp", () => {
  it("allows the page's inline scripts by hash, with no nonce and no unsafe-inline", () => {
    const csp = page();
    expect(directive(csp, "script-src")).toBe("script-src 'self' 'sha256-AAA=' 'sha256-BBB='");
    expect(csp).not.toContain("nonce-");
    expect(directive(csp, "style-src")).toBe("style-src 'self'");
  });

  it("falls back to inline scripts and eval in development, where there is no build output to hash", () => {
    const csp = page({ dev: true });
    expect(directive(csp, "script-src")).toBe("script-src 'self' 'unsafe-inline' 'unsafe-eval'");
  });

  it("shares the origins, framing and reporting directives with the app policy", () => {
    const csp = page();
    expect(directive(csp, "connect-src")).toBe(directive(app(), "connect-src"));
    expect(directive(csp, "img-src")).toBe(directive(app(), "img-src"));
    expect(csp).toContain("frame-ancestors 'none'");
    expect(directive(csp, "style-src-attr")).toBe("style-src-attr 'unsafe-inline'");
  });
});

describe("buildTrustedTypesProbe", () => {
  it("is a Report-Only policy about Trusted Types alone", () => {
    expect(buildTrustedTypesProbe()).toBe(
      "require-trusted-types-for 'script'; report-uri /csp-report; report-to csp",
    );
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
