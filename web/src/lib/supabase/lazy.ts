import type { SupabaseClient } from "@supabase/supabase-js";

/**
 * The browser session client, loaded on first use. Screens that only need it after an interaction or after
 * hydration import it this way, so supabase-js stays out of the JavaScript the page loads up front (ADR-0015).
 */
export async function loadBrowserSupabase(): Promise<SupabaseClient> {
  const { createBrowserSupabase } = await import("./client");
  return createBrowserSupabase();
}
