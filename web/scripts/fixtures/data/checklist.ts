import type { components } from "../../../src/lib/api/schema";
import type { FixtureContext, FixtureRoute } from "../types";

// A faculty's onboarding checklist: the faculty in the path, the steps in the state its dashboard row shows.

// The ids repeat base.ts and reference.ts (see dashboard.ts); fixtures.test.ts keeps the copies in step.
const FACULTY_IDS = [
  "22222222-2222-4222-8222-000000000001",
  "22222222-2222-4222-8222-000000000002",
  "22222222-2222-4222-8222-000000000003",
] as const;
const FIXTURE_CURRENT_SEMESTER_ID = "11111111-1111-4111-8111-111111111111";

type Checklist = components["schemas"]["OnboardingChecklistDto"];

const STEP_KEYS = ["programs", "groups", "plans", "teachers", "availability", "rules"] as const;
const DONE: Record<string, number> = {
  [FACULTY_IDS[0]]: 6,
  [FACULTY_IDS[1]]: 3,
  [FACULTY_IDS[2]]: 0,
};

export const routes: FixtureRoute[] = [
  {
    method: "GET",
    path: "/api/v1/faculties/{id}/checklist",
    body: ({ params }: FixtureContext): Checklist => {
      const facultyId = params.id ?? FACULTY_IDS[0];
      const done = DONE[facultyId] ?? 0;
      return {
        facultyId,
        semesterId: FIXTURE_CURRENT_SEMESTER_ID,
        steps: STEP_KEYS.map((key) => ({
          key,
          status: done === 0 ? "missing" : done === 6 ? "done" : "incomplete",
          done,
          total: 6,
          issues: 0,
        })),
      };
    },
  },
];
