import { createServerClient } from "@supabase/ssr";
import type { NextRequest, NextResponse } from "next/server";
import { isProduction, supabasePublishableKey, supabaseUrl } from "./env";

/**
 * The session client of proxy.ts. Refreshed cookies go to the request (so the rendering of this very request
 * sees them) and to the response, together with the cache headers `setAll` hands over (no shared caching of
 * a response that sets auth cookies).
 */
export function createProxySupabase(request: NextRequest, response: NextResponse) {
  return createServerClient(supabaseUrl(), supabasePublishableKey(), {
    cookieOptions: { secure: isProduction(), sameSite: "lax" },
    cookies: {
      getAll: () => request.cookies.getAll(),
      setAll: (cookiesToSet, headers) => {
        for (const { name, value } of cookiesToSet) {
          request.cookies.set(name, value);
        }
        for (const { name, value, options } of cookiesToSet) {
          response.cookies.set(name, value, options);
        }
        for (const [key, value] of Object.entries(headers)) {
          response.headers.set(key, value);
        }
      },
    },
  });
}
