import type { components } from "../../../src/lib/api/schema";
import type { FixtureRoute } from "../types";

// Everything here is fictional: the addresses are on ura.example and stud.ura.example, the names invented.
// The user ids and addresses mirror TEST_USERS in ../session-cookie.mjs (a test keeps them in step).

type Me = components["schemas"]["MeDto"];
type Faculty = components["schemas"]["FacultyDto"];
type Institution = components["schemas"]["InstitutionDto"];

export const FACULTIES: Faculty[] = [
  {
    id: "22222222-2222-4222-8222-000000000001",
    shortCode: "IM",
    name: "Facultatea de Informatică Managerială",
    nameEn: "Faculty of Managerial Informatics",
    color: "#2f6fed",
    homeBuildingId: null,
    isActive: true,
  },
  {
    id: "22222222-2222-4222-8222-000000000002",
    shortCode: "DR",
    name: "Facultatea de Drept",
    nameEn: "Faculty of Law",
    color: "#c2410c",
    homeBuildingId: null,
    isActive: true,
  },
  {
    id: "22222222-2222-4222-8222-000000000003",
    shortCode: "ECO",
    name: "Facultatea de Economie",
    nameEn: "Faculty of Economics",
    color: "#0f766e",
    homeBuildingId: null,
    isActive: true,
  },
];

const IM = FACULTIES[0]!.id;

function me(
  id: string,
  email: string,
  displayName: string,
  roles: Me["roles"],
  overrides: Partial<Me> = {},
): Me {
  const privileged = roles.some(
    (grant) => grant.role === "admin" || grant.role === "general_secretariat",
  );
  return {
    id,
    email,
    displayName,
    language: "ro",
    status: "active",
    roles,
    teacherId: null,
    studentGroups: [],
    state: "active",
    mfa: { required: privileged, aal: "aal2" },
    privacyNotice: { currentVersion: "1", seenVersion: "1" },
    ...overrides,
  };
}

const grant = (role: string, facultyId: string | null = null) => ({
  role,
  facultyId,
  programId: null,
});

const SG = me("11111111-1111-4111-8111-000000000001", "sg@ura.example", "Ana Popescu", [
  grant("general_secretariat"),
  grant("faculty_secretariat", IM),
]);

export const INSTITUTION: Institution = {
  name: "Universitatea Exemplu",
  shortName: "UEX",
  logoUrl: null,
  allowedEmailDomains: ["ura.example", "stud.ura.example"],
  studentEmailDomains: ["stud.ura.example"],
  timeZone: "Europe/Bucharest",
};

export const routes: FixtureRoute[] = [
  // The generic answer is the default user (SG + SF on IM); the others are variants of the same route.
  { method: "GET", path: "/api/v1/me", body: SG },
  { method: "GET", path: "/api/v1/me", user: "sg", body: SG },
  {
    method: "GET",
    path: "/api/v1/me",
    user: "sf",
    body: me("11111111-1111-4111-8111-000000000002", "sf@ura.example", "Ioana Marin", [
      grant("faculty_secretariat", IM),
    ]),
  },
  {
    method: "GET",
    path: "/api/v1/me",
    user: "admin",
    body: me("11111111-1111-4111-8111-000000000003", "admin@ura.example", "Mihai Ionescu", [
      grant("admin"),
    ]),
  },
  {
    method: "GET",
    path: "/api/v1/me",
    user: "teacher",
    body: me(
      "11111111-1111-4111-8111-000000000004",
      "teacher@ura.example",
      "Dan Georgescu",
      [grant("teacher")],
      { teacherId: "33333333-3333-4333-8333-000000000001" },
    ),
  },
  {
    method: "GET",
    path: "/api/v1/me",
    user: "student",
    body: me(
      "11111111-1111-4111-8111-000000000005",
      "student@stud.ura.example",
      "Elena Radu",
      [grant("student")],
      { studentGroups: ["44444444-4444-4444-8444-000000000001"] },
    ),
  },
  {
    method: "GET",
    path: "/api/v1/me",
    user: "dean",
    body: me("11111111-1111-4111-8111-000000000006", "dean@ura.example", "Victor Stan", [
      grant("dean_office", IM),
    ]),
  },
  {
    method: "GET",
    path: "/api/v1/me",
    user: "norole",
    body: me("11111111-1111-4111-8111-000000000007", "norole@ura.example", "Carmen Dobre", []),
  },
  { method: "GET", path: "/api/v1/institution", public: true, body: INSTITUTION },
  { method: "GET", path: "/api/v1/faculties", body: FACULTIES },
];
