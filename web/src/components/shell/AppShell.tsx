import { getTranslations } from "next-intl/server";
import type { ReactNode } from "react";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { ProjectPanel } from "./ProjectPanel";
import { PhoneTabBar } from "./PhoneTabBar";
import { Rail } from "./Rail";
import { ScreenHeader } from "./ScreenHeader";
import { ShellOverlays } from "./ShellOverlays";
import { ShellProvider } from "./ShellProvider";
import { ZONES } from "./zones";

/**
 * The shell of every role, built from the zones of the role (`zones.ts`): on a desktop (≥ 1280 px) the rail, the
 * project panel and the main frame in three columns; on a tablet (768–1279 px) the rail and the main frame, with
 * the panel in a drawer; on a phone the screen itself with a floating tab bar. It is a Server Component rendered
 * by the layout of a route group, so it is never rebuilt by a navigation: only `children` (the screen, inside the
 * main frame) changes, and the rail, the panel and the common header keep their DOM nodes, their scroll and their
 * focus (the persistent shell).
 */
export async function AppShell({
  role,
  faculty,
  homeHref,
  initialCollapsed,
  children,
}: {
  role: ActiveRoleName;
  faculty: string | null;
  homeHref: string;
  initialCollapsed: boolean;
  children: ReactNode;
}) {
  const t = await getTranslations("Shell");
  const hasPanel = ZONES[role].some((zone) => zone.ownsPanel);
  return (
    <ShellProvider initialCollapsed={initialCollapsed || !hasPanel}>
      <div
        data-shell
        className="min-h-dvh bg-c-canvas pt-[env(safe-area-inset-top)] pb-[110px] md:flex md:h-dvh md:min-h-0 md:p-4"
      >
        <a
          href="#main-content"
          className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-full focus:bg-c-ink focus:px-4 focus:py-2 focus:text-13 focus:text-c-on-contrast"
        >
          {t("nav.skip")}
        </a>
        <Rail role={role} homeHref={homeHref} faculty={faculty} />
        {hasPanel ? <ProjectPanel role={role} faculty={faculty} /> : null}
        <main
          id="main-content"
          data-shell-region="main"
          className="relative min-w-0 flex-1 md:frame md:ml-3 md:flex md:flex-col md:gap-4 md:overflow-y-auto md:bg-c-surface md:p-6"
        >
          <ScreenHeader role={role} faculty={faculty} hasPanel={hasPanel} />
          {children}
        </main>
        <PhoneTabBar role={role} faculty={faculty} />
        <ShellOverlays role={role} faculty={faculty} />
      </div>
    </ShellProvider>
  );
}
