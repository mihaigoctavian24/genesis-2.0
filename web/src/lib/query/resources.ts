import { queryOptions } from "@tanstack/react-query";
import { api, ApiError, publicApi } from "@/lib/api/client";

/**
 * Freshness window (ms) per resource type. This is the only place `staleTime`
 * is declared (ADR-0015 §1): every new resource adds its entry here, and
 * query option factories for it live next to this file.
 */
export const staleTime = {
  default: 60_000,
  me: 5 * 60_000,
  institution: 10 * 60_000,
} as const satisfies Record<string, number>;

/** 401 and 403 answers are decisions, not glitches: the screen reacts to them at once. Anything else is retried twice. */
export function retryUnlessDecided(failureCount: number, error: unknown): boolean {
  if (error instanceof ApiError && (error.status === 401 || error.status === 403)) {
    return false;
  }
  return failureCount < 2;
}

export function meQuery() {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["me"],
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/me");
      // `error` is a string for non-JSON bodies and undefined for empty ones, so the status decides.
      if (!response.ok || data === undefined) {
        throw ApiError.from(response, error);
      }
      return data;
    },
    staleTime: staleTime.me,
  });
}

/** The institution's public record (names, logo, e-mail domains); anonymous, so the sign-in page can use it. */
export function institutionQuery({ enabled = true }: { enabled?: boolean } = {}) {
  return queryOptions({
    queryKey: ["institution"],
    enabled,
    queryFn: async () => {
      const { data, error, response } = await publicApi.GET("/api/v1/institution");
      if (!response.ok || data === undefined) {
        throw ApiError.from(response, error);
      }
      return data;
    },
    staleTime: staleTime.institution,
  });
}
