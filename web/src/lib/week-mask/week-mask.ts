/** Largest number of weeks a semester mask can address; bit 63 of the 64-bit mask is never used. */
export const MAX_WEEKS = 63;

/** The mask with every week 1..63 set. */
export const ALL_WEEKS = (1n << 63n) - 1n;

const CANONICAL_HEX = /^0x[0-9A-F]+$/;

/** Parses a canonical mask: `0x` followed by upper-case hex digits, no bit 63. Throws RangeError otherwise. */
export function maskFromHex(hex: string): bigint {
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

/** Number of weeks set in the mask. */
export function popcount(mask: bigint): number {
  let count = 0;
  let rest = mask;
  while (rest !== 0n) {
    rest &= rest - 1n;
    count++;
  }
  return count;
}

/** The week numbers set in the mask, ascending. */
export function weeksOf(mask: bigint): number[] {
  const weeks: number[] = [];
  for (let week = 1; week <= MAX_WEEKS; week++) {
    if (((mask >> BigInt(week - 1)) & 1n) === 1n) {
      weeks.push(week);
    }
  }
  return weeks;
}

/** Canonical hex text: upper case, `0x` prefix, no padding. */
export function toHex(mask: bigint): string {
  return `0x${mask.toString(16).toUpperCase()}`;
}

/** Odd weeks 1, 3, 5, ... up to week `n`. */
export function oddWeeks(n: number): bigint {
  return maskFromWeeks(range(n).filter((w) => w % 2 === 1));
}

/** Even weeks 2, 4, 6, ... up to week `n`. */
export function evenWeeks(n: number): bigint {
  return maskFromWeeks(range(n).filter((w) => w % 2 === 0));
}

function range(n: number): number[] {
  return Array.from({ length: n }, (_, i) => i + 1);
}
