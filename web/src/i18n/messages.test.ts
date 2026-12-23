import { existsSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { catalogue, namespaces } from "@/test/catalogue";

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
  const roFlat = flatten(catalogue("ro"));
  const enFlat = flatten(catalogue("en"));

  it("are split by namespace, one file per namespace", () => {
    expect(existsSync("messages/ro.json")).toBe(false);
    expect(existsSync("messages/en.json")).toBe(false);
    expect(namespaces("ro").length).toBeGreaterThan(0);
  });

  it("have the same namespace files in ro and en", () => {
    expect(namespaces("ro")).toEqual(namespaces("en"));
  });

  it("have identical key sets in every namespace", () => {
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
