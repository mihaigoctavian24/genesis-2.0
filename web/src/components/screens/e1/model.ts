import type { components } from "@/lib/api/schema";

/*
 * What the command centre derives from the aggregate: which window of the building each faculty is, and the state of
 * each (lit, dark, blocked). Pencil: hero `AxAJf` of E1 `ArX8B` (1000 x 440; the building 840.68 x 334.83 at 83, 73.75).
 */

export type Dashboard = components["schemas"]["SemesterDashboardDto"];
export type FacultyStage = components["schemas"]["FacultyStageDto"];
export type Faculty = components["schemas"]["FacultyDto"];

export type Stage = "done" | "incomplete" | "missing";

/** The building is drawn for ten faculties; these are its windows, left to right (Pencil `Fereastră XX`, `Pin XX`). */
export const WINDOW_SLOTS = [
  { code: "IM", x: 175.6, w: 33.3, pin: [163, 390] },
  { code: "DR", x: 229.2, w: 31.8, pin: [216, 360] },
  { code: "MM", x: 281.4, w: 31.8, pin: [268, 390] },
  { code: "FC", x: 334.3, w: 32.6, pin: [322, 360] },
  { code: "AI", x: 386.5, w: 31.8, pin: [373, 390] },
  { code: "PSE", x: 580.4, w: 32.6, pin: [568, 360] },
  { code: "SM", x: 633.3, w: 32.6, pin: [621, 390] },
  { code: "TMO", x: 685.4, w: 32.6, pin: [673, 360] },
  { code: "ARH", x: 737.6, w: 32.6, pin: [725, 390] },
  { code: "EFSK", x: 790.5, w: 31.8, pin: [777, 360] },
] as const;

export const WINDOW_Y = 246.8;
export const WINDOW_H = 102.9;
export const PALACE = { x: 83, y: 73.75, w: 840.68, h: 334.83 } as const;

export interface Entry {
  facultyId: string;
  code: string;
  name: string;
  /** `#RRGGBB` of the faculty, for the side bar of its card. */
  color: string | null;
  stage: Stage;
  published: boolean;
  done: number;
  total: number;
  /** The window of the building; `null` for a faculty beyond the ten the picture has. */
  slot: number | null;
  steps: FacultyStage["steps"];
}

export function toStage(status: string): Stage {
  return status === "done" || status === "incomplete" ? status : "missing";
}

/** Faculties with their window: a faculty whose code is drawn takes that window, the others the free ones in order. */
export function entriesOf(
  dashboard: Dashboard,
  faculties: readonly Faculty[] | undefined,
): Entry[] {
  const taken = new Set<number>();
  const slotOf = new Map<string, number>();
  for (const stage of dashboard.faculties) {
    const index = WINDOW_SLOTS.findIndex((slot) => slot.code === stage.shortCode);
    if (index >= 0) {
      taken.add(index);
      slotOf.set(stage.facultyId, index);
    }
  }
  let next = 0;
  for (const stage of dashboard.faculties) {
    if (slotOf.has(stage.facultyId)) {
      continue;
    }
    while (taken.has(next)) {
      next += 1;
    }
    if (next < WINDOW_SLOTS.length) {
      taken.add(next);
      slotOf.set(stage.facultyId, next);
    }
  }
  return dashboard.faculties.map((stage) => {
    const full = faculties?.find((candidate) => candidate.id === stage.facultyId);
    return {
      facultyId: stage.facultyId,
      code: stage.shortCode,
      name: full?.name ?? stage.shortCode,
      color: full?.color ?? null,
      stage: toStage(stage.checklistStatus),
      published: stage.timetableStatus === "published",
      done: stage.steps.filter((step) => step.status === "done").length,
      total: stage.steps.length,
      slot: slotOf.get(stage.facultyId) ?? null,
      steps: stage.steps,
    };
  });
}

/** The first faculty that needs attention (no data, then unfinished), else the first: the card the phone opens on. */
export function defaultSelection(entries: readonly Entry[]): string | null {
  const order: Stage[] = ["missing", "incomplete", "done"];
  for (const stage of order) {
    const found = entries.find((entry) => entry.stage === stage);
    if (found) {
      return found.facultyId;
    }
  }
  return null;
}

export function publishedCount(entries: readonly Entry[]): number {
  return entries.filter((entry) => entry.published).length;
}

/** The semester has not started: the aggregate carries no current week. */
export function notStarted(dashboard: Dashboard): boolean {
  return dashboard.semester.currentWeek === null || dashboard.semester.currentWeek === undefined;
}

/** The dot colour of a stage, as in the panel and the pins. */
export const STAGE_DOT: Record<Stage, string> = {
  done: "bg-c-ok",
  incomplete: "bg-c-warn",
  missing: "bg-c-err",
};

/** Window glass: the tint a dark window carries (the faculty's vivid colour, 0 -> 30 % over the dark glass). */
export const VIVID: Record<string, string> = {
  IM: "#9B7BFF",
  DR: "#2FC7B0",
  MM: "#FF8A4C",
  FC: "#FFC23D",
  AI: "#3FA2FF",
  PSE: "#FF6F9F",
  SM: "#62C76E",
  TMO: "#FF5E4D",
  ARH: "#7383FF",
  EFSK: "#E0A85C",
};
