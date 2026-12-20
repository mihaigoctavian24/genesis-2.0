/** The interface languages (ADR-0009). Plain data, so the service worker can use it without next-intl. */
export const locales = ["ro", "en"] as const;

export const defaultLocale = "ro";

export type Locale = (typeof locales)[number];
