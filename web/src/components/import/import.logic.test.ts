import { describe, expect, it } from "vitest";
import { canConfirm, errorsByRow, stepIndex } from "./logic";

describe("import logic", () => {
  const err = { row: 3, column: "room", code: "validation.failed" };
  it("blocks confirmation while a blocking error exists or the job is busy", () => {
    expect(canConfirm("preview", [err], false)).toBe(false);
    expect(canConfirm("preview", [{ ...err, blocking: false }], false)).toBe(true);
    expect(canConfirm("preview", [], true)).toBe(false);
    expect(canConfirm("upload", [], false)).toBe(false);
  });
  it("groups errors by row in row order", () => {
    const map = errorsByRow([{ ...err, row: 5 }, err, { ...err, column: "capacity" }]);
    expect([...map.keys()]).toEqual([3, 5]);
    expect(map.get(3)).toHaveLength(2);
  });
  it("orders the steps", () => {
    expect(stepIndex("confirm")).toBeGreaterThan(stepIndex("preview"));
  });
});
