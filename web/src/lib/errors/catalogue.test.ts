import { readFileSync } from "node:fs";
import { createTranslator } from "next-intl";
import { describe, expect, it } from "vitest";
import type { GenesisProblem } from "@/lib/api/client";
import { catalogue } from "@/test/catalogue";
import { problemKey, problemMessage, uncoveredCodes, type Translator } from "./catalogue";

const errorCodes = readFileSync(
  "../src/Genesis.Api/Infrastructure/ProblemDetails/ErrorCodes.cs",
  "utf8",
);
const codes = [...errorCodes.matchAll(/const string \w+ = "([^"]+)"/g)].flatMap((m) =>
  m[1] === undefined ? [] : [m[1]],
);

function translator(locale: "ro" | "en"): Translator {
  return createTranslator({
    locale,
    messages: catalogue(locale) as never,
  }) as unknown as Translator;
}

function problem(overrides: Partial<GenesisProblem> & { code: string }): GenesisProblem {
  return { traceId: "trace-1", ...overrides };
}

describe("error catalogue", () => {
  it("reads the codes of ErrorCodes.cs", () => {
    expect(codes.length).toBeGreaterThan(100);
    expect(new Set(codes.map(problemKey)).size).toBe(new Set(codes).size);
  });

  it.each(["ro", "en"] as const)("has a message and an action for every code in %s", (locale) => {
    const errors = catalogue(locale).Errors as Record<string, unknown>;
    expect(uncoveredCodes(codes, errors)).toEqual([]);
  });

  it("reports exactly the code that has no message", () => {
    const errors = catalogue("ro").Errors as Record<string, unknown>;
    expect(uncoveredCodes([...codes, "demo.invented.code"], errors)).toEqual([
      "demo.invented.code",
    ]);
  });

  it("formats every message of every code in both languages", () => {
    for (const locale of ["ro", "en"] as const) {
      const t = translator(locale);
      for (const code of codes) {
        const shown = problemMessage(problem({ code }), t);
        expect(shown.message, `${locale}:${code}`).not.toMatch(/Errors\.|\{|\}/);
        expect(shown.action, `${locale}:${code}`).not.toBeNull();
      }
    }
  });

  it("names the object and proposes the action", () => {
    const shown = problemMessage(
      problem({
        code: "bookings.booking.slot_taken",
        params: { room: "A101", interval: "Ma 10:00–12:00" },
      }),
      translator("ro"),
    );
    expect(shown.message).toContain("A101");
    expect(shown.message).toContain("Ma 10:00–12:00");
    expect(shown.action).toBe("Arată sălile libere");
  });

  it("reads in English too", () => {
    const shown = problemMessage(
      problem({
        code: "bookings.booking.slot_taken",
        params: { room: "A101", interval: "Tue 10:00" },
      }),
      translator("en"),
    );
    expect(shown.message).toBe("Room A101 is taken in Tue 10:00.");
    expect(shown.action).toBe("Show free rooms");
  });

  it("still reads when the server sent no named values", () => {
    const shown = problemMessage(
      problem({ code: "bookings.booking.slot_taken" }),
      translator("ro"),
    );
    expect(shown.message).toBe("Sala cerută e ocupată în intervalul cerut.");
  });

  it("answers an unknown code with the generic message and the trace id", () => {
    const shown = problemMessage(
      problem({ code: "x.never.heard", traceId: "abc-123" }),
      translator("ro"),
    );
    expect(shown.message).toContain("abc-123");
    expect(shown.action).toBe("Încearcă din nou");
  });

  it("never shows the server's own title or detail", () => {
    const shown = problemMessage(
      problem({ code: "resource.not_found", title: "Not Found", detail: "Room 7 missing" }),
      translator("en"),
    );
    expect(shown.message).not.toContain("Room 7 missing");
    expect(shown.message).not.toContain("Not Found");
  });

  it("maps 412 to the stale-data message", () => {
    const shown = problemMessage(
      problem({ code: "concurrency.precondition_failed", status: 412 }),
      translator("ro"),
    );
    expect(shown.message).toBe(
      "Altcineva a modificat aceeași înregistrare. Reîncarcă pentru a vedea versiunea curentă.",
    );
    expect(shown.action).toBe("Reîncarcă și reia");
  });

  it("leaves the second factor to its dialog", () => {
    const shown = problemMessage(
      problem({ code: "auth.mfa_required", status: 403 }),
      translator("ro"),
    );
    expect(shown.handledByDialog).toBe(true);
  });

  it("marks the refused fields without echoing the server's text", () => {
    const shown = problemMessage(
      problem({ code: "validation.failed", errors: { name: ["Name is required."] } }),
      translator("ro"),
    );
    expect(shown.fieldErrors).toEqual({ name: "Valoarea nu este validă." });
  });
});
