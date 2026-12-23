import createClient, { type Middleware } from "openapi-fetch";
import { cache } from "react";
import type { QueryClient } from "@tanstack/react-query";
import { makeQueryClient } from "@/lib/query/client";
import type { paths } from "./schema";

/*
 * Server components only: it reads the session cookie, and the token it sends must never reach the HTML (T-06-19).
 * Screens prefetch with it and hand the result to the browser as dehydrated query data.
 */

export interface ServerApiOptions {
  baseUrl?: string | undefined;
  /** Supplies the user's access token; `null` sends the request without Authorization. */
  getAccessToken?: () => string | null | Promise<string | null>;
  fetch?: typeof globalThis.fetch;
}

/**
 * The token of the session. The proxy has already verified the claims of the request, so reading the session here
 * only feeds the bearer; the API decides identity from the token.
 */
async function sessionToken(): Promise<string | null> {
  const { createServerSupabase } = await import("@/lib/supabase/server");
  const { data } = await (await createServerSupabase()).auth.getSession();
  return data.session?.access_token ?? null;
}

/** The API client for server rendering: the user's bearer, and `X-Source: ssr` so the API can tell renders from clicks. */
export function createServerApi({
  baseUrl = process.env.NEXT_PUBLIC_API_BASE_URL,
  getAccessToken = sessionToken,
  fetch,
}: ServerApiOptions = {}) {
  const client = createClient<paths>({ baseUrl, ...(fetch ? { fetch } : {}) });
  const headers: Middleware = {
    async onRequest({ request }) {
      request.headers.set("X-Source", "ssr");
      const token = await getAccessToken();
      if (token !== null) {
        request.headers.set("Authorization", `Bearer ${token}`);
      }
      return request;
    },
  };
  client.use(headers);
  return client;
}

/**
 * One query client per request: the layout and the page of the same request share it (a query both prefetch is asked
 * once), and no two requests ever do (`cache` is scoped to the request), so server renders never share cache between
 * people.
 */
export const serverQueryClient: () => QueryClient = cache(() => makeQueryClient());
