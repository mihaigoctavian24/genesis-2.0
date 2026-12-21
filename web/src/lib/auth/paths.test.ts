import { describe, expect, it } from "vitest";
import { isPublicPath, localeOfPath } from "./paths";

describe("isPublicPath", () => {
  it("covers the sign-in and offline pages of every locale only", () => {
    for (const path of ["/ro/login", "/en/login", "/ro/~offline", "/en/~offline"]) {
      expect(isPublicPath(path)).toBe(true);
    }
    for (const path of ["/ro", "/ro/orar", "/ro/loginx", "/login", "/fr/login"]) {
      expect(isPublicPath(path)).toBe(false);
    }
  });
});

describe("localeOfPath", () => {
  it("reads the first segment and falls back to the default locale", () => {
    expect(localeOfPath("/en/orar")).toBe("en");
    expect(localeOfPath("/orar")).toBe("ro");
    expect(localeOfPath("/")).toBe("ro");
  });
});
