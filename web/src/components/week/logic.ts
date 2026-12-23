import {
  ALL_WEEKS,
  deriveBadge,
  evenWeeks,
  maskFromWeeks,
  oddWeeks,
  toHex,
  weeksOf,
  type RecurrenceBadge,
} from "@/lib/week-mask";

/** Everything a series mask needs to be shown: the mask is always built from weeks[] or hex, never from a JSON number. */
export interface SeriesWeeks {
  weeks?: readonly number[];
  hex?: string;
}

/** The semantic code of a badge: S, I, P, M1, M2, or null for single-week and custom masks (labelled from the week list). */
export type BadgeCode = "S" | "I" | "P" | "M1" | "M2";

export function badgeCode(badge: RecurrenceBadge): BadgeCode | null {
  if (badge.kind === "weekly") {
    return badge.period === "M1" || badge.period === "M2" ? badge.period : "S";
  }
  if (badge.kind === "biweekly") {
    return badge.parity === "odd" ? "I" : "P";
  }
  return null;
}

export { deriveBadge };

/** Presets of the editor, as masks over the first `weekCount` weeks of the semester. */
export type PresetId = "all" | "odd" | "even" | "m1" | "m2" | "first10";

export const PRESET_IDS: readonly PresetId[] = ["all", "odd", "even", "m1", "m2", "first10"];

export function presetMask(id: PresetId, weekCount: number): bigint {
  const all = (1n << BigInt(weekCount)) - 1n;
  const firstModule = (1n << BigInt(Math.min(7, weekCount))) - 1n;
  switch (id) {
    case "all":
      return all;
    case "odd":
      return oddWeeks(weekCount) & all;
    case "even":
      return evenWeeks(weekCount) & all;
    case "m1":
      return firstModule;
    case "m2":
      return all & ~firstModule;
    case "first10":
      return all & ((1n << 10n) - 1n);
  }
}

/** Flips the 1-based week `week` of the mask. */
export function toggleWeek(mask: bigint, week: number): bigint {
  return mask ^ (1n << BigInt(week - 1));
}

/** The value the editor reports: hex plus weeks[], never a number. */
export function maskValue(mask: bigint): { hex: string; weeks: number[] } {
  return { hex: toHex(mask), weeks: weeksOf(mask) };
}

export function maskFromSeries(series: SeriesWeeks): bigint {
  if (series.weeks !== undefined) {
    return maskFromWeeks(series.weeks);
  }
  return series.hex === undefined
    ? 0n
    : BigInt(series.hex.startsWith("0x") ? series.hex : `0x${series.hex}`) & ALL_WEEKS;
}

/** Roving-focus target for an arrow, Home or End key over `count` weeks (0-based indexes), or null for other keys. */
export function nextFocusIndex(key: string, index: number, count: number): number | null {
  switch (key) {
    case "ArrowRight":
    case "ArrowDown":
      return Math.min(index + 1, count - 1);
    case "ArrowLeft":
    case "ArrowUp":
      return Math.max(index - 1, 0);
    case "Home":
      return 0;
    case "End":
      return count - 1;
    default:
      return null;
  }
}
