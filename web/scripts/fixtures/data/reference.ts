import type { components } from "../../../src/lib/api/schema";
import type { FixtureRoute } from "../types";

// Reference data shared by the screens: buildings, rooms, features, academic years, semesters and time grids. It is
// fictional and consistent with base.ts (the faculties and the institution live there).

type Building = components["schemas"]["BuildingDto"];
type Room = components["schemas"]["RoomDto"];
type RoomFeature = components["schemas"]["RoomFeatureDto"];
type AcademicYear = components["schemas"]["AcademicYearDto"];
type Semester = components["schemas"]["SemesterDto"];
type TimeGrid = components["schemas"]["TimeGridDto"];

/** The semester in progress; the smoke paths and the dashboard use this id for `current`. */
export const FIXTURE_CURRENT_SEMESTER_ID = "11111111-1111-4111-8111-111111111111";
export const FIXTURE_ACADEMIC_YEAR_ID = "55555555-5555-4555-8555-000000000001";

const BUILDINGS: Building[] = [
  {
    id: "66666666-6666-4666-8666-000000000001",
    code: "A",
    name: "Corpul A",
    address: null,
    geo: null,
    isActive: true,
  },
  {
    id: "66666666-6666-4666-8666-000000000002",
    code: "B",
    name: "Corpul B",
    address: null,
    geo: null,
    isActive: true,
  },
];

function room(
  id: number,
  building: Building,
  number: string,
  capacity: number,
  type: string,
): Room {
  return {
    id: `77777777-7777-4777-8777-${String(id).padStart(12, "0")}`,
    buildingId: building.id,
    buildingCode: building.code,
    number,
    name: null,
    floor: Number(number.slice(0, 1)),
    capacity,
    roomType: type,
    features: {},
    priorityFacultyId: null,
    bookingPolicy: "open",
    isActive: true,
    eventsOnly: false,
    partRoomIds: [],
    wholeRoomIds: [],
  };
}

const ROOMS: Room[] = [
  room(1, BUILDINGS[0]!, "101", 40, "classroom"),
  room(2, BUILDINGS[0]!, "102", 60, "lecture"),
  room(3, BUILDINGS[1]!, "201", 24, "lab"),
];

const FEATURES: RoomFeature[] = [
  {
    key: "projector",
    labelRo: "Videoproiector",
    labelEn: "Projector",
    valueType: "boolean",
    options: null,
    isFilterable: true,
    sortOrder: 1,
  },
];

const YEARS: AcademicYear[] = [
  {
    id: FIXTURE_ACADEMIC_YEAR_ID,
    label: "2026-2027",
    startDate: "2026-10-01",
    endDate: "2027-09-30",
  },
];

const SEMESTERS: Semester[] = [
  {
    id: FIXTURE_CURRENT_SEMESTER_ID,
    academicYearId: FIXTURE_ACADEMIC_YEAR_ID,
    number: 1,
    startDate: "2026-10-05",
    endDate: "2027-01-24",
    status: "active",
    weekCount: 14,
  },
];

const GRIDS: TimeGrid[] = [
  {
    id: "88888888-8888-4888-8888-000000000001",
    name: "Grila standard",
    tickMinutes: 15,
    dayWindow: {},
    startTimes: ["08:00", "10:00", "12:00", "14:00", "16:00", "18:00"],
    sessionMinutes: 100,
  },
];

export const routes: FixtureRoute[] = [
  { method: "GET", path: "/api/v1/buildings", body: BUILDINGS },
  {
    method: "GET",
    path: "/api/v1/rooms",
    body: { items: ROOMS, nextCursor: null, hasMore: false },
  },
  { method: "GET", path: "/api/v1/room-features", body: FEATURES },
  { method: "GET", path: "/api/v1/academic-years", body: YEARS },
  { method: "GET", path: "/api/v1/semesters", body: SEMESTERS },
  { method: "GET", path: "/api/v1/time-grids", body: GRIDS },
];
