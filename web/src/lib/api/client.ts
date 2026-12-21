import createClient, { type Middleware } from "openapi-fetch";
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

function isProblem(value: unknown): value is GenesisProblem {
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

export interface ApiClientOptions {
  baseUrl?: string;
  /** Supplies the bearer token per request; returning `null` sends the request unauthenticated. */
  getAccessToken: AccessTokenSource;
  fetch?: typeof globalThis.fetch;
}

export function createApiClient({
  baseUrl = process.env.NEXT_PUBLIC_API_BASE_URL,
  getAccessToken,
  fetch,
}: ApiClientOptions) {
  const client = createClient<paths>({ baseUrl, fetch });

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

/** The session source is wired with authentication; until then requests carry no token. */
export const api = createApiClient({ getAccessToken: () => null });
