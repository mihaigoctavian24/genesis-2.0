import { createServerClient } from "@supabase/ssr";
import type { NextRequest, NextResponse } from "next/server";
import { isProduction, supabasePublishableKey, supabaseUrl } from "./env";

interface CookieToSet {
  name: string;
  value: string;
  options: Parameters<NextResponse["cookies"]["set"]>[2];
}

/**
 * The session client of proxy.ts. Refreshed cookies are written to the request at once, so a response built after
 * `getClaims()` (the locale handling copies the request headers into the forwarded request) carries them to the
 * rendering of this very request. The `Set-Cookie`s and the cache headers `setAll` hands over (no shared caching of
 * a response that sets auth cookies) are collected and copied onto the final response with `applyTo`.
 */
export function createProxySupabase(request: NextRequest) {
  const cookies: CookieToSet[] = [];
  const headers: Record<string, string> = {};
  const client = createServerClient(supabaseUrl(), supabasePublishableKey(), {
    cookieOptions: { secure: isProduction(), sameSite: "lax" },
    cookies: {
      getAll: () => request.cookies.getAll(),
      setAll: (cookiesToSet, cacheHeaders) => {
        for (const { name, value } of cookiesToSet) {
          request.cookies.set(name, value);
        }
        cookies.push(...cookiesToSet);
        Object.assign(headers, cacheHeaders);
      },
    },
  });

  function applyTo<T extends NextResponse>(response: T): T {
    for (const { name, value, options } of cookies) {
      response.cookies.set(name, value, options);
    }
    for (const [key, value] of Object.entries(headers)) {
      response.headers.set(key, value);
    }
    return response;
  }

  return { client, applyTo };
}
