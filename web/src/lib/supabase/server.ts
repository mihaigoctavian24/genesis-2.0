import { createServerClient } from "@supabase/ssr";
import type { SupabaseClient } from "@supabase/supabase-js";
import { cookies } from "next/headers";
import { isProduction, supabasePublishableKey, supabaseUrl } from "./env";

/**
 * The session client for server components and route handlers. A new client per request: the cache headers of
 * `setAll` are delivered only with the first cookie write of a client. Identity decisions use `getClaims()`.
 */
export async function createServerSupabase(): Promise<SupabaseClient> {
  const cookieStore = await cookies();
  return createServerClient(supabaseUrl(), supabasePublishableKey(), {
    cookieOptions: { secure: isProduction(), sameSite: "lax" },
    cookies: {
      getAll: () => cookieStore.getAll(),
      setAll: (cookiesToSet) => {
        try {
          for (const { name, value, options } of cookiesToSet) {
            cookieStore.set(name, value, options);
          }
        } catch {
          // Server components cannot write cookies; proxy.ts refreshes the session on every request.
        }
      },
    },
  });
}
