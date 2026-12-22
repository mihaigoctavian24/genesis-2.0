import { defineRouting } from "next-intl/routing";
import { defaultLocale, locales } from "./locales";

export const routing = defineRouting({
  locales,
  defaultLocale,
  localePrefix: "always",
  // The locale cookie follows the other cookies of the app: SameSite=Lax, the whole site, Secure on HTTPS (D-23).
  localeCookie: { sameSite: "lax", path: "/", secure: process.env.NODE_ENV === "production" },
});

export type { Locale } from "./locales";
