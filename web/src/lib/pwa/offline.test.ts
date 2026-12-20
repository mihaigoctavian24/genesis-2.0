import { describe, expect, it } from "vitest";
import { offlineLocaleOf, offlinePages } from "./offline";

describe("offline fallback", () => {
  it("precaches one offline page per locale", () => {
    expect(offlinePages).toEqual(["/ro/~offline", "/en/~offline"]);
  });

  it("picks the offline page of the navigation's locale", () => {
    expect(offlineLocaleOf(new URL("https://app.test/en/orar"))).toBe("en");
    expect(offlineLocaleOf(new URL("https://app.test/ro"))).toBe("ro");
    expect(offlineLocaleOf(new URL("https://app.test/"))).toBe("ro");
    expect(offlineLocaleOf(new URL("https://app.test/de/x"))).toBe("ro");
  });
});
