// @vitest-environment jsdom
import { readFileSync } from "node:fs";
import { createElement, type ReactNode } from "react";
import { describe, it, vi } from "vitest";
import { expectMotion, expectReducedMotionRules } from "@/test/motion";
import { render } from "@/test/render";
import { MoreSheet } from "./MoreSheet";
import { NotificationsPanel } from "./NotificationsPanel";
import { PanelSheet } from "./PanelSheet";
import { PhoneTabBar } from "./PhoneTabBar";
import { ProjectPanel } from "./ProjectPanel";
import { RailLink } from "./RailLink";
import { ShellProvider } from "./ShellProvider";

vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace: vi.fn(), refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() }),
  usePathname: () => "/ro/sg",
}));

const dashboard = {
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
const seed: [readonly unknown[], unknown][] = [
  [["dashboard", "current"], dashboard],
  [["faculties"], []],
  [["academic-years"], []],
];
const shell = (child: ReactNode) => <ShellProvider initialCollapsed={false}>{child}</ShellProvider>;

describe("the motion of the shell (P11 · Mișcare)", () => {
  it("lifts and presses the zones of the rail", async () => {
    const view = await render(
      shell(
        createElement(RailLink, {
          role: "general_secretariat",
          zoneId: "dashboard",
          faculty: null,
        }),
      ),
    );
    expectMotion(view.container.querySelector("a"), ["lift", "press"]);
    view.unmount();
  });

  it("enters the panel and staggers its faculties", async () => {
    const view = await render(
      shell(createElement(ProjectPanel, { role: "general_secretariat", faculty: null })),
      { seed },
    );
    expectMotion(view.container.querySelector("aside"), ["enter", "stagger", "lift", "press"]);
    view.unmount();
  });

  it("lifts the tabs of the phone bar", async () => {
    const view = await render(
      shell(createElement(PhoneTabBar, { role: "general_secretariat", faculty: null })),
    );
    expectMotion(view.container.querySelector("nav"), ["lift", "press"]);
    view.unmount();
  });

  it("slides the drawers in and out, and pops the panels", async () => {
    const onClose = vi.fn();
    const more = await render(
      shell(
        createElement(MoreSheet, {
          open: true,
          onClose,
          role: "general_secretariat",
          faculty: null,
        }),
      ),
      { seed },
    );
    expectMotion(document.querySelector("[role=dialog]"), ["sheet", "exit", "press"]);
    more.unmount();
    document.body.replaceChildren();

    const panel = await render(
      shell(
        createElement(PanelSheet, {
          open: true,
          onClose,
          role: "general_secretariat",
          faculty: null,
        }),
      ),
      { seed },
    );
    expectMotion(document.querySelector("[role=dialog]"), ["enter", "exit"]);
    panel.unmount();
    document.body.replaceChildren();

    const notifications = await render(createElement(NotificationsPanel, { open: true, onClose }), {
      seed,
    });
    expectMotion(document.querySelector("[role=dialog]"), ["enter", "exit", "lift", "press"]);
    notifications.unmount();
  });

  it("has a calmer rule under reduced motion for every token the shell moves with", () => {
    const css = readFileSync("src/app/globals.css", "utf8");
    expectReducedMotionRules(css, [
      "--motion-enter",
      "--motion-exit",
      "--motion-sheet",
      "--motion-stagger",
      "--motion-lift",
      "--motion-press",
      ".sheet-motion",
      ".pop-motion",
      ".skeleton",
    ]);
  });
});
