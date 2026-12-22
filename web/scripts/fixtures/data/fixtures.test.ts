import { describe, expect, it } from "vitest";
import { routes as base, FACULTIES } from "./base";
import { routes as checklist } from "./checklist";
import { routes as dashboard } from "./dashboard";
import { FIXTURE_CURRENT_SEMESTER_ID, routes as reference } from "./reference";

/** Typed answers of the data files, and the ids the files repeat (they cannot import each other). */
describe("fixture data", () => {
  it("answers the dashboard of the current semester with the faculties of base.ts", () => {
    const body = dashboard[0]?.body as {
      semester: { id: string };
      faculties: { facultyId: string; shortCode: string }[];
    };
    expect(body.semester.id).toBe(FIXTURE_CURRENT_SEMESTER_ID);
    expect(body.faculties.map((f) => f.facultyId)).toEqual(FACULTIES.map((f) => f.id));
    expect(body.faculties.map((f) => f.shortCode)).toEqual(FACULTIES.map((f) => f.shortCode));
  });

  it("answers a checklist for the faculty in the path", () => {
    const route = checklist[0];
    const body = (route?.body as (context: unknown) => { facultyId: string; semesterId: string })({
      params: { id: FACULTIES[1]?.id },
    });
    expect(body.facultyId).toBe(FACULTIES[1]?.id);
    expect(body.semesterId).toBe(FIXTURE_CURRENT_SEMESTER_ID);
  });

  it("lists the reference resources of every screen", () => {
    expect(reference.map((route) => route.path)).toEqual(
      expect.arrayContaining([
        "/api/v1/buildings",
        "/api/v1/rooms",
        "/api/v1/room-features",
        "/api/v1/academic-years",
        "/api/v1/semesters",
        "/api/v1/time-grids",
      ]),
    );
    expect(base.map((route) => route.path)).toContain("/api/v1/faculties");
  });
});
