import { describe, expect, it } from "vitest";
import { formatDateTime, formatTime, INSTITUTION_TIME_ZONE, resolveTimeZone } from "./index";

describe("institution time zone", () => {
  it("shows winter time (EET) after the autumn change", () => {
    expect(formatTime(new Date("2027-10-31T09:30:00Z"), "ro")).toBe("11:30");
  });

  it("shows summer time (EEST) in spring", () => {
    expect(formatTime(new Date("2027-04-06T08:30:00Z"), "ro")).toBe("11:30");
  });

  it("uses 24 h clocks in both languages", () => {
    expect(formatTime(new Date("2027-04-06T13:05:00Z"), "en")).toBe("16:05");
    expect(formatDateTime(new Date("2027-04-06T13:05:00Z"), "en")).not.toMatch(/AM|PM/i);
  });

  it("takes an explicit zone over the default", () => {
    expect(formatTime(new Date("2027-04-06T08:30:00Z"), "ro", "UTC")).toBe("08:30");
  });

  it("resolves the zone of the institution record, else the default", () => {
    expect(resolveTimeZone(undefined)).toBe("Europe/Bucharest");
    expect(resolveTimeZone(null)).toBe(INSTITUTION_TIME_ZONE);
    expect(resolveTimeZone("Europe/Bucharest")).toBe("Europe/Bucharest");
    expect(resolveTimeZone("Europe/Paris")).toBe("Europe/Paris");
  });
});
