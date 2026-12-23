import { hasLocale } from "next-intl";
import { setRequestLocale } from "next-intl/server";
import { notFound } from "next/navigation";
import type { ReactNode } from "react";
import { RoleShell } from "@/components/shell/RoleShell";
import { routing } from "@/i18n/routing";

/**
 * The shell of the administrator: only the rail (every zone of the role sits in it, so there is no project panel)
 * and the common header, with the account portrait in it. Same guard as the other areas (`RoleShell`).
 */
export default async function AdminLayout({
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
    <RoleShell locale={locale} area={{ kind: "admin" }}>
      {children}
    </RoleShell>
  );
}
