// @vitest-environment jsdom
import { readFileSync } from "node:fs";
import { createElement } from "react";
import { beforeAll, describe, it, vi } from "vitest";
import { expectMotion, expectReducedMotionRules } from "@/test/motion";
import { render } from "@/test/render";
import { Dashboard } from "./Dashboard";

vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace: vi.fn(), refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() }),
  usePathname: () => "/ro/sg",
}));

beforeAll(() => {
  (globalThis as { ResizeObserver?: unknown }).ResizeObserver = class {
    observe() {}
    unobserve() {}
    disconnect() {}
  };
});

const data = {
  semester: {
    id: "s",
    academicYearId: "y",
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
      facultyId: "f1",
      shortCode: "IM",
      checklistStatus: "done",
      steps: [],
      timetableStatus: "none",
    },
  ],
  rooms: { activeRooms: 3, sgBookingsThisWeek: 0 },
  forceMajeure: [],
  escalations: [],
  generations: [],
  unresolvedCouplings: null,
};

describe("the motion of E1 (P11 · Mișcare)", () => {
  it("enters the sections, lifts and presses the windows, pins and cards", async () => {
    const view = await render(createElement(Dashboard), {
      seed: [
        [["dashboard", "current"], data],
        [["faculties"], []],
        [["me"], { displayName: "Elena Vasilescu" }],
      ],
    });
    expectMotion(view.container.querySelector("[data-testid=hero]"), ["enter", "lift", "press"]);
    expectMotion(view.container.querySelector("section[aria-label='Săli acum']"), [
      "enter",
      "lift",
    ]);
    expectMotion(view.container.querySelector("section[aria-label='Escaladări']"), [
      "enter",
      "lift",
    ]);
    expectMotion(view.container.querySelector("[data-window]"), ["lift", "press"]);
    view.unmount();
  });

  it("keeps a reduced-motion rule for every animation it uses", () => {
    const css = readFileSync("src/app/globals.css", "utf8");
    expectReducedMotionRules(css, ["--motion-rise", "--motion-enter", "--motion-lift"]);
  });
});
