/**
 * Freshness window (ms) per resource type. This is the only place `staleTime`
 * is declared (ADR-0015 §1): every new resource adds its entry here, and
 * query option factories for it live next to this file.
 */
export const staleTime = {
  default: 60_000,
  me: 5 * 60_000,
} as const satisfies Record<string, number>;
