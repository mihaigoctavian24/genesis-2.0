import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { deriveBadge, type RecurrenceBadge } from "./badge";
import { deriveStrip } from "./strip";
import { maskFromHex } from "./week-mask";

interface Vector {
  id: string;
  mask: string;
  period: { code: string | null; mask: string };
  meeting: number;
  weeks: number;
  badge: RecurrenceBadge;
  strip: { cells: number[]; moduleSeparatorAfter: number | null };
}

const isRecord = (x: unknown): x is Record<string, unknown> => typeof x === "object" && x !== null;
const isNullable = <T>(x: unknown, guard: (v: unknown) => v is T): x is T | null =>
  x === null || guard(x);
const isString = (x: unknown): x is string => typeof x === "string";
const isNumber = (x: unknown): x is number => typeof x === "number";

function isBadge(x: unknown): x is RecurrenceBadge {
  return (
    isRecord(x) &&
    ["weekly", "biweekly", "single", "custom"].includes(x.kind as string) &&
    (x.parity === null || x.parity === "odd" || x.parity === "even") &&
    isNullable(x.period, isString) &&
    isNumber(x.weekCount) &&
    isNullable(x.singleWeek, isNumber) &&
    typeof x.doubled === "boolean"
  );
}

function isVector(x: unknown): x is Vector {
  return (
    isRecord(x) &&
    isString(x.id) &&
    isString(x.mask) &&
    isRecord(x.period) &&
    isNullable(x.period.code, isString) &&
    isString(x.period.mask) &&
    isNumber(x.meeting) &&
    isNumber(x.weeks) &&
    isBadge(x.badge) &&
    isRecord(x.strip) &&
    Array.isArray(x.strip.cells) &&
    x.strip.cells.every(isNumber) &&
    isNullable(x.strip.moduleSeparatorAfter, isNumber)
  );
}

function loadVectors(): Vector[] {
  const path = fileURLToPath(
    new URL("../../../../contracts/week-masks/display-vectors.json", import.meta.url),
  );
  const parsed: unknown = JSON.parse(readFileSync(path, "utf8"));
  if (!isRecord(parsed) || !Array.isArray(parsed.vectors) || !parsed.vectors.every(isVector)) {
    throw new Error("display-vectors.json does not match the expected shape");
  }
  return parsed.vectors;
}

const vectors = loadVectors();

describe("shared display vectors", () => {
  it("has at least 60 vectors with unique ids", () => {
    expect(vectors.length).toBeGreaterThanOrEqual(60);
    expect(new Set(vectors.map((v) => v.id)).size).toBe(vectors.length);
  });

  it.each(vectors.map((v) => [v.id, v] as const))("%s", (_id, v) => {
    const mask = maskFromHex(v.mask);
    expect(deriveBadge(mask, maskFromHex(v.period.mask), v.period.code, v.meeting)).toEqual(
      v.badge,
    );
    const strip = deriveStrip(mask, v.weeks, v.period.code);
    expect(strip.cells.map(Number)).toEqual(v.strip.cells);
    expect(strip.moduleSeparatorAfter).toBe(v.strip.moduleSeparatorAfter);
  });
});
