import type { Locale } from "@/i18n/locales";

const ADDRESS = /^[^\s@]+@[^\s@]+$/;

/**
 * True when the address belongs to one of the institution's domains. With no domain list (the institution record is
 * not loaded) nothing is refused here: the server decides.
 */
export function isAllowedAddress(email: string, domains: readonly string[]): boolean {
  if (!ADDRESS.test(email)) {
    return false;
  }
  if (domains.length === 0) {
    return true;
  }
  const domain = email.slice(email.lastIndexOf("@") + 1).toLowerCase();
  return domains.some((allowed) => allowed.toLowerCase() === domain);
}

/** "@ura.example sau @stud.ura.example" / "@ura.example or @stud.ura.example". */
export function formatDomains(domains: readonly string[], locale: Locale): string {
  return new Intl.ListFormat(locale, { style: "long", type: "disjunction" }).format(
    domains.map((domain) => `@${domain}`),
  );
}

export function placeholderAddress(domains: readonly string[]): string {
  return domains[0] ?? "ura.example";
}
