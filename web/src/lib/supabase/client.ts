import { createBrowserClient } from "@supabase/ssr";
import type { SupabaseClient } from "@supabase/supabase-js";
import { isProduction, supabasePublishableKey, supabaseUrl } from "./env";

let browserClient: SupabaseClient | undefined;

/** The browser session client; one instance per page. Session cookies are Secure in production, SameSite=Lax. */
export function createBrowserSupabase(): SupabaseClient {
  browserClient ??= createBrowserClient(supabaseUrl(), supabasePublishableKey(), {
    cookieOptions: { secure: isProduction(), sameSite: "lax" },
  });
  return browserClient;
}
