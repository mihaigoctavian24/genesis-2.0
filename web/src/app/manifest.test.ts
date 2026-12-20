import { describe, expect, it } from "vitest";
import manifest from "./manifest";

describe("web manifest", () => {
  const m = manifest();

  it("is an installable standalone app starting at /ro", () => {
    expect(m.start_url).toBe("/ro");
    expect(m.display).toBe("standalone");
    expect(m.scope).toBe("/");
  });

  it("declares 192, 512 and a maskable 512 icon", () => {
    const icons = m.icons ?? [];
    expect(icons.map((i) => i.sizes)).toEqual(["192x192", "512x512", "512x512"]);
    expect(icons.filter((i) => i.purpose === "maskable")).toHaveLength(1);
  });
});
