import { dehydrate, HydrationBoundary } from "@tanstack/react-query";
import { hasLocale, NextIntlClientProvider } from "next-intl";
import { getMessages, setRequestLocale } from "next-intl/server";
import { cookies } from "next/headers";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import type { ReactNode } from "react";
import { AppShell } from "@/components/shell/AppShell";
import { PANEL_COOKIE } from "@/components/shell/shell-state";
import { pickNamespaces } from "@/i18n/load-messages";
import { routing } from "@/i18n/routing";
import { createServerApi, serverQueryClient } from "@/lib/api/server";
import { dashboardQuery } from "@/lib/query/aggregates";
import { academicYearsQuery, facultiesQuery } from "@/lib/query/reference";
import { institutionQuery, meQuery } from "@/lib/query/resources";

/** The namespaces the client components of the shell and of the screens in it read. */
const CLIENT_NAMESPACES = ["Shell", "Common", "Errors", "Auth"];

/**
 * The shell of the general secretariat: rail, project panel and common header. It is the layout of the whole `sg`
 * segment, so a navigation between two screens of the segment keeps it mounted and re-renders only the page in the
 * main frame (the persistent shell). `/me` and `/faculties` are awaited (the shell needs them); the command-centre
 * aggregate, the years and the institution stream in behind, dehydrated while pending, so the panel fills in without a
 * request of its own. The check of the role and the "no permissions" state arrive with plan 06-09.
 */
export default async function SgLayout({
  children,
  params,
}: {
  children: ReactNode;
  params: Promise<{ locale: string }>;
}) {
  const { locale } = await params;
  if (!hasLocale(routing.locales, locale)) {
    notFound();
  }
  setRequestLocale(locale);
  // The shell shows this person's data: it renders per request, never at build time.
  await connection();

  const api = createServerApi();
  const queryClient = serverQueryClient();
  await Promise.all([
    queryClient.prefetchQuery(meQuery(api)),
    queryClient.prefetchQuery(facultiesQuery(api)),
  ]);
  void queryClient.prefetchQuery(dashboardQuery("current", api));
  void queryClient.prefetchQuery(academicYearsQuery(api));
  void queryClient.prefetchQuery(institutionQuery({ client: api }));

  const collapsed = (await cookies()).get(PANEL_COOKIE)?.value === "collapsed";
  const messages = pickNamespaces(await getMessages(), CLIENT_NAMESPACES);

  return (
    <NextIntlClientProvider messages={messages}>
      <HydrationBoundary state={dehydrate(queryClient)}>
        <AppShell
          role="general_secretariat"
          faculty={null}
          homeHref={`/${locale}/sg`}
          initialCollapsed={collapsed}
        >
          {children}
        </AppShell>
      </HydrationBoundary>
    </NextIntlClientProvider>
  );
}
