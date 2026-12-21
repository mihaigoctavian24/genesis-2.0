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
