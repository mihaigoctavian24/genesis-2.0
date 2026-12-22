export const CSP_ENFORCED_HEADER = "Content-Security-Policy";
export const CSP_REPORT_ONLY_HEADER = "Content-Security-Policy-Report-Only";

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

function originSources({ apiOrigin, supabaseOrigin }: CspInput) {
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
  return { connect, img };
}

/** One enforced page policy: the script and style sources vary by kind of page, the rest is shared. */
function assemblePolicy(
  input: CspInput & { upgradeInsecureRequests?: boolean | undefined },
  scriptSrc: string,
  styleSrc: string,
): string {
  const { connect, img } = originSources(input);
  return [
    "default-src 'self'",
    scriptSrc,
    styleSrc,
    `img-src ${img.join(" ")}`,
    "font-src 'self'",
    `connect-src ${connect.join(" ")}`,
    "worker-src 'self'",
    "manifest-src 'self'",
    "frame-ancestors 'none'",
    "base-uri 'none'",
    "form-action 'self'",
    "object-src 'none'",
    // Inline style attributes stay allowed (D-37, ADR-0016): they hold no code, and libraries set them at run time.
    "style-src-attr 'unsafe-inline'",
    // report-to for Chromium, report-uri for browsers without the Reporting API (Firefox).
    "report-uri /csp-report",
    "report-to csp",
    ...(input.upgradeInsecureRequests ? ["upgrade-insecure-requests"] : []),
  ].join("; ");
}

export interface EnforcedAppCspInput extends CspInput {
  /** The per-request nonce the proxy issued; the signed-in pages are rendered on demand, so it reaches them. */
  nonce: string;
  /** `next dev` evaluates code (React's debug stacks, refresh); production never allows `'unsafe-eval'`. */
  dev?: boolean | undefined;
  upgradeInsecureRequests?: boolean | undefined;
}

/**
 * The enforced policy of the signed-in area (D-22). Scripts need the request's nonce, and `'strict-dynamic'` lets the
 * scripts it admits load their chunks; there is no `'unsafe-inline'` for scripts. `'self'` stays as the fallback of
 * browsers without `'strict-dynamic'` (they ignore it where it is understood).
 */
export function buildEnforcedAppCsp({ nonce, dev = false, ...rest }: EnforcedAppCspInput): string {
  const script = [
    "'self'",
    `'nonce-${nonce}'`,
    "'strict-dynamic'",
    ...(dev ? ["'unsafe-eval'"] : []),
  ];
  return assemblePolicy(
    rest,
    `script-src ${script.join(" ")}`,
    `style-src 'self' 'nonce-${nonce}'`,
  );
}

export interface StaticCspInput extends CspInput {
  /** `'sha256-…'` sources of the inline scripts of the prerendered page, from `csp-hashes.generated.json`. */
  hashes: readonly string[];
  /** `next dev` has no build output to hash, so inline scripts and eval are allowed there only. */
  dev?: boolean | undefined;
  upgradeInsecureRequests?: boolean | undefined;
}

/**
 * The enforced policy of the prerendered pages (sign-in, offline): no request data reaches their HTML, so there is no
 * nonce; their inline scripts are allowed by hash instead (computed after the build, `scripts/csp-hashes.mjs`).
 */
export function buildStaticCsp({ hashes, dev = false, ...rest }: StaticCspInput): string {
  const script = dev
    ? ["'self'", "'unsafe-inline'", "'unsafe-eval'"]
    : ["'self'", ...hashes.map((hash) => `'${hash}'`)];
  const style = dev ? "style-src 'self' 'unsafe-inline'" : "style-src 'self'";
  return assemblePolicy(rest, `script-src ${script.join(" ")}`, style);
}

/**
 * Trusted Types, in a policy of their own and Report-Only (D-37): Next.js itself writes to a sink, so enforcing them
 * would break the app; the reports show what still does.
 */
export function buildTrustedTypesProbe(): string {
  return ["require-trusted-types-for 'script'", "report-uri /csp-report", "report-to csp"].join(
    "; ",
  );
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
