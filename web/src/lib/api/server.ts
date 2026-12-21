import { redirect } from "next/navigation";
import { createServerSupabase } from "@/lib/supabase/server";
import { createApiClient } from "./client";

/**
 * An API client for server components and route handlers, carrying the bearer from the request's cookie session.
 * The session is read only to forward the token; server code never decides identity from it (the API verifies
 * the token, and proxy.ts verifies claims with getClaims()). Server components cannot write cookies, so there is
 * no refresh here: proxy.ts already refreshed the session for this request, and a 401 sends the user to sign-in.
 */
export function createServerApi(locale: string) {
  return createApiClient({
    getAccessToken: async () => {
      const supabase = await createServerSupabase();
      const { data } = await supabase.auth.getSession();
      return data.session?.access_token ?? null;
    },
    onUnauthenticated: () => {
      redirect(`/${locale}/login`);
    },
  });
}
