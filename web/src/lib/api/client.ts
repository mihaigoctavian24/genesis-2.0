import createClient, { type Middleware } from "openapi-fetch";
import type { components, paths } from "./schema";

export type MeDto = components["schemas"]["MeDto"];
export type GenesisProblem = components["schemas"]["GenesisProblem"];

/** Thrown by query functions when the API answers with a problem document. */
export class ApiError extends Error {
  constructor(readonly problem: GenesisProblem) {
    super(problem.title ?? problem.code);
    this.name = "ApiError";
  }
}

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
