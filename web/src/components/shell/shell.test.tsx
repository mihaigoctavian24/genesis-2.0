// @vitest-environment jsdom
import { QueryClient } from "@tanstack/react-query";
import { act, createElement, type ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { components } from "@/lib/api/schema";
import { catalogue } from "@/test/catalogue";
import { click, render } from "@/test/render";
import { MoreSheet } from "./MoreSheet";
import { NotificationsPanel } from "./NotificationsPanel";
import { PhoneTabBar } from "./PhoneTabBar";
import { PanelBody } from "./ProjectPanel";
import { RailLink, SettingsLink } from "./RailLink";
import { ShellProvider } from "./ShellProvider";
import { panelZones, railZones, ZONES, zoneHref, isZoneActive } from "./zones";

let pathname = "/ro/sg";
const router = { replace: vi.fn(), refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() };
vi.mock("next/navigation", () => ({
  useRouter: () => router,
  usePathname: () => pathname,
}));
vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

type Dashboard = components["schemas"]["SemesterDashboardDto"];
type Me = components["schemas"]["MeDto"];

const FACULTY_IM = "22222222-2222-4222-8222-000000000001";
const FACULTY_DR = "22222222-2222-4222-8222-000000000002";

const me: Me = {
  id: "11111111-1111-4111-8111-000000000001",
  email: "sg@ura.example",
  displayName: "Ana Popescu",
  language: "ro",
  status: "active",
  roles: [{ role: "general_secretariat", facultyId: null, programId: null }],
  teacherId: null,
  studentGroups: [],
  state: "active",
  mfa: { required: true, aal: "aal2" },
  privacyNotice: { currentVersion: "1", seenVersion: "1" },
};

const dashboard: Dashboard = {
  semester: {
    id: "11111111-1111-4111-8111-111111111111",
    academicYearId: "55555555-5555-4555-8555-000000000001",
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
      facultyId: FACULTY_IM,
      shortCode: "IM",
      checklistStatus: "done",
      steps: [],
      timetableStatus: "none",
    },
    {
      facultyId: FACULTY_DR,
      shortCode: "DR",
      checklistStatus: "missing",
      steps: [],
      timetableStatus: "none",
    },
  ],
  rooms: { activeRooms: 73, sgBookingsThisWeek: 0 },
  forceMajeure: [],
  escalations: [],
  generations: [],
  unresolvedCouplings: null,
};

const seed: [readonly unknown[], unknown][] = [
  [["me"], me],
  [["dashboard", "current"], dashboard],
  [["faculties"], []],
  [
    ["academic-years"],
    [
      {
        id: dashboard.semester.academicYearId,
        label: "2026-2027",
        startDate: "2026-10-01",
        endDate: "2027-09-30",
      },
    ],
  ],
];

function inShell(child: ReactNode) {
  return <ShellProvider initialCollapsed={false}>{child}</ShellProvider>;
}

beforeEach(() => {
  pathname = "/ro/sg";
  document.body.replaceChildren();
  vi.restoreAllMocks();
});

describe("zones", () => {
  it("list only the screens of the phase, with no restrictions zone", () => {
    const ids = ZONES.general_secretariat.map((zone) => zone.id);
    expect(ids).toEqual(["dashboard", "academicYear", "semester", "rooms", "resources"]);
    for (const role of Object.values(ZONES)) {
      expect(role.map((zone) => zone.id)).not.toContain("restrictions");
    }
  });

  it("have a label in both languages and a path under the role's area", () => {
    for (const locale of ["ro", "en"] as const) {
      const zones = (catalogue(locale).Shell as { zones: Record<string, string> }).zones;
      for (const role of Object.values(ZONES)) {
        for (const zone of role) {
          expect(zones[zone.id], `${locale} zones.${zone.id}`).toBeTruthy();
        }
      }
    }
  });

  it("split the rail from the panel and light up by path", () => {
    expect(railZones("general_secretariat").map((zone) => zone.id)).toEqual([
      "dashboard",
      "resources",
    ]);
    expect(panelZones("general_secretariat").map((zone) => zone.id)).toEqual([
      "dashboard",
      "academicYear",
      "semester",
      "rooms",
    ]);
    const semester = ZONES.general_secretariat.find((zone) => zone.id === "semester");
    const home = ZONES.general_secretariat.find((zone) => zone.id === "dashboard");
    const context = { locale: "ro" };
    expect(isZoneActive(semester!, "/ro/sg/semestru/abc/calendar", context)).toBe(true);
    expect(isZoneActive(home!, "/ro/sg/semestru/abc", context)).toBe(false);
    expect(isZoneActive(home!, "/ro/sg", context)).toBe(true);
    expect(zoneHref(ZONES.faculty_secretariat[0]!, { locale: "ro", faculty: "IM" })).toBe(
      "/ro/f/IM",
    );
  });

  it("send the cog to the shared settings, never to B2·SG", () => {
    const sources = Object.entries(
      import.meta.glob("./*.{ts,tsx}", { query: "?raw", eager: true, import: "default" }),
    )
      .filter(([file]) => !file.includes(".test."))
      .map(([, source]) => source as string);
    expect(sources.some((source) => source.includes("sg/setari/utilizatori"))).toBe(false);
    expect(
      sources.some((source) => source.includes("⌘K") || source.includes("CommandDialog")),
    ).toBe(false);
  });
});

