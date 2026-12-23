import { hasLocale } from "next-intl";
import { setRequestLocale } from "next-intl/server";
import { notFound } from "next/navigation";
import type { ReactNode } from "react";
import { RoleShell } from "@/components/shell/RoleShell";
import { routing } from "@/i18n/routing";

/**
 * The shell of a faculty secretariat, for the faculty named by the address (its short code). The shell stays
 * mounted across the screens of the faculty. A code the person has no role on and a code that does not exist both
 * give the "no permissions" state in the shell of their own role, so the address cannot be used to find out which
 * faculties exist.
 */
export default async function FacultyLayout({
  children,
  params,
}: {
  children: ReactNode;
  params: Promise<{ locale: string; facultate: string }>;
}) {
  const { locale, facultate } = await params;
  if (!hasLocale(routing.locales, locale)) {
    notFound();
  }
  setRequestLocale(locale);
  return (
    <RoleShell
      locale={locale}
      area={{ kind: "faculty_secretariat", code: decodeURIComponent(facultate) }}
    >
      {children}
    </RoleShell>
  );
}
