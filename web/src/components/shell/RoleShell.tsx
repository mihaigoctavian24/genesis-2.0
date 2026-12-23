import { dehydrate, HydrationBoundary, type QueryClient } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { getMessages, getTranslations } from "next-intl/server";
import { cookies } from "next/headers";
import { connection } from "next/server";
import type { ReactNode } from "react";
import { pickNamespaces } from "@/i18n/load-messages";
import { createServerApi, serverQueryClient } from "@/lib/api/server";
import { checklistQuery, dashboardQuery } from "@/lib/query/aggregates";
import { academicYearsQuery, facultiesQuery } from "@/lib/query/reference";
import { institutionQuery } from "@/lib/query/resources";
import {
  grantForArea,
  homePathFor,
  type ActiveRole,
  type ActiveRoleName,
  type Area,
} from "@/lib/roles/active-role";
import { loadActiveRole } from "@/lib/roles/server";
import { AppShell } from "./AppShell";
import { NoPermission } from "./NoPermission";
import { PANEL_COOKIE } from "./shell-state";
import { ZONES } from "./zones";

/** The namespaces the client components of the shell and of the screens in it read. */
const CLIENT_NAMESPACES = ["Shell", "Common", "Errors", "Auth", "E1", "States"];

/**
 * The persistent shell of one area, for the layout of its route group (`sg`, `f/[facultate]`, `admin`). It loads
 * who is signed in and decides, for presentation only (the API authorises every request, TH-44), whether they hold
 * the role the area belongs to:
 *
 * - they do: the shell of that role, with the screens as `children`;
 * - they do not (another role, another faculty, or a faculty that does not exist): the shell of their own active
 *   role with the "no permissions" state in its main frame, status 200, no redirect, the same for every case;
 * - they hold no role at all: a bare frame with the same state, leading to the account page.
 *
 * `/me` and `/faculties` are awaited (the shell needs them); what the panel and the screens read is started and
 * dehydrated while pending, so nothing is asked again after hydration. When `/me` cannot be read the area's shell is
 * shown anyway and its screens report the failure themselves.
 */
export async function RoleShell({
  locale,
  area,
  children,
}: {
  locale: string;
  area: Area;
  children: ReactNode;
}) {
  // The shell shows this person's data: it renders per request, never at build time.
  await connection();
  const api = createServerApi();
  const queryClient = serverQueryClient();
  const { active, me } = await loadActiveRole(queryClient, api);
  const faculties = queryClient.getQueryData(facultiesQuery(api).queryKey) ?? [];

  const grant = me === null ? fallbackGrant(area) : grantForArea(me, area, faculties);
  const shown: ActiveRole | null = grant ?? active;
  const allowed = grant !== null;
  if (allowed) {
    startPrefetch(queryClient, api, grant);
  }

  const t = await getTranslations({ locale, namespace: "Shell" });
  const collapsed = (await cookies()).get(PANEL_COOKIE)?.value === "collapsed";
  const messages = pickNamespaces(await getMessages(), CLIENT_NAMESPACES);

  let body: ReactNode = children;
  if (!allowed) {
    const home = shown ? homePathFor(shown, faculties, locale) : `/${locale}`;
    const zone = shown ? ZONES[shown.role][0] : undefined;
    body = (
      <NoPermission
        homeHref={home}
        homeLabel={
          zone
            ? t("noPermission.home", { zone: t(`zones.${zone.id}`) })
            : t("noPermission.homeAccount")
        }
      />
    );
  }

  return (
    <NextIntlClientProvider messages={messages}>
      <HydrationBoundary state={dehydrate(queryClient)}>
        {shown ? (
          <AppShell
            role={shown.role}
            faculty={shown.shortCode}
            homeHref={homePathFor(shown, faculties, locale)}
            initialCollapsed={collapsed}
          >
            {body}
          </AppShell>
        ) : (
          <div
            data-shell
            className="min-h-dvh bg-c-canvas pt-[env(safe-area-inset-top)] md:h-dvh md:min-h-0 md:p-4"
          >
            <main
              id="main-content"
              data-shell-region="main"
              className="relative flex min-h-dvh flex-col md:frame md:h-full md:min-h-0 md:bg-c-surface md:p-6"
            >
              {body}
            </main>
          </div>
        )}
      </HydrationBoundary>
    </NextIntlClientProvider>
  );
}

/** When `/me` cannot be read, the area's own role is assumed: the screens show what the API answers. */
function fallbackGrant(area: Area): ActiveRole {
  return {
    role: area.kind,
    facultyId: null,
    shortCode: area.kind === "faculty_secretariat" ? area.code : null,
  };
}

/** Starts what the shell of a role reads, without waiting: it streams in and is dehydrated while pending. */
function startPrefetch(
  queryClient: QueryClient,
  api: ReturnType<typeof createServerApi>,
  grant: ActiveRole,
) {
  void queryClient.prefetchQuery(institutionQuery({ client: api }));
  const role: ActiveRoleName = grant.role;
  if (role === "general_secretariat") {
    void queryClient.prefetchQuery(dashboardQuery("current", api));
    void queryClient.prefetchQuery(academicYearsQuery(api));
  } else if (role === "faculty_secretariat" && grant.facultyId) {
    void queryClient.prefetchQuery(checklistQuery(grant.facultyId, "current", api));
  }
}
