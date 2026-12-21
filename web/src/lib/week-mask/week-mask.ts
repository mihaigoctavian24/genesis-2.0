/** Largest number of weeks a semester mask can address; bit 63 of the 64-bit mask is never used. */
export const MAX_WEEKS = 63;

/** The mask with every week 1..63 set. */
export const ALL_WEEKS = (1n << 63n) - 1n;

/** Canonical text: `0x`, upper-case hex digits, no leading zeros ("0x0" for the empty mask). */
const CANONICAL_HEX = /^0x(?:0|[1-9A-F][0-9A-F]*)$/;

const ODD_BITS = 0x5555_5555_5555_5555n & ALL_WEEKS;

/**
 * Refuses any value that is not a legal week mask, like the .NET `WeekMask` constructor: the value must be a
 * `bigint` in 0..2^63-1 (bit 63 never set, never negative). Throws TypeError or RangeError otherwise.
 */
export function assertWeekMask(mask: bigint): void {
  if (typeof mask !== "bigint") {
    throw new TypeError(`Week mask must be a bigint: ${String(mask)}`);
  }
  if (mask < 0n || mask > ALL_WEEKS) {
    throw new RangeError(`Week mask outside 0..2^63-1: ${mask}`);
  }
}

/** Parses a canonical mask: `0x` followed by upper-case hex digits, no leading zeros, no bit 63. Throws RangeError otherwise. */
export function maskFromHex(hex: string): bigint {
  if (typeof hex !== "string") {
    throw new TypeError(`Week mask hex must be a string: ${String(hex)}`);
  }
  if (!CANONICAL_HEX.test(hex)) {
    throw new RangeError(`Non-canonical week mask hex: ${hex}`);
  }
  const value = BigInt(hex);
  if (value > ALL_WEEKS) {
    throw new RangeError(`Week mask uses bit 63: ${hex}`);
  }
  return value;
}

/** Builds a mask from week numbers 1..63. Throws RangeError for anything else. */
export function maskFromWeeks(weeks: readonly number[]): bigint {
  let mask = 0n;
  for (const week of weeks) {
    if (!Number.isInteger(week) || week < 1 || week > MAX_WEEKS) {
      throw new RangeError(`Week out of range 1..${MAX_WEEKS}: ${week}`);
    }
    mask |= 1n << BigInt(week - 1);
  }
  return mask;
}

/** Number of weeks set in the mask. Throws for an illegal mask (negative or using bit 63). */
export function popcount(mask: bigint): number {
  assertWeekMask(mask);
  let count = 0;
  for (let rest = mask; rest !== 0n; rest &= rest - 1n) {
    count++;
  }
  return count;
}

/** Complement within the 63 legal weeks (mirror of .NET `WeekMask.Not`); never use the bare `~` on a mask. */
export function not(mask: bigint): bigint {
  assertWeekMask(mask);
  return ~mask & ALL_WEEKS;
}

/** The week numbers set in the mask, ascending. Throws for an illegal mask. */
export function weeksOf(mask: bigint): number[] {
  assertWeekMask(mask);
  const weeks: number[] = [];
  for (let week = 1; week <= MAX_WEEKS; week++) {
    if (((mask >> BigInt(week - 1)) & 1n) === 1n) {
      weeks.push(week);
    }
  }
  return weeks;
}

/** Canonical hex text: upper case, `0x` prefix, no padding. Throws for an illegal mask. */
export function toHex(mask: bigint): string {
  assertWeekMask(mask);
  return `0x${mask.toString(16).toUpperCase()}`;
}

/** Odd weeks 1, 3, 5, ... among weeks 1..`n` (`n` an integer 0..63). */
export function oddWeeks(n: number): bigint {
  return parity(n, ODD_BITS);
}

/** Even weeks 2, 4, 6, ... among weeks 1..`n` (`n` an integer 0..63). */
export function evenWeeks(n: number): bigint {
  return parity(n, (ODD_BITS << 1n) & ALL_WEEKS);
}

function parity(n: number, pattern: bigint): bigint {
  if (!Number.isInteger(n) || n < 0 || n > MAX_WEEKS) {
    throw new RangeError(`Week count out of range 0..${MAX_WEEKS}: ${n}`);
  }
  return pattern & ((1n << BigInt(n)) - 1n);
}
