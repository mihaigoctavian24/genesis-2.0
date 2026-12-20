import { describe, expect, it } from "vitest";
import { makeQueryClient } from "./client";
import { meQuery, staleTime } from "./resources";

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

  it("keys the current user query and uses its registered freshness", () => {
    const options = meQuery();
    expect(options.queryKey).toEqual(["me"]);
    expect(options.staleTime).toBe(staleTime.me);
  });
});
