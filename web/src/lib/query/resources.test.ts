import { describe, expect, it } from "vitest";
import { makeQueryClient } from "./client";
import { staleTime } from "./resources";

describe("staleTime registry", () => {
  it("holds positive finite millisecond values", () => {
    for (const value of Object.values(staleTime)) {
      expect(Number.isFinite(value)).toBe(true);
      expect(value).toBeGreaterThan(0);
    }
  });

  it("sets the current user to 5 minutes and defines a default", () => {
    expect(staleTime.me).toBe(5 * 60_000);
    expect(staleTime.default).toBeGreaterThan(0);
  });

  it("feeds the query client default", () => {
    expect(makeQueryClient().getDefaultOptions().queries?.staleTime).toBe(staleTime.default);
  });
});
