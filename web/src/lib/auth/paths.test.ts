import { describe, expect, it } from "vitest";
import { isLoginPath, isPublicPath, localeOfPath, safeNext } from "./paths";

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

describe("isLoginPath", () => {
  it("matches the sign-in page of each locale only", () => {
    expect(isLoginPath("/ro/login")).toBe(true);
    expect(isLoginPath("/en/login/")).toBe(true);
    expect(isLoginPath("/ro/loginx")).toBe(false);
    expect(isLoginPath("/ro")).toBe(false);
  });
});

describe("localeOfPath", () => {
  it("reads the first segment and falls back to the default locale", () => {
    expect(localeOfPath("/en/orar")).toBe("en");
    expect(localeOfPath("/orar")).toBe("ro");
    expect(localeOfPath("/")).toBe("ro");
  });
});

/** Resolves a value the way the router does after sign-in (`new URL(href, location.href)`). */
function resolved(path: string): URL {
  return new URL(path, "https://genesis-schedule.app/ro/login");
}

describe("safeNext", () => {
  it("keeps paths of this site, with their query and fragment", () => {
    expect(safeNext("/ro/orar?x=1", "ro")).toBe("/ro/orar?x=1");
    expect(safeNext("/en/orar#zi", "en")).toBe("/en/orar#zi");
    expect(safeNext("/ro/users/ana.pop", "ro")).toBe("/ro/users/ana.pop");
  });

  it("refuses absolute and protocol-relative URLs", () => {
    for (const value of [
      undefined,
      "",
      "orar",
      "https://evil.example",
      "http:evil.example",
      "javascript:alert(1)",
      "//evil.example",
      "///evil.example",
      " //evil.example",
    ]) {
      expect(safeNext(value, "en")).toBe("/en");
    }
  });

  it("refuses control characters, which the URL parser strips (CR-01)", () => {
    for (const value of [
      "/\t/evil.example",
      "/\n/evil.example",
      "/\r/evil.example",
      "/\r\n//evil.example",
      "/\t\t/evil.example/ro",
      "/\u0000/evil.example",
      "/\u001F/evil.example",
      "/\u007F/evil.example",
      "/ro/orar\t",
    ]) {
      expect(safeNext(value, "ro")).toBe("/ro");
    }
  });

  it("refuses backslashes in any position", () => {
    for (const value of ["/\\evil.example", "/\\/evil.example", "\\\\evil.example", "/ro/\\x"]) {
      expect(safeNext(value, "ro")).toBe("/ro");
    }
  });

  it("refuses dot segments that normalise to a protocol-relative path", () => {
    for (const value of ["/.//evil.example", "/..//evil.example", "/ro/..//evil.example"]) {
      expect(safeNext(value, "ro")).toBe("/ro");
    }
  });

  it("keeps percent-encoded forms as paths of this site, never as another origin", () => {
    // `useSearchParams` decodes once; a value still encoded after that stays an encoded path segment.
    for (const value of [
      "/%09/evil.example",
      "/%2F/evil.example",
      "/%5C/evil.example",
      "/%2F%2Fevil.example",
    ]) {
      const kept = safeNext(value, "ro");
      expect(kept).toBe(value);
      expect(resolved(kept).origin).toBe("https://genesis-schedule.app");
    }
  });

  it("never points back to the sign-in page (IN-14)", () => {
    expect(safeNext("/ro/login", "ro")).toBe("/ro");
    expect(safeNext("/en/login?next=/en", "en")).toBe("/en");
    expect(safeNext("/ro/./login", "ro")).toBe("/ro");
  });

  it("returns only values that resolve to this origin", () => {
    const attempts = [
      "/\t/evil.example",
      "/%09/evil.example",
      "/.//evil.example",
      "/ro/orar?next=//evil.example",
      "/ro/orar#//evil.example",
    ];
    for (const value of attempts) {
      expect(resolved(safeNext(value, "ro")).origin).toBe("https://genesis-schedule.app");
    }
  });
});
