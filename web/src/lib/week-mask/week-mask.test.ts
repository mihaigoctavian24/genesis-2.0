import { describe, expect, it } from "vitest";
import { deriveBadge } from "./badge";
import { deriveStrip } from "./strip";
import {
  ALL_WEEKS,
  evenWeeks,
  maskFromHex,
  maskFromWeeks,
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
    for (const bad of ["0x3fff", "3FFF", "0x8000000000000000", "0x", "0x0x1", ""]) {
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
