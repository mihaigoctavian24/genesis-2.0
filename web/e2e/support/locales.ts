import { readFileSync } from "node:fs";
import { join } from "node:path";

/** Every key e2e spec runs once per interface language (TC-83). */
export const LOCALES = ["ro", "en"] as const;
export type Locale = (typeof LOCALES)[number];

/** Declares the tests of a spec once for each language: `forEachLocale((locale) => test(`[${locale}] ...`, ...))`. */
export function forEachLocale(declare: (locale: Locale) => void): void {
  for (const locale of LOCALES) {
    declare(locale);
  }
}

/**
 * A message of the catalogue as the screen shows it: `message("ro", "Auth.signIn")` reads
 * `messages/ro/Auth.json`. Expected texts come from here, never from literals in a spec, so a wording change is not
 * a test change.
 */
export function message(locale: Locale, key: string): string {
  const [namespace, ...path] = key.split(".");
  const file = join(process.cwd(), "messages", locale, `${namespace}.json`);
  let node: unknown = JSON.parse(readFileSync(file, "utf8"));
  for (const part of path) {
    node = (node as Record<string, unknown> | undefined)?.[part];
  }
  if (typeof node !== "string") {
    throw new Error(`no message ${key} in ${file}`);
  }
  return node;
}
