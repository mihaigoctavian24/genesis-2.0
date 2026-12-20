import {
  clientKey,
  createRateLimiter,
  readCappedBody,
  sanitizeReportedUrl,
} from "@/lib/security/csp-report";

const MAX_BODY_BYTES = 64 * 1024;
const MAX_ENTRIES = 10;
const ACCEPTED_TYPES = ["application/reports+json", "application/csp-report"];

// Per function instance: at most 10 reports a minute per address and 300 overall.
const allow = createRateLimiter({ perKey: 10, total: 300, windowMs: 60_000, maxKeys: 1_000 });

interface CspFields {
  blockedUri: string | undefined;
  effectiveDirective: string | undefined;
  documentUrl: string | undefined;
}

function text(value: unknown): string | undefined {
  return typeof value === "string" ? value.slice(0, 2048) : undefined;
}

function readFields(entry: unknown): CspFields {
  const record = (entry ?? {}) as Record<string, unknown>;
  const body = (record["csp-report"] ?? record["body"] ?? record) as Record<string, unknown>;
  return {
    blockedUri: sanitizeReportedUrl(text(body["blocked-uri"] ?? body["blockedURL"])),
    effectiveDirective: text(body["effective-directive"] ?? body["effectiveDirective"])?.slice(
      0,
      64,
    ),
    documentUrl: sanitizeReportedUrl(text(body["document-uri"] ?? body["documentURL"])),
  };
}

export async function POST(request: Request) {
  const contentType = (request.headers.get("content-type") ?? "").split(";")[0]?.trim() ?? "";
  if (!ACCEPTED_TYPES.includes(contentType)) {
    return new Response(null, { status: 415 });
  }

  const declared = Number(request.headers.get("content-length") ?? "0");
  if (declared > MAX_BODY_BYTES) {
    return new Response(null, { status: 413 });
  }

  if (!allow(clientKey(request.headers))) {
    return new Response(null, { status: 429 });
  }

  // The declared length is advisory (chunked bodies have none), so the stream itself is capped.
  const body = await readCappedBody(request.body, MAX_BODY_BYTES);
  if (!body.ok) {
    return new Response(null, { status: 413 });
  }

  let parsed: unknown;
  try {
    parsed = JSON.parse(body.text);
  } catch {
    return new Response(null, { status: 204 });
  }

  const entries: unknown[] = Array.isArray(parsed) ? parsed : [parsed];
  for (const entry of entries.slice(0, MAX_ENTRIES)) {
    console.warn(JSON.stringify({ type: "csp-violation", ...readFields(entry) }));
  }
  return new Response(null, { status: 204 });
}