describe("the rail", () => {
  async function mountRail(zoneId: string) {
    const client = new QueryClient();
    const spy = vi.spyOn(client, "prefetchQuery").mockResolvedValue(undefined);
    const view = await render(
      inShell(createElement(RailLink, { role: "general_secretariat", zoneId, faculty: null })),
      { client },
    );
    const link = view.container.querySelector("a");
    if (!link) {
      throw new Error("no link");
    }
    return { spy, link, view };
  }

  it("warms the dashboard when the pointer enters the home zone (D-19)", async () => {
    const { spy, link, view } = await mountRail("dashboard");
    act(() => {
      link.dispatchEvent(new PointerEvent("pointerover", { bubbles: true }));
    });
    expect(spy).toHaveBeenCalledTimes(1);
    expect(spy.mock.calls[0]?.[0]?.queryKey).toEqual(["dashboard", "current"]);
    view.unmount();
  });

  it("warms the buildings of the resources zone on keyboard focus", async () => {
    const { spy, link, view } = await mountRail("resources");
    act(() => {
      link.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
    });
    expect(spy).toHaveBeenCalledTimes(1);
    expect(spy.mock.calls[0]?.[0]?.queryKey).toEqual(["buildings"]);
    view.unmount();
  });

  it("calls nothing for a zone that has no resource of its own", async () => {
    const { spy, link, view } = await mountRail("semester");
    act(() => {
      link.dispatchEvent(new PointerEvent("pointerover", { bubbles: true }));
      link.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
    });
    expect(spy).not.toHaveBeenCalled();
    view.unmount();
  });

  it("lights up the zone that owns the panel while a panel screen is open", async () => {
    pathname = "/ro/sg/semestru/current";
    const { link, view } = await mountRail("dashboard");
    expect(link.getAttribute("aria-current")).toBe("page");
    view.unmount();
  });

  it("links the cog to the shared settings and lights it up under /setari", async () => {
    const view = await render(inShell(createElement(SettingsLink)));
    const link = view.container.querySelector("a");
    expect(link?.getAttribute("href")).toBe("/ro/setari");
    expect(link?.getAttribute("aria-current")).toBeNull();
    view.unmount();
    pathname = "/ro/setari/notificari";
    const lit = await render(inShell(createElement(SettingsLink)));
    expect(lit.container.querySelector("a")?.getAttribute("aria-current")).toBe("page");
    lit.unmount();
  });
});

describe("the project panel", () => {
  it("shows the person, the year, the rooms count and a row per faculty from the dashboard", async () => {
    const view = await render(
      inShell(createElement(PanelBody, { role: "general_secretariat", faculty: null })),
      { seed },
    );
    const text = view.container.textContent ?? "";
    expect(text).toContain("Ana Popescu");
    expect(text).toContain("An universitar 2026–2027");
    expect(text).toContain("73");
    expect(text).toContain("IM");
    expect(text).toContain("DR");
    expect(text).toContain("Date complete");
    expect(text).toContain("Date lipsă");
    view.unmount();
  });

  it("shows the empty state of the frame without faculties", async () => {
    const empty = { ...dashboard, faculties: [] };
    const view = await render(
      inShell(createElement(PanelBody, { role: "general_secretariat", faculty: null })),
      {
        seed: [
          ...seed.filter(([key]) => key[0] !== "dashboard"),
          [["dashboard", "current"], empty],
        ],
      },
    );
    expect(view.container.textContent).toContain("Nu avem încă facultăți de afișat.");
    view.unmount();
  });
});

describe("the bell and the phone", () => {
  it("opens the notifications in their empty state, without a search lens", async () => {
    const onClose = vi.fn();
    const view = await render(createElement(NotificationsPanel, { open: true, onClose }), { seed });
    const dialog = document.querySelector("[role=dialog]");
    expect(dialog?.textContent).toContain("Nu ai notificări noi.");
    expect(dialog?.querySelector("a[href='/ro/setari/notificari']")).not.toBeNull();
    view.unmount();
  });

  it("has the tab bar of the role: home, its second zone, notifications, more", async () => {
    const view = await render(
      inShell(createElement(PhoneTabBar, { role: "general_secretariat", faculty: null })),
      { seed },
    );
    const names = [...view.container.querySelectorAll("nav a, nav button")].map((node) =>
      node.getAttribute("aria-label"),
    );
    expect(names).toEqual(["Acasă", "Semestru", "Notificări", "Mai multe"]);
    expect(view.container.querySelector("a[aria-current=page]")?.textContent).toBe("Acasă");
    view.unmount();
  });

  it("lists the zones of the drawer and sends settings and language to /setari", async () => {
    const view = await render(
      inShell(
        createElement(MoreSheet, {
          open: true,
          onClose: vi.fn(),
          role: "general_secretariat",
          faculty: null,
        }),
      ),
      { seed },
    );
    const dialog = document.querySelector("[role=dialog]");
    const hrefs = [...(dialog?.querySelectorAll("a") ?? [])].map((a) => a.getAttribute("href"));
    expect(hrefs).toEqual([
      "/ro/sg/an/current",
      "/ro/sg/sali",
      "/ro/sg/resurse",
      "/ro/setari",
      "/ro/setari",
    ]);
    expect(dialog?.textContent).toContain("Deconectare");
    expect(dialog?.textContent).not.toContain("Caută o sală");
    view.unmount();
  });

  it("closes the drawer on a tap of one of its links", async () => {
    const onClose = vi.fn();
    const view = await render(
      inShell(
        createElement(MoreSheet, {
          open: true,
          onClose,
          role: "general_secretariat",
          faculty: null,
        }),
      ),
      { seed },
    );
    const link = document.querySelector<HTMLAnchorElement>("[role=dialog] a[href='/ro/sg/sali']");
    await click(link!);
    expect(onClose).toHaveBeenCalled();
    view.unmount();
  });
});
