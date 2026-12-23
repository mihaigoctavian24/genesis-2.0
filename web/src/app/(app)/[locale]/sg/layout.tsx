import { hasLocale } from "next-intl";
import { setRequestLocale } from "next-intl/server";
import { notFound } from "next/navigation";
import type { ReactNode } from "react";
import { RoleShell } from "@/components/shell/RoleShell";
import { routing } from "@/i18n/routing";

/**
 * The shell of the general secretariat: rail, project panel and common header. It is the layout of the whole `sg`
 * segment, so a navigation between two screens of the segment keeps it mounted and re-renders only the page in the
 * main frame (the persistent shell). A person without the role sees the "no permissions" state in the shell of their
 * own role (`RoleShell`).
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
  return (
    <RoleShell locale={locale} area={{ kind: "general_secretariat" }}>
      {children}
    </RoleShell>
  );
}
