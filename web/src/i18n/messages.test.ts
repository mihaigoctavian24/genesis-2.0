import { describe, expect, it } from "vitest";
import en from "../../messages/en.json";
import ro from "../../messages/ro.json";

function flatten(value: unknown, prefix = ""): Map<string, string> {
  const out = new Map<string, string>();
  if (typeof value === "string") {
    out.set(prefix, value);
  } else if (value !== null && typeof value === "object") {
    for (const [key, child] of Object.entries(value)) {
      for (const [path, leaf] of flatten(child, prefix ? `${prefix}.${key}` : key)) {
        out.set(path, leaf);
      }
    }
  }
  return out;
}

describe("message catalogues", () => {
  const roFlat = flatten(ro);
  const enFlat = flatten(en);

  it("have identical key sets", () => {
    expect([...roFlat.keys()].sort()).toEqual([...enFlat.keys()].sort());
  });

  it("contain no empty strings", () => {
    for (const [name, flat] of [
      ["ro", roFlat],
      ["en", enFlat],
    ] as const) {
      for (const [path, text] of flat) {
        expect(text.trim(), `${name}:${path}`).not.toBe("");
      }
    }
  });
});
