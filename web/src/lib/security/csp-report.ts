/** Reads a request body up to `maxBytes`, aborting the stream as soon as it grows past the cap. */
export async function readCappedBody(
  body: ReadableStream<Uint8Array> | null,
  maxBytes: number,
): Promise<{ ok: true; text: string } | { ok: false }> {
  if (body === null) {
    return { ok: true, text: "" };
  }

  const reader = body.getReader();
  const chunks: Uint8Array[] = [];
  let size = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) {
      break;
    }
    size += value.byteLength;
    if (size > maxBytes) {
      await reader.cancel();
      return { ok: false };
    }
    chunks.push(value);
  }

  const joined = new Uint8Array(size);
  let offset = 0;
  for (const chunk of chunks) {
    joined.set(chunk, offset);
    offset += chunk.byteLength;
  }
  return { ok: true, text: new TextDecoder().decode(joined) };
}

/**
 * Reduces a reported URL to origin + path: query strings and fragments can carry secrets (the Supabase PKCE
 * callback's `?code=`), so they never reach the logs. Keywords such as `inline` or `eval` pass through.
 */
export function sanitizeReportedUrl(value: string | undefined): string | undefined {
  if (value === undefined) {
    return undefined;
  }
  try {
    const url = new URL(value);
    return url.origin === "null" ? `${url.protocol}` : `${url.origin}${url.pathname}`;
  } catch {
    return /^[a-z-]{1,32}$/i.test(value) ? value : undefined;
  }
}

export interface RateLimiterOptions {
  /** Reports accepted per key in one window. */
  perKey: number;
  /** Reports accepted from all keys together in one window. */
  total: number;
  windowMs: number;
  /** Upper bound on tracked keys, so the limiter itself cannot be used to exhaust memory. */
  maxKeys: number;
  now?: () => number;
}

/** A fixed-window limiter, per function instance; it bounds log volume, it is not a security boundary. */
export function createRateLimiter({
  perKey,
  total,
  windowMs,
  maxKeys,
  now = Date.now,
}: RateLimiterOptions) {
  let windowStart = now();
  let totalCount = 0;
  const counts = new Map<string, number>();

  return function allow(key: string): boolean {
    const current = now();
    if (current - windowStart >= windowMs) {
      windowStart = current;
      totalCount = 0;
      counts.clear();
    }
    if (totalCount >= total) {
      return false;
    }
    const count = counts.get(key) ?? 0;
    if (count >= perKey) {
      return false;
    }
    if (count === 0 && counts.size >= maxKeys) {
      return false;
    }
    counts.set(key, count + 1);
    totalCount += 1;
    return true;
  };
}

/** The caller's address as Vercel reports it; one shared key when it is absent. */
export function clientKey(headers: Headers): string {
  const forwarded = headers.get("x-forwarded-for")?.split(",")[0]?.trim();
  return forwarded || headers.get("x-real-ip") || "unknown";
}
