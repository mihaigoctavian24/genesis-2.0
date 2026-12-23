import { describe, expect, it } from "vitest";
import { checklistQuery, dashboardQuery } from "./aggregates";
import {
  academicYearsQuery,
  buildingsQuery,
  facultiesQuery,
  roomFeaturesQuery,
  roomsQuery,
  semestersQuery,
  timeGridsQuery,
} from "./reference";
import { staleTime } from "./resources";

describe("reference queries", () => {
  it("have stable keys", () => {
    expect(facultiesQuery().queryKey).toEqual(["faculties"]);
    expect(buildingsQuery().queryKey).toEqual(["buildings"]);
    expect(roomsQuery({ active: true }).queryKey).toEqual(["rooms", { active: true }]);
    expect(roomFeaturesQuery().queryKey).toEqual(["room-features"]);
    expect(academicYearsQuery().queryKey).toEqual(["academic-years"]);
    expect(semestersQuery({ status: "active" }).queryKey).toEqual([
      "semesters",
      { status: "active" },
    ]);
    expect(timeGridsQuery().queryKey).toEqual(["time-grids"]);
  });

  it("take their freshness from the registry", () => {
    expect(facultiesQuery().staleTime).toBe(staleTime.reference);
    expect(buildingsQuery().staleTime).toBe(staleTime.reference);
    expect(roomsQuery().staleTime).toBe(staleTime.reference);
    expect(timeGridsQuery().staleTime).toBe(staleTime.reference);
    expect(academicYearsQuery().staleTime).toBe(staleTime.calendar);
    expect(semestersQuery().staleTime).toBe(staleTime.calendar);
  });
});

describe("aggregate queries", () => {
  it("default to the current semester", () => {
    expect(dashboardQuery().queryKey).toEqual(["dashboard", "current"]);
    expect(dashboardQuery().staleTime).toBe(staleTime.dashboard);
    expect(checklistQuery("f1").queryKey).toEqual(["checklist", "f1", "current"]);
    expect(checklistQuery("f1").staleTime).toBe(staleTime.checklist);
  });
});
