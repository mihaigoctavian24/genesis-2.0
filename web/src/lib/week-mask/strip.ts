import { MAX_WEEKS, assertWeekMask } from "./week-mask";

/** One active or inactive cell per semester week and the module boundary. */
export interface WeekStrip {
  cells: boolean[];
  moduleSeparatorAfter: number | null;
}

const FIRST_MODULE_WEEKS = 7;

/** Derives the strip of `mask` over `weekCount` weeks (1..63); the separator follows week 7 for M1 and M2 only. */
export function deriveStrip(mask: bigint, weekCount: number, periodCode: string | null): WeekStrip {
  assertWeekMask(mask);
  if (!Number.isInteger(weekCount) || weekCount < 1 || weekCount > MAX_WEEKS) {
    throw new RangeError(`weekCount out of range 1..${MAX_WEEKS}: ${weekCount}`);
  }
  const cells = Array.from({ length: weekCount }, (_, i) => ((mask >> BigInt(i)) & 1n) === 1n);
  const isModule = periodCode === "M1" || periodCode === "M2";
  return {
    cells,
    moduleSeparatorAfter: isModule && weekCount > FIRST_MODULE_WEEKS ? FIRST_MODULE_WEEKS : null,
  };
}
