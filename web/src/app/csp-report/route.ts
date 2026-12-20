const MAX_BODY_BYTES = 64 * 1024;
const ACCEPTED_TYPES = ["application/reports+json", "application/csp-report"];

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
    blockedUri: text(body["blocked-uri"] ?? body["blockedURL"]),
    effectiveDirective: text(body["effective-directive"] ?? body["effectiveDirective"]),
    documentUrl: text(body["document-uri"] ?? body["documentURL"]),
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

  const raw = await request.text();
  if (new TextEncoder().encode(raw).byteLength > MAX_BODY_BYTES) {
    return new Response(null, { status: 413 });
  }

  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    return new Response(null, { status: 204 });
  }

  const entries: unknown[] = Array.isArray(parsed) ? parsed : [parsed];
  for (const entry of entries.slice(0, 20)) {
    console.warn(JSON.stringify({ type: "csp-violation", ...readFields(entry) }));
  }
  return new Response(null, { status: 204 });
}
