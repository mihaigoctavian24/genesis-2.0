export const CSP_HEADER = "Content-Security-Policy-Report-Only";

export interface CspInput {
  nonce: string;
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

export function buildCspReportOnly({ nonce, apiOrigin, supabaseOrigin }: CspInput): string {
  const connect = ["'self'"];
  if (apiOrigin) {
    connect.push(apiOrigin, websocketForm(apiOrigin));
  }
  if (supabaseOrigin) {
    connect.push(supabaseOrigin);
  }

  return [
    "default-src 'self'",
    `script-src 'self' 'nonce-${nonce}' 'strict-dynamic'`,
    `style-src 'self' 'nonce-${nonce}'`,
    "style-src-attr 'unsafe-inline'",
    "img-src 'self' data: blob:",
    "font-src 'self'",
    `connect-src ${connect.join(" ")}`,
    "worker-src 'self'",
    "manifest-src 'self'",
    "frame-ancestors 'none'",
    "base-uri 'none'",
    "form-action 'self'",
    "object-src 'none'",
    "require-trusted-types-for 'script'",
    "trusted-types nextjs default 'allow-duplicates'",
    "upgrade-insecure-requests",
    "report-to csp",
  ].join("; ");
}
