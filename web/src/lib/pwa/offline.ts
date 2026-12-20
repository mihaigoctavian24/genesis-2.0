import { defaultLocale, locales, type Locale } from "@/i18n/locales";

/** The precached offline page of every locale. */
export const offlinePages: readonly string[] = locales.map((locale) => offlinePage(locale));

export function offlinePage(locale: Locale): string {
  return `/${locale}/~offline`;
}

/** The locale whose offline page answers a failed navigation to `url`; the default locale when the path has none. */
export function offlineLocaleOf(url: URL): Locale {
  const segment = url.pathname.split("/")[1];
  return locales.find((locale) => locale === segment) ?? defaultLocale;
}
