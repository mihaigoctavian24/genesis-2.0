import { defaultLocale, locales, type Locale } from "@/i18n/locales";

/** The locale named by the first path segment, or the default one. */
export function localeOfPath(pathname: string): Locale {
  const segment = pathname.split("/")[1];
  return locales.find((locale) => locale === segment) ?? defaultLocale;
}

/** Paths reachable without a session: the sign-in page and the offline page of each locale. */
export function isPublicPath(pathname: string): boolean {
  return locales.some(
    (locale) =>
      pathname === `/${locale}/login` ||
      pathname.startsWith(`/${locale}/login/`) ||
      pathname === `/${locale}/~offline`,
  );
}

/** The path to open after signing in: a path of this site only, never another origin or a protocol-relative URL. */
export function safeNext(next: string | undefined, locale: string): string {
  const fallback = `/${locale}`;
  if (!next || !next.startsWith("/") || next.startsWith("//") || next.includes("\\")) {
    return fallback;
  }
  return next;
}
