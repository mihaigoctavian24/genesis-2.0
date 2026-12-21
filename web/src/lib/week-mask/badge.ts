import { ALL_WEEKS, assertWeekMask, oddWeeks, evenWeeks, popcount, weeksOf } from "./week-mask";

export type BadgeKind = "weekly" | "biweekly" | "single" | "custom";

/** The semantic code of a recurrence badge; labels come from internationalisation. */
export interface RecurrenceBadge {
  kind: BadgeKind;
  parity: "odd" | "even" | null;
  period: string | null;
  weekCount: number;
  singleWeek: number | null;
  doubled: boolean;
}

/**
 * Derives the badge of a series mask within its delivery period. A single week is checked first;
 * an empty mask or a mask outside the period is custom. Both masks must be legal (0..2^63-1) and
 * `meetingsPerWeek` an integer, as in .NET; anything else throws.
 */
export function deriveBadge(
  mask: bigint,
  periodMask: bigint,
  periodCode: string | null,
  meetingsPerWeek: number,
): RecurrenceBadge {
  assertWeekMask(mask);
  assertWeekMask(periodMask);
  if (!Number.isInteger(meetingsPerWeek)) {
    throw new TypeError(`meetingsPerWeek must be an integer: ${meetingsPerWeek}`);
  }
  const count = popcount(mask);
  if (count === 1) {
    return {
      kind: "single",
      parity: null,
      period: null,
      weekCount: 1,
      singleWeek: weeksOf(mask)[0] ?? null,
      doubled: false,
    };
  }
  if (count === 0 || (mask & ~periodMask) !== 0n) {
    return custom(count);
  }
  const doubled = meetingsPerWeek >= 2;
  const inPeriod = (parity: "odd" | "even"): bigint =>
    periodMask & (parity === "odd" ? oddWeeks(63) : evenWeeks(63)) & ALL_WEEKS;
  if (mask === periodMask) {
    return {
      kind: "weekly",
      parity: null,
      period: periodCode,
      weekCount: count,
      singleWeek: null,
      doubled,
    };
  }
  for (const parity of ["odd", "even"] as const) {
    if (mask === inPeriod(parity)) {
      return {
        kind: "biweekly",
        parity,
        period: periodCode,
        weekCount: count,
        singleWeek: null,
        doubled,
      };
    }
  }
  return custom(count);
}

function custom(weekCount: number): RecurrenceBadge {
  return {
    kind: "custom",
    parity: null,
    period: null,
    weekCount,
    singleWeek: null,
    doubled: false,
  };
}
