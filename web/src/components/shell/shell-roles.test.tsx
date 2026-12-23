// @vitest-environment jsdom
import { createElement, createRef, type ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { components } from "@/lib/api/schema";
import { click, render } from "@/test/render";
import { AccountMenu } from "./AccountMenu";
import { AccountTrigger } from "./AccountMenuLazy";
import { MoreSheet } from "./MoreSheet";
import { NoPermission } from "./NoPermission";
import { RoleSwitcher } from "./RoleSwitcher";
import { ShellProvider } from "./ShellProvider";

const router = { replace: vi.fn(), refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() };
vi.mock("next/navigation", () => ({
  useRouter: () => router,
  usePathname: () => "/ro/sg",
}));
vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

type Me = components["schemas"]["MeDto"];

const IM = {
  id: "22222222-2222-4222-8222-000000000001",
  shortCode: "IM",
  name: "Facultatea de Informatică",
  nameEn: "Faculty of Informatics",
  color: "#2f6fed",
  homeBuildingId: null,
  isActive: true,
};
const grant = (role: string, facultyId: string | null = null) => ({
  role,
  facultyId,
  programId: null,
});
const person = (roles: Me["roles"], displayName = "Ana Popescu"): Me => ({
  id: "11111111-1111-4111-8111-000000000001",
  email: "sg@ura.example",
  displayName,
  language: "ro",
  status: "active",
  roles,
  teacherId: null,
  studentGroups: [],
  state: "active",
  mfa: { required: true, aal: "aal2" },
  privacyNotice: { currentVersion: "1", seenVersion: "1" },
});
const seedFor = (me: Me): [readonly unknown[], unknown][] => [
  [["me"], me],
  [["faculties"], [IM]],
];
const both = person([grant("general_secretariat"), grant("faculty_secretariat", IM.id)]);
const onlyFaculty = person([grant("faculty_secretariat", IM.id)], "Ioana Marin");

const inShell = (child: ReactNode) => (
  <ShellProvider initialCollapsed={false}>{child}</ShellProvider>
);

beforeEach(() => {
  document.body.replaceChildren();
  document.cookie = "active_role=; Max-Age=0; Path=/";
  vi.clearAllMocks();
});

describe("the role switcher", () => {
  it("shows both roles of a person who holds two, with the current one marked", async () => {
    const view = await render(
      createElement(RoleSwitcher, {
        current: { role: "general_secretariat", faculty: null },
        onDone: vi.fn(),
      }),
      { seed: seedFor(both) },
    );
    const rows = [...view.container.querySelectorAll("button")];
    expect(rows.map((row) => row.textContent)).toEqual([
      "Secretariat general",
      "Secretariat facultate · IM",
    ]);
    expect(rows[0]?.getAttribute("aria-current")).toBe("true");
    expect(rows[1]?.getAttribute("aria-current")).toBeNull();
    view.unmount();
  });

  it("writes the active_role cookie and opens the home of the chosen role", async () => {
    const onDone = vi.fn();
    const view = await render(
      createElement(RoleSwitcher, {
        current: { role: "general_secretariat", faculty: null },
        onDone,
      }),
      { seed: seedFor(both) },
    );
    await click(view.container.querySelectorAll("button")[1]!);
    expect(document.cookie).toContain("active_role=faculty_secretariat%3AIM");
    expect(onDone).toHaveBeenCalled();
    expect(router.push).toHaveBeenCalledWith("/ro/f/IM");
    view.unmount();
  });

  it("is not shown to a person with a single role", async () => {
    const view = await render(
      createElement(RoleSwitcher, {
        current: { role: "faculty_secretariat", faculty: "IM" },
        onDone: vi.fn(),
      }),
      { seed: seedFor(onlyFaculty) },
    );
    expect(view.container.querySelector("button")).toBeNull();
    view.unmount();
  });

  it("is part of the More drawer of the phone for a person with two roles, and not otherwise", async () => {
    const withTwo = await render(
      inShell(
        createElement(MoreSheet, {
          open: true,
          onClose: vi.fn(),
          role: "general_secretariat",
          faculty: null,
        }),
      ),
      { seed: seedFor(both) },
    );
    expect(document.querySelector("[role=dialog] [role=group]")?.textContent).toContain(
      "Secretariat facultate · IM",
    );
    withTwo.unmount();
    document.body.replaceChildren();
    const single = await render(
      inShell(
        createElement(MoreSheet, {
          open: true,
          onClose: vi.fn(),
          role: "faculty_secretariat",
          faculty: "IM",
        }),
      ),
      { seed: seedFor(onlyFaculty) },
    );
    expect(document.querySelector("[role=dialog] [role=group]")).toBeNull();
    expect(document.querySelector("[role=dialog]")?.textContent).toContain(
      "Secretariat facultate · IM",
    );
    single.unmount();
  });
});

describe("the account menu", () => {
  it("has exactly the entries of the frame U1XA1: e-mail, settings, language, sign out", async () => {
    const anchor = createRef<HTMLElement>();
    const view = await render(
      inShell(
        createElement(AccountMenu, {
          open: true,
          onClose: vi.fn(),
          anchorRef: anchor,
          role: "faculty_secretariat",
          faculty: "IM",
          align: "start",
          triggerHeight: 52,
        }),
      ),
      { seed: seedFor(onlyFaculty) },
    );
    const menu = document.querySelector("[role=dialog]");
    expect(menu?.textContent).toContain("Ioana Marin");
    expect(menu?.textContent).toContain("Secretariat facultate · IM");
    expect(menu?.textContent).toContain("sg@ura.example");
    const hrefs = [...(menu?.querySelectorAll("a") ?? [])].map((a) => a.getAttribute("href"));
    expect(hrefs).toEqual(["/ro/setari", "/ro/setari"]);
    expect(menu?.textContent).toContain("Deconectare");
    expect(menu?.querySelector("[role=group]")).toBeNull();
    view.unmount();
  });

  it("carries the role switcher for a person with several roles", async () => {
    const anchor = createRef<HTMLElement>();
    const view = await render(
      inShell(
        createElement(AccountMenu, {
          open: true,
          onClose: vi.fn(),
          anchorRef: anchor,
          role: "general_secretariat",
          faculty: null,
          align: "end",
          triggerHeight: 42,
        }),
      ),
      { seed: seedFor(both) },
    );
    expect(
      document.querySelector("[role=dialog] [role=group]")?.querySelectorAll("button"),
    ).toHaveLength(2);
    view.unmount();
  });

  it("opens from its trigger on a click, which loads the menu on intent", async () => {
    const view = await render(
      inShell(
        <AccountTrigger
          role="faculty_secretariat"
          faculty="IM"
          align="start"
          triggerHeight={52}
          className="trigger"
        >
          Ioana
        </AccountTrigger>,
      ),
      { seed: seedFor(onlyFaculty) },
    );
    const trigger = view.container.querySelector<HTMLButtonElement>("button.trigger")!;
    expect(trigger.getAttribute("aria-expanded")).toBe("false");
    expect(document.querySelector("[role=dialog]")).toBeNull();
    await click(trigger);
    expect(trigger.getAttribute("aria-expanded")).toBe("true");
    await vi.waitFor(() => expect(document.querySelector("[role=dialog]")).not.toBeNull());
    view.unmount();
  });
});

describe("the no-permissions state", () => {
  it("says so without naming a faculty and leads back home", async () => {
    const view = await render(
      createElement(NoPermission, { homeHref: "/ro/f/IM", homeLabel: "Înapoi la Atelier ›" }),
    );
    expect(view.container.querySelector("h1")?.textContent).toBe("Fără permisiuni");
    expect(view.container.querySelector("h2")?.textContent).toBe("Nu ai acces la această zonă.");
    const link = view.container.querySelector("a");
    expect(link?.getAttribute("href")).toBe("/ro/f/IM");
    expect(link?.textContent).toContain("Înapoi la Atelier ›");
    expect(view.container.querySelector("img")?.getAttribute("alt")).toBe("");
    view.unmount();
  });
});
