import { describe, expect, it } from "vitest";
import { deriveBadge } from "./badge";
import { deriveStrip } from "./strip";
import {
  ALL_WEEKS,
  assertWeekMask,
  evenWeeks,
  maskFromHex,
  maskFromWeeks,
  not,
  oddWeeks,
  popcount,
  toHex,
  weeksOf,
} from "./week-mask";

describe("week mask helpers", () => {
  it("builds masks from weeks, exactly above 2^53", () => {
    expect(maskFromWeeks([1, 7])).toBe(0x41n);
    expect(maskFromWeeks([63])).toBe(1n << 62n);
    expect(weeksOf(maskFromWeeks([54, 63]))).toEqual([54, 63]);
  });

  it.each([[0], [64], [1.5], [Number.NaN]])("rejects week %s", (week) => {
    expect(() => maskFromWeeks([week])).toThrow(RangeError);
  });

  it("parses canonical hex only", () => {
    expect(maskFromHex("0x3FFF")).toBe(0x3fffn);
    expect(maskFromHex("0x0")).toBe(0n);
    for (const bad of [
      "0x3fff",
      "3FFF",
      "0x8000000000000000",
      "0x",
      "0x0x1",
      "",
      "0x00FF",
      "0x00",
      "0x03FFF",
      "0x07FFFFFFFFFFFFFFF",
    ]) {
      expect(() => maskFromHex(bad)).toThrow(RangeError);
    }
  });

  it("counts, lists and prints", () => {
    expect(popcount(0x3fffn)).toBe(14);
    expect(weeksOf(0x41n)).toEqual([1, 7]);
    expect(toHex(0n)).toBe("0x0");
    expect(toHex(1n << 62n)).toBe("0x4000000000000000");
    expect(popcount(ALL_WEEKS)).toBe(63);
    expect(oddWeeks(14)).toBe(0x1555n);
    expect(evenWeeks(14)).toBe(0x2aaan);
  });
});

describe("domain of a mask (mirror of the .NET WeekMask constructor)", () => {
  const illegal = [-1n, -16384n, ~0x3fffn, 1n << 63n, (1n << 63n) | 3n, 1n << 64n];

  it.each(illegal.map((m) => [m]))("popcount refuses %s instead of looping", (mask) => {
    expect(() => popcount(mask)).toThrow(RangeError);
  });

  it.each(illegal.map((m) => [m]))("weeksOf, toHex, not and assertWeekMask refuse %s", (mask) => {
    expect(() => weeksOf(mask)).toThrow(RangeError);
    expect(() => toHex(mask)).toThrow(RangeError);
    expect(() => not(mask)).toThrow(RangeError);
    expect(() => assertWeekMask(mask)).toThrow(RangeError);
  });

  it("refuses a mask that is not a bigint", () => {
    for (const bad of [5, "0x5", null, undefined]) {
      expect(() => popcount(bad as unknown as bigint)).toThrow(TypeError);
      expect(() => toHex(bad as unknown as bigint)).toThrow(TypeError);
    }
    expect(() => maskFromHex(5 as unknown as string)).toThrow(TypeError);
  });

  it("accepts the bounds 0 and 2^63-1", () => {
    expect(popcount(0n)).toBe(0);
    expect(toHex(ALL_WEEKS)).toBe("0x7FFFFFFFFFFFFFFF");
    expect(weeksOf(ALL_WEEKS)).toHaveLength(63);
  });

  it("complements within the 63 legal weeks", () => {
    expect(not(0x3fffn)).toBe(ALL_WEEKS & ~0x3fffn);
    expect(popcount(not(0x3fffn))).toBe(49);
    expect(not(0n)).toBe(ALL_WEEKS);
    expect(not(ALL_WEEKS)).toBe(0n);
    expect(not(not(0x1555n))).toBe(0x1555n);
  });
});

describe("domain of the parity helpers, badge and strip (mirror of .NET)", () => {
  it.each([[-1], [64], [1.5], [Number.NaN], [Number.POSITIVE_INFINITY]])(
    "oddWeeks and evenWeeks refuse a week count of %s",
    (n) => {
      expect(() => oddWeeks(n)).toThrow(RangeError);
      expect(() => evenWeeks(n)).toThrow(RangeError);
    },
  );

  it("builds parity masks for every count 0..63 within the legal weeks", () => {
    expect(oddWeeks(0)).toBe(0n);
    expect(evenWeeks(0)).toBe(0n);
    expect(oddWeeks(63) | evenWeeks(63)).toBe(ALL_WEEKS);
    expect(oddWeeks(63) & evenWeeks(63)).toBe(0n);
    for (let n = 0; n <= 63; n++) {
      expect(weeksOf(oddWeeks(n))).toEqual(
        Array.from({ length: n }, (_, i) => i + 1).filter((w) => w % 2 === 1),
      );
    }
  });

  it.each([[1n << 63n], [(1n << 63n) | 3n], [-1n]])("deriveBadge refuses the mask %s", (mask) => {
    expect(() => deriveBadge(mask, ALL_WEEKS, null, 1)).toThrow(RangeError);
    expect(() => deriveBadge(0x3fffn, mask, null, 1)).toThrow(RangeError);
  });

  it("deriveBadge refuses a non-integer meetings per week", () => {
    expect(() => deriveBadge(0x3fffn, 0x3fffn, null, 1.5)).toThrow(TypeError);
  });

  it.each([[1n << 63n], [-1n]])("deriveStrip refuses the mask %s", (mask) => {
    expect(() => deriveStrip(mask, 14, null)).toThrow(RangeError);
  });

  it.each([[0], [64], [1.5]])("deriveStrip refuses a week count of %s", (n) => {
    expect(() => deriveStrip(0n, n, null)).toThrow(RangeError);
  });
});

describe("badge and strip", () => {
  it("derives a biweekly odd badge", () => {
    expect(deriveBadge(0x1555n, 0x3fffn, null, 1)).toEqual({
      kind: "biweekly",
      parity: "odd",
      period: null,
      weekCount: 7,
      singleWeek: null,
      doubled: false,
    });
  });

  it("places the module separator only when weeks follow it", () => {
    expect(deriveStrip(0x7fn, 14, "M1").moduleSeparatorAfter).toBe(7);
    expect(deriveStrip(0x7fn, 7, "M1").moduleSeparatorAfter).toBeNull();
    expect(() => deriveStrip(0n, 0, null)).toThrow(RangeError);
  });
});
