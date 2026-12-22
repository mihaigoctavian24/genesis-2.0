import { describe, expect, it } from "vitest";
import { deriveBadge, maskFromWeeks } from "@/lib/week-mask";
import { badgeCode, maskValue, nextFocusIndex, presetMask, toggleWeek } from "./logic";

const period = (1n << 14n) - 1n;

describe("badgeCode", () => {
  it("maps weekly, odd, even and module periods to S, I, P, M1, M2", () => {
    expect(badgeCode(deriveBadge(period, period, null, 1))).toBe("S");
    expect(badgeCode(deriveBadge(presetMask("odd", 14), period, null, 1))).toBe("I");
    expect(badgeCode(deriveBadge(presetMask("even", 14), period, null, 1))).toBe("P");
    const m1 = presetMask("m1", 14);
    expect(badgeCode(deriveBadge(m1, m1, "M1", 1))).toBe("M1");
    const m2 = presetMask("m2", 14);
    expect(badgeCode(deriveBadge(m2, m2, "M2", 1))).toBe("M2");
  });
  it("has no code for a single or custom week set, and keeps doubled apart", () => {
    expect(badgeCode(deriveBadge(maskFromWeeks([3]), period, null, 1))).toBeNull();
    expect(badgeCode(deriveBadge(maskFromWeeks([1, 2, 5]), period, null, 1))).toBeNull();
    expect(deriveBadge(period, period, null, 2).doubled).toBe(true);
  });
});

describe("presets and toggling", () => {
  it("builds masks over the semester weeks only", () => {
    expect(maskValue(presetMask("odd", 14)).weeks).toEqual([1, 3, 5, 7, 9, 11, 13]);
    expect(maskValue(presetMask("even", 14)).weeks).toEqual([2, 4, 6, 8, 10, 12, 14]);
    expect(maskValue(presetMask("m2", 14)).weeks).toEqual([8, 9, 10, 11, 12, 13, 14]);
    expect(maskValue(presetMask("first10", 14)).weeks).toHaveLength(10);
  });
  it("toggles week 3 and reports hex with weeks, never a number", () => {
    const m = toggleWeek(0n, 3);
    expect(maskValue(m)).toEqual({ hex: "0x4", weeks: [3] });
    expect(toggleWeek(m, 3)).toBe(0n);
  });
});

describe("nextFocusIndex", () => {
  it("clamps at both ends and ignores other keys", () => {
    expect(nextFocusIndex("ArrowRight", 13, 14)).toBe(13);
    expect(nextFocusIndex("ArrowLeft", 0, 14)).toBe(0);
    expect(nextFocusIndex("End", 2, 14)).toBe(13);
    expect(nextFocusIndex("a", 2, 14)).toBeNull();
  });
});
