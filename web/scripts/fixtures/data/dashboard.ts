import type { components } from "../../../src/lib/api/schema";
import type { FixtureRoute } from "../types";

// The command-centre aggregate of the current semester: two faculties of base.ts at different stages and a third
// with nothing done. The shell's project panel reads the faculty rows from it.

type Dashboard = components["schemas"]["SemesterDashboardDto"];
// The ids repeat base.ts (the faculties) and reference.ts (the semester and the year): the data files are loaded by
// Node as separate modules, so they share no values; fixtures.test.ts keeps the copies in step.
const FACULTY_IDS = [
  "22222222-2222-4222-8222-000000000001",
  "22222222-2222-4222-8222-000000000002",
  "22222222-2222-4222-8222-000000000003",
] as const;
const FIXTURE_CURRENT_SEMESTER_ID = "11111111-1111-4111-8111-111111111111";
const FIXTURE_ACADEMIC_YEAR_ID = "55555555-5555-4555-8555-000000000001";

type Step = components["schemas"]["OnboardingStepDto"];

const STEP_KEYS = ["programs", "groups", "plans", "teachers", "availability", "rules"] as const;

function steps(done: number): Step[] {
  return STEP_KEYS.map((key) => ({
    key,
    status: done === 0 ? "missing" : done === 6 ? "done" : "incomplete",
    done,
    total: 6,
    issues: 0,
  }));
}

const DASHBOARD: Dashboard = {
  semester: {
    id: FIXTURE_CURRENT_SEMESTER_ID,
    academicYearId: FIXTURE_ACADEMIC_YEAR_ID,
    number: 1,
    startDate: "2026-10-05",
    endDate: "2027-01-24",
    status: "active",
    weekCount: 14,
    currentWeek: 7,
    currentPhase: 1,
  },
  faculties: [
    {
      facultyId: FACULTY_IDS[0],
      shortCode: "IM",
      checklistStatus: "done",
      steps: steps(6),
      timetableStatus: "none",
    },
    {
      facultyId: FACULTY_IDS[1],
      shortCode: "DR",
      checklistStatus: "incomplete",
      steps: steps(3),
      timetableStatus: "none",
    },
    {
      facultyId: FACULTY_IDS[2],
      shortCode: "ECO",
      checklistStatus: "missing",
      steps: steps(0),
      timetableStatus: "none",
    },
  ],
  rooms: { activeRooms: 3, sgBookingsThisWeek: 0 },
  forceMajeure: [],
  escalations: [],
  generations: [],
  unresolvedCouplings: null,
};

export const routes: FixtureRoute[] = [
  { method: "GET", path: "/api/v1/semesters/{id}/dashboard", body: DASHBOARD },
];
