import { describe, expect, it } from "vitest";
import { isNetworkOnly, runtimeCaching, staticAssetKind } from "./runtime-caching";

const self = "https://app.example.test";
const origins = {
  apiOrigin: "https://api.example.test",
  supabaseOrigin: "https://project.supabase.example.test",
};

const url = (value: string) => new URL(value, self);

describe("isNetworkOnly", () => {
  it.each([
    "https://api.example.test/api/v1/me",
    // A path that looks like a static file must not slip into a cache either.
    "https://api.example.test/api/v1/export.json",
    "https://project.supabase.example.test/auth/v1/user",
    "https://project.supabase.example.test/auth/v1/.well-known/jwks.json",
    "https://elsewhere.example.test/logo.png",
  ])("never caches %s", (value) => {
    expect(isNetworkOnly(url(value), self, origins)).toBe(true);
  });

  it.each([
    "/ro",
    "/en/~offline",
    "/csp-report",
    "/api/anything",
    "/manifest.webmanifest",
    "/_next/data/x.json",
  ])("does not cache the same-origin page or handler %s", (path) => {
    expect(isNetworkOnly(url(path), self, origins)).toBe(true);
  });

  it.each([
    "/_next/static/chunks/app-1a2b.js",
    "/_next/static/css/app.css",
    "/icons/icon-192.png",
    "/fonts/x.woff2",
  ])("keeps the same-origin static asset %s cacheable", (path) => {
    expect(isNetworkOnly(url(path), self, origins)).toBe(false);
  });

  it("treats the API as network-only even when it shares the app's origin", () => {
    expect(isNetworkOnly(url("/_next/static/x.js"), self, { apiOrigin: self })).toBe(true);
  });
});

describe("staticAssetKind", () => {
  it("classifies build output, fonts, images and styles", () => {
    expect(staticAssetKind(url("/_next/static/media/f.woff2"))).toBe("next-static");
    expect(staticAssetKind(url("/fonts/a.woff2"))).toBe("font");
    expect(staticAssetKind(url("/icons/a.svg"))).toBe("image");
    expect(staticAssetKind(url("/styles/a.css"))).toBe("style");
    expect(staticAssetKind(url("/_next/image?url=%2Fa.png"))).toBeUndefined();
  });
});

describe("runtimeCaching", () => {
  it("answers API and Supabase requests with the network-only rule first", () => {
    const [first] = runtimeCaching(self, origins);
    const matcher = first?.matcher;
    expect(typeof matcher).toBe("function");
    if (typeof matcher !== "function") {
      return;
    }
    const match = (value: string): unknown =>
      matcher({
        url: url(value),
        sameOrigin: url(value).origin === self,
        request: new Request(url(value)),
        event: {} as ExtendableEvent,
      });
    expect(match("https://api.example.test/api/v1/me")).toBe(true);
    expect(match("https://project.supabase.example.test/auth/v1/user")).toBe(true);
    expect(match("/_next/static/chunks/a.js")).toBe(false);
    expect(first?.handler.constructor.name).toBe("NetworkOnly");
  });
});
