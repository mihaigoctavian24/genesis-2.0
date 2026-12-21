export const CSP_HEADER = "Content-Security-Policy-Report-Only";

export interface CspInput {
  apiOrigin?: string | undefined;
  supabaseOrigin?: string | undefined;
}

/** Reduces a URL to its origin; returns undefined for unset or malformed values. */
export function originOf(value: string | undefined): string | undefined {
  if (!value) {
    return undefined;
  }
  try {
    return new URL(value).origin;
  } catch {
    return undefined;
  }
}

function websocketForm(origin: string): string {
  return origin.replace(/^https:/, "wss:").replace(/^http:/, "ws:");
}

/**
 * The Report-Only policy (D-13). It matches what the prerendered pages really load, so a report means a real
 * deviation: a script, style, connection or frame from somewhere the app never uses. Inline scripts and styles
 * are allowed because Next.js emits them in prerendered HTML and no nonce reaches rendering; covering them, and
 * Trusted Types (Next.js itself writes to a sink), waits for the nonce/PPR decision (ADR-0016). `scripts/smoke-csp.mjs`
 * keeps the policy at zero violations on the shipped pages.
 */
export function buildCspReportOnly({ apiOrigin, supabaseOrigin }: CspInput): string {
  const connect = ["'self'"];
  if (apiOrigin) {
    connect.push(apiOrigin, websocketForm(apiOrigin));
  }
  if (supabaseOrigin) {
    connect.push(supabaseOrigin);
  }
  // The institution logo is served by the API or by Supabase Storage; the screen shows no image from elsewhere.
  const img = [
    "'self'",
    "data:",
    "blob:",
    ...[apiOrigin, supabaseOrigin].filter((o) => o !== undefined),
  ];

  return [
    "default-src 'self'",
    "script-src 'self' 'unsafe-inline'",
    "style-src 'self' 'unsafe-inline'",
    `img-src ${img.join(" ")}`,
    "font-src 'self'",
    `connect-src ${connect.join(" ")}`,
    "worker-src 'self'",
    "manifest-src 'self'",
    "frame-ancestors 'none'",
    "base-uri 'none'",
    "form-action 'self'",
    "object-src 'none'",
    // report-to for Chromium, report-uri for browsers without the Reporting API (Firefox).
    "report-uri /csp-report",
    "report-to csp",
  ].join("; ");
}

/**
 * The enforced policy, independent of the Report-Only one: framing is denied now, not at the Phase 6 CSP
 * enforcement. `upgrade-insecure-requests` only has an effect when enforced, and only on HTTPS deployments
 * (it would break plain-HTTP local and CI servers).
 */
export function buildEnforcedCsp({
  upgradeInsecureRequests,
}: {
  upgradeInsecureRequests: boolean;
}): string {
  const directives = ["frame-ancestors 'none'"];
  if (upgradeInsecureRequests) {
    directives.push("upgrade-insecure-requests");
  }
  return directives.join("; ");
}
