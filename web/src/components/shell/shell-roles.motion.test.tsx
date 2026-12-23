// @vitest-environment jsdom
import { readFileSync } from "node:fs";
import { createElement, createRef } from "react";
import { describe, it, vi } from "vitest";
import { expectMotion, expectReducedMotionRules } from "@/test/motion";
import { render } from "@/test/render";
import { AccountMenu } from "./AccountMenu";
import { AccountTrigger } from "./AccountMenuLazy";
import { NoPermission } from "./NoPermission";
import { RoleSwitcher } from "./RoleSwitcher";
import { ShellProvider } from "./ShellProvider";

vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace: vi.fn(), refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() }),
  usePathname: () => "/ro/sg",
}));
vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

const IM = "22222222-2222-4222-8222-000000000001";
const me = {
  id: "11111111-1111-4111-8111-000000000001",
  email: "sg@ura.example",
  displayName: "Ana Popescu",
  language: "ro",
  status: "active",
  roles: [
    { role: "general_secretariat", facultyId: null, programId: null },
    { role: "faculty_secretariat", facultyId: IM, programId: null },
  ],
  teacherId: null,
  studentGroups: [],
  state: "active",
  mfa: { required: true, aal: "aal2" },
  privacyNotice: { currentVersion: "1", seenVersion: "1" },
};
const seed: [readonly unknown[], unknown][] = [
  [["me"], me],
  [["faculties"], [{ id: IM, shortCode: "IM", name: "Informatică", nameEn: "Informatics" }]],
];

describe("the motion of the account menu and the role switcher (P11 · Mișcare)", () => {
  it("enters and leaves the menu, lifts the pill and presses every entry", async () => {
    const view = await render(
      <ShellProvider initialCollapsed={false}>
        {createElement(AccountMenu, {
          open: true,
          onClose: vi.fn(),
          anchorRef: createRef<HTMLElement>(),
          role: "general_secretariat",
          faculty: null,
          align: "start",
          triggerHeight: 52,
        })}
      </ShellProvider>,
      { seed },
    );
    const menu = document.querySelector("[role=dialog]");
    expectMotion(menu, ["enter", "exit", "lift", "press"]);
    const entries = menu?.querySelectorAll("[data-menu-item]") ?? [];
    for (const entry of entries) {
      expectMotion(entry, ["press"]);
    }
    view.unmount();
  });

  it("presses the rows of the role switcher", async () => {
    const view = await render(
      createElement(RoleSwitcher, {
        current: { role: "general_secretariat", faculty: null },
        onDone: vi.fn(),
      }),
      { seed },
    );
    expectMotion(view.container.querySelector("button"), ["press"]);
    view.unmount();
  });

  it("lifts and presses the trigger of the menu", async () => {
    const view = await render(
      <ShellProvider initialCollapsed={false}>
        <AccountTrigger
          role="admin"
          faculty={null}
          align="end"
          triggerHeight={42}
          className="t"
          iconOnly
        >
          x
        </AccountTrigger>
      </ShellProvider>,
      { seed },
    );
    expectMotion(view.container.querySelector("button"), ["lift", "press"]);
    view.unmount();
  });

  it("enters the no-permissions state and lifts, presses and nudges its button", async () => {
    const view = await render(
      createElement(NoPermission, { homeHref: "/ro", homeLabel: "Acasă ›" }),
    );
    expectMotion(view.container, ["enter", "lift", "press", "nudge"]);
    view.unmount();
  });

  it("has a calmer rule under reduced motion for the pop-up of the menu", () => {
    const css = readFileSync("src/app/globals.css", "utf8");
    expectReducedMotionRules(css, [
      "--motion-enter",
      "--motion-exit",
      ".pop-motion",
      "--motion-press",
    ]);
  });
});
