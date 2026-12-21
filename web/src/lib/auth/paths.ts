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

const BASE = "https://genesis.invalid";

/** ASCII control characters (the URL parser drops tab, LF and CR before parsing) and backslashes. */
const UNSAFE_CHARACTERS = /[\u0000-\u001F\u007F\\]/;

/**
 * The path to open after signing in: a path of this site only. The value is parsed with the same URL parser the
 * router uses and re-serialised, so whatever it returns cannot leave the origin (tab, newline, backslash and
 * dot-segment tricks that turn into a protocol-relative URL are refused), and it never points back to sign-in.
 */
export function safeNext(next: string | undefined, locale: string): string {
  const fallback = `/${locale}`;
  if (!next || !next.startsWith("/") || UNSAFE_CHARACTERS.test(next)) {
    return fallback;
  }
  let url: URL;
  try {
    url = new URL(next, BASE);
  } catch {
    return fallback;
  }
  if (url.origin !== BASE || url.pathname.startsWith("//") || isLoginPath(url.pathname)) {
    return fallback;
  }
  return `${url.pathname}${url.search}${url.hash}`;
}

/** The sign-in page of any locale (with or without a trailing segment). */
export function isLoginPath(pathname: string): boolean {
  return locales.some(
    (locale) => pathname === `/${locale}/login` || pathname.startsWith(`/${locale}/login/`),
  );
}
