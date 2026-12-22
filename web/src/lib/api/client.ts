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

  get code(): string {
    return this.problem.code;
  }

  /** Field-level messages of a `validation.failed` problem, keyed by field path. */
  get errors(): Record<string, string[]> | undefined {
    return this.problem.errors ?? undefined;
  }

  /** The named values (room, interval, row...) the catalogue message needs. */
  get params(): Record<string, string> | undefined {
    return this.problem.params ?? undefined;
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

/**
 * What a session refresh achieved: a new access token; `gone` when the session is over (the refresh token was
 * refused or there is no session); `retry` when the refresh failed for a reason that may pass (offline, a 5xx from
 * Auth), in which case the session is kept and the request fails like any other network error.
 */
export type RefreshOutcome =
  { kind: "token"; token: string } | { kind: "gone" } | { kind: "retry" };

export interface ApiClientOptions {
  baseUrl?: string;
  /** Supplies the bearer token per request; returning `null` sends the request unauthenticated. */
  getAccessToken: AccessTokenSource;
  /** Renews the session after a 401. */
  refresh?: () => Promise<RefreshOutcome>;
  /** Called when the caller has no usable session (second 401, or a 401 the session cannot recover from). */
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

/**
 * Only an action the user started asks for the second factor: a read (a background refetch on window focus, for
 * instance) that gets `auth.mfa_required` surfaces the error instead of opening the dialog by itself.
 */
function isAction(request: Request): boolean {
  return request.method !== "GET" && request.method !== "HEAD";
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

  /** Opens the second-factor dialog and, once verified, sends the action again with the new token. */
  async function verifyAndRetry(refused: Response, copy: Request): Promise<Response> {
    if (!(await requestVerification())) {
      return refused;
    }
    const token = await getAccessToken();
    return send(token === null ? copy : withToken(copy, token));
  }

  /*
   * openapi-fetch middleware cannot re-issue a request, so the retry lives in a fetch wrapper. The request is cloned
   * before the first send so a body can be sent again. A request is retried at most twice and never in a loop:
   * once after a refresh (401) and once after a second-factor verification (403 auth.mfa_required on an action),
   * in that order.
   */
  const retrying: typeof globalThis.fetch = async (input, init) => {
    const request = new Request(input, init);
    const afterRefresh = request.clone();
    const afterVerification = request.clone();
    const response = await send(request);

    if (response.status === 401) {
      const sentToken = request.headers.has("Authorization");
      const outcome: RefreshOutcome = sentToken && refresh ? await refresh() : { kind: "gone" };
      if (outcome.kind === "retry") {
        return response;
      }
      if (outcome.kind === "gone") {
        onUnauthenticated?.();
        return response;
      }
      const second = await send(withToken(afterRefresh, outcome.token));
      if (second.status === 401) {
        onUnauthenticated?.();
        return second;
      }
      if (isAction(request) && (await isMfaRequired(second))) {
        return verifyAndRetry(second, afterVerification);
      }
      return second;
    }

    if (isAction(request) && (await isMfaRequired(response))) {
      return verifyAndRetry(response, afterVerification);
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

/** The part of a Supabase `AuthError` the refresh outcome reads. */
interface RefreshErrorLike {
  name?: string;
  status?: number | undefined;
  code?: string | undefined;
}

const SESSION_GONE_CODES = new Set([
  "refresh_token_not_found",
  "refresh_token_already_used",
  "session_not_found",
  "session_expired",
  "user_not_found",
  "user_banned",
]);

/** Classifies the answer of `auth.refreshSession()`. */
export function refreshOutcome(
  token: string | undefined,
  error: RefreshErrorLike | null,
): RefreshOutcome {
  if (token) {
    return { kind: "token", token };
  }
  if (error === null) {
    return { kind: "gone" };
  }
  if (
    error.name === "AuthSessionMissingError" ||
    (error.code !== undefined && SESSION_GONE_CODES.has(error.code)) ||
    error.status === 400 ||
    error.status === 401 ||
    error.status === 403
  ) {
    return { kind: "gone" };
  }
  return { kind: "retry" };
}

/** Navigates the browser to the sign-in page of the current locale, remembering where the user was. */
export function redirectToLogin(): boolean {
  if (typeof window === "undefined") {
    return false;
  }
  const { pathname, search } = window.location;
  const locale = localeOfPath(pathname);
  if (pathname === `/${locale}/login`) {
    return false;
  }
  // A full navigation on purpose: it drops every cache and in-memory state of the expired session.
  // eslint-disable-next-line @next/next/no-location-assign-relative-destination
  window.location.assign(`/${locale}/login?next=${encodeURIComponent(`${pathname}${search}`)}`);
  return true;
}

/**
 * The reaction to a session the API no longer accepts: end the local cookie session first (otherwise the proxy,
 * whose claims still verify, sends the user straight back and they loop between the page and sign-in), then go to
 * sign-in. Concurrent 401s share one sign-out and one navigation.
 */
export function createUnauthenticatedHandler(
  signOutLocally: () => Promise<unknown>,
  navigate: () => boolean,
): () => void {
  let redirecting = false;
  return () => {
    if (redirecting) {
      return;
    }
    redirecting = true;
    void signOutLocally()
      .catch(() => undefined)
      .then(() => {
        if (!navigate()) {
          redirecting = false;
        }
      });
  };
}

async function browserAuth() {
  const { createBrowserSupabase } = await import("@/lib/supabase/client");
  return createBrowserSupabase().auth;
}

/**
 * The browser session is the token source (reading the session on the client is fine, it only feeds the bearer;
 * the server decides identity from the verified token). The Supabase client is imported on first use, so pages that
 * only call public endpoints (the sign-in screen) do not download it up front.
 */
export const api = createApiClient({
  getAccessToken: async () => {
    if (typeof window === "undefined") {
      return null;
    }
    const { data } = await (await browserAuth()).getSession();
    return data.session?.access_token ?? null;
  },
  refresh: async () => {
    try {
      const { data, error } = await (await browserAuth()).refreshSession();
      return refreshOutcome(data.session?.access_token, error);
    } catch {
      return { kind: "retry" };
    }
  },
  onUnauthenticated: createUnauthenticatedHandler(
    async () => (await browserAuth()).signOut({ scope: "local" }),
    redirectToLogin,
  ),
});

/** For public endpoints (the institution's record): never sends a token and never reacts to a 401. */
export const publicApi = createApiClient({ getAccessToken: () => null });
