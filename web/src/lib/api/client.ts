import createClient, { type Middleware } from "openapi-fetch";
import { localeOfPath } from "@/lib/auth/paths";
import { requestVerification } from "@/lib/auth/mfa-bus";
import type { components, paths } from "./schema";

export type MeDto = components["schemas"]["MeDto"];
export type GenesisProblem = components["schemas"]["GenesisProblem"];
export type DeliveryPeriodDto = components["schemas"]["DeliveryPeriodDto"];

/** Thrown by query functions for every non-2xx answer, whatever its body. */
export class ApiError extends Error {
  constructor(
    readonly problem: GenesisProblem,
    readonly status: number = problem.status ?? 0,
  ) {
    super(problem.title ?? problem.code);
    this.name = "ApiError";
  }

  /**
   * Builds the error from a failed response. The body is trusted as a problem only when it looks like one;
   * otherwise (a proxy's HTML or text page, an empty body) a problem is synthesised from the HTTP status.
   */
  static from(response: Response, body: unknown): ApiError {
    if (isProblem(body)) {
      return new ApiError(body, response.status);
    }
    return new ApiError(
      {
        status: response.status,
        title: response.statusText || `HTTP ${response.status}`,
        code: "http.unexpected",
        traceId: response.headers.get("X-Correlation-Id") ?? "",
      },
      response.status,
    );
  }
}

export function isProblem(value: unknown): value is GenesisProblem {
  if (typeof value !== "object" || value === null) {
    return false;
  }
  const candidate = value as Record<string, unknown>;
  return typeof candidate.code === "string" && typeof candidate.traceId === "string";
}

/*
 * Week masks. Responses carry `weekMask` next to `weeks: number[]`. The API sends integers as JSON numbers only
 * (strict number handling), so the contract types both as `number`; but `weekMask` is an int64 and a JavaScript
 * number keeps only 53 bits, so a mask with week 54 or later (any value above 2^53) is not exact once parsed.
 * Never read `weekMask`: build the mask with `maskFromWeeks(dto.weeks)` from `@/lib/week-mask`, which type-checks
 * against the generated schema (see client.test.ts). Requests send `weeks`; the server computes the mask.
 */

export type AccessTokenSource = () => string | null | Promise<string | null>;

export const MFA_REQUIRED = "auth.mfa_required";

export interface ApiClientOptions {
  baseUrl?: string;
  /** Supplies the bearer token per request; returning `null` sends the request unauthenticated. */
  getAccessToken: AccessTokenSource;
  /** Renews the session after a 401 and returns the new access token, or null when the session is gone. */
  refresh?: () => Promise<string | null>;
  /** Called when the caller has no usable session (second 401, or a 401 without a token); navigates to sign-in. */
  onUnauthenticated?: () => void;
  fetch?: typeof globalThis.fetch;
}

async function isMfaRequired(response: Response): Promise<boolean> {
  if (response.status !== 403) {
    return false;
  }
  const body: unknown = await response
    .clone()
    .json()
    .catch(() => null);
  return isProblem(body) && body.code === MFA_REQUIRED;
}

function withToken(request: Request, token: string): Request {
  const retry = new Request(request);
  retry.headers.set("Authorization", `Bearer ${token}`);
  return retry;
}

export function createApiClient({
  baseUrl = process.env.NEXT_PUBLIC_API_BASE_URL,
  getAccessToken,
  refresh,
  onUnauthenticated,
  fetch,
}: ApiClientOptions) {
  const send = (request: Request) => (fetch ?? globalThis.fetch)(request);

  /*
   * openapi-fetch middleware cannot re-issue a request, so the retry lives in a fetch wrapper. The request is cloned
   * before the first send so a body can be sent again. A request is retried at most once: after a refresh (401) or
   * after a second-factor verification (403 auth.mfa_required), never both and never in a loop.
   */
  const retrying: typeof globalThis.fetch = async (input, init) => {
    const request = new Request(input, init);
    const spare = request.clone();
    const response = await send(request);

    if (response.status === 401) {
      const sentToken = request.headers.has("Authorization");
      const token = sentToken && refresh ? await refresh() : null;
      if (token === null) {
        onUnauthenticated?.();
        return response;
      }
      const second = await send(withToken(spare, token));
      if (second.status === 401) {
        onUnauthenticated?.();
      }
      return second;
    }

    if (await isMfaRequired(response)) {
      if (!(await requestVerification())) {
        return response;
      }
      const token = await getAccessToken();
      return send(token === null ? spare : withToken(spare, token));
    }

    return response;
  };

  const client = createClient<paths>({ baseUrl, fetch: retrying });

  const bearer: Middleware = {
    async onRequest({ request }) {
      const token = await getAccessToken();
      if (token !== null) {
        request.headers.set("Authorization", `Bearer ${token}`);
      }
      return request;
    },
  };
  client.use(bearer);

  return client;
}

/** Navigates the browser to the sign-in page of the current locale, remembering where the user was. */
export function redirectToLogin(): void {
  if (typeof window === "undefined") {
    return;
  }
  const { pathname, search } = window.location;
  const locale = localeOfPath(pathname);
  if (pathname === `/${locale}/login`) {
    return;
  }
  // A full navigation on purpose: it drops every cache and in-memory state of the expired session.
  // eslint-disable-next-line @next/next/no-location-assign-relative-destination
  window.location.assign(`/${locale}/login?next=${encodeURIComponent(`${pathname}${search}`)}`);
}

/**
 * The browser session is the token source (reading the session on the client is fine, it only feeds the bearer;
 * the server decides identity from the verified token). On the server there is no browser session: requests
 * from there use `createServerApi()`. The Supabase client is imported on first use, so pages that only call
 * public endpoints (the sign-in screen) do not download it up front.
 */
export const api = createApiClient({
  getAccessToken: async () => {
    if (typeof window === "undefined") {
      return null;
    }
    const { createBrowserSupabase } = await import("@/lib/supabase/client");
    const { data } = await createBrowserSupabase().auth.getSession();
    return data.session?.access_token ?? null;
  },
  refresh: async () => {
    const { createBrowserSupabase } = await import("@/lib/supabase/client");
    const { data } = await createBrowserSupabase().auth.refreshSession();
    return data.session?.access_token ?? null;
  },
  onUnauthenticated: redirectToLogin,
});

/** For public endpoints (the institution's record): never sends a token and never reacts to a 401. */
export const publicApi = createApiClient({ getAccessToken: () => null });
