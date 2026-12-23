// @vitest-environment jsdom
import { createElement } from "react";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { click, render } from "@/test/render";
import { Dashboard as Screen } from "./Dashboard";
import { RoomsCard } from "./RoomsCard";
import { defaultSelection, entriesOf, notStarted, type Dashboard } from "./model";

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

const step = (status: string, done: number) => ({
  key: "programs",
  status,
  done,
  total: 6,
  issues: 0,
});
const faculty = (code: string, status: string, timetable = "none") => ({
  facultyId: `f-${code}`,
  shortCode: code,
  checklistStatus: status,
  steps: [step(status === "done" ? "done" : "missing", status === "done" ? 6 : 0)],
  timetableStatus: timetable,
});

const dashboard = (overrides: Partial<Dashboard> = {}): Dashboard => ({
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
    faculty("IM", "done", "published"),
    faculty("DR", "incomplete"),
    faculty("ECO", "missing"),
  ],
  rooms: { activeRooms: 3, sgBookingsThisWeek: 2 },
  forceMajeure: [],
  escalations: [],
  generations: [],
  unresolvedCouplings: null,
  ...overrides,
});

const names = [
  { id: "f-IM", shortCode: "IM", name: "Informatică Managerială", color: "#A994C8" },
  { id: "f-DR", shortCode: "DR", name: "Drept", color: "#82BDAF" },
  { id: "f-ECO", shortCode: "ECO", name: "Economie", color: "#B3A893" },
];
const seed = (data: Dashboard): [readonly unknown[], unknown][] => [
  [["dashboard", "current"], data],
  [["faculties"], names],
  [["me"], { displayName: "Elena Vasilescu" }],
];

describe("the model of the command centre", () => {
  it("gives the faculties of the building their window and the others the free ones", () => {
    const entries = entriesOf(dashboard(), names as never);
    expect(entries.map((entry) => [entry.code, entry.slot])).toEqual([
      ["IM", 0],
      ["DR", 1],
      ["ECO", 2],
    ]);
    expect(entries[0]).toMatchObject({
      published: true,
      stage: "done",
      name: "Informatică Managerială",
    });
    expect(defaultSelection(entries)).toBe("f-ECO");
  });

  it("knows a semester that has not started", () => {
    expect(notStarted(dashboard())).toBe(false);
    expect(
      notStarted(dashboard({ semester: { ...dashboard().semester, currentWeek: null } })),
    ).toBe(true);
  });
});

describe("E1 from the aggregate", () => {
  it("shows a window and a pin per faculty, the published count, and the empty states of the stubs", async () => {
    const { container, unmount } = await render(createElement(Screen), { seed: seed(dashboard()) });
    expect(container.querySelectorAll("[data-testid=hero] [data-window]")).toHaveLength(3);
    expect(
      container.querySelector("[data-testid=hero] [data-window=IM]")?.getAttribute("data-lit"),
    ).toBe("true");
    expect(
      container.querySelector("[data-testid=hero] [data-window=DR]")?.getAttribute("data-lit"),
    ).toBe("false");
    expect(container.querySelector("[data-testid=hero]")?.textContent).toContain("/ 3");
    expect(container.textContent).toContain("Nicio escaladare.");
    expect(container.textContent).toContain("Nicio cerere.");
    expect(container.textContent).toContain("coada e goală");
    unmount();
  });

  it("opens the card of a faculty from its window and closes it", async () => {
    const { container, unmount } = await render(createElement(Screen), { seed: seed(dashboard()) });
    expect(container.querySelector("[data-testid=faculty-note]")).toBeNull();
    await click(container.querySelector("[data-testid=hero] [data-window=ECO]") as Element);
    const note = container.querySelector("[data-testid=faculty-note]");
    expect(note?.textContent).toContain("Datele nu sunt încă încărcate");
    expect(note?.textContent).toContain("Secretariatul ECO le importă");
    await click(note?.querySelector("button") as Element);
    expect(container.querySelector("[data-testid=faculty-note]")).toBeNull();
    unmount();
  });

  it("does not invent anything for a semester that has not started", async () => {
    const idle = dashboard({
      semester: { ...dashboard().semester, currentWeek: null, status: "setup" },
    });
    const { container, unmount } = await render(createElement(Screen), { seed: seed(idle) });
    expect(container.textContent).toContain("Semestrul nu a început încă.");
    expect(container.textContent).toContain("Sălile nu au ocupare înainte de semestru.");
    unmount();
  });

  it("shows the room count, the bookings and the way to the rooms screen", async () => {
    const { container, unmount } = await render(createElement(Screen), { seed: seed(dashboard()) });
    const rooms = container.querySelector("section[aria-label='Săli acum']");
    expect(rooms?.textContent).toContain("3 de săli");
    expect(rooms?.textContent).toContain("2 rezervări SG");
    expect(rooms?.querySelector("a")?.getAttribute("href")).toBe("/ro/sg/sali");
    unmount();
  });
});

describe("the rooms card when a refresh failed (N2)", () => {
  it("replaces the grid with the error and retries", async () => {
    const onRetry = vi.fn();
    const { container, unmount } = await render(
      createElement(RoomsCard, {
        rooms: { activeRooms: 3, sgBookingsThisWeek: 0 },
        idle: false,
        failed: true,
        offline: false,
        onRetry,
      }),
    );
    expect(container.querySelector("[role=alert]")?.textContent).toContain(
      "Nu am putut încărca sălile. Reîncearcă.",
    );
    expect(container.textContent).toContain("neactualizate");
    await click(container.querySelector("[role=alert] button") as Element);
    expect(onRetry).toHaveBeenCalledTimes(1);
    unmount();
  });
});
