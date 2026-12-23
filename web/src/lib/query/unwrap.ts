import type { Client } from "openapi-fetch";
import { ApiError } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";

/** The typed API client: the browser one (`api`) or the server one (`createServerApi`). */
export type ApiClient = Client<paths>;

/** The result shape every `openapi-fetch` call resolves to. */
interface FetchResult<T> {
  data?: T | undefined;
  error?: unknown;
  response: Response;
}

/** The body of a successful call; any other answer becomes the `ApiError` the screens already handle. */
export async function unwrap<T>(call: Promise<FetchResult<T>>): Promise<T> {
  const { data, error, response } = await call;
  // `error` is a string for non-JSON bodies and undefined for empty ones, so the status decides.
  if (!response.ok || data === undefined) {
    throw ApiError.from(response, error);
  }
  return data;
}
