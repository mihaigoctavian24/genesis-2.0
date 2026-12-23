import { readdir } from "node:fs/promises";
import path from "node:path";
import type { AbstractIntlMessages } from "next-intl";

/*
 * Server only (it reads the file system and is never imported from a client component).
 *
 * Catalogues live in `messages/<locale>/<Namespace>.json`, one file per namespace, so screens that ship together
 * never edit the same file. The names come from the directory; each file is imported (not parsed here) so the
 * next-intl catalogue loader still precompiles it.
 */

const cache = new Map<string, Promise<AbstractIntlMessages>>();

async function namespacesOf(locale: string): Promise<string[]> {
  const files = await readdir(path.join(process.cwd(), "messages", locale));
  return files
    .filter((file) => file.endsWith(".json"))
    .map((file) => file.slice(0, -".json".length))
    .sort();
}

async function load(locale: string): Promise<AbstractIntlMessages> {
  const names = await namespacesOf(locale);
  const entries = await Promise.all(
    names.map(async (name) => {
      const loaded = (await import(`../../messages/${locale}/${name}.json`)) as {
        default: AbstractIntlMessages;
      };
      return [name, loaded.default] as const;
    }),
  );
  return Object.fromEntries(entries);
}

/** All namespaces of a locale, as `{ [Namespace]: messages }`; read once per process. */
export function loadMessages(locale: string): Promise<AbstractIntlMessages> {
  let pending = cache.get(locale);
  if (pending === undefined) {
    pending = load(locale);
    cache.set(locale, pending);
  }
  return pending;
}

/** The namespaces a route needs, so the client provider does not carry the whole catalogue (T-06-20). */
export function pickNamespaces(
  messages: AbstractIntlMessages,
  names: readonly string[],
): AbstractIntlMessages {
  const wanted = new Set(names);
  return Object.fromEntries(Object.entries(messages).filter(([name]) => wanted.has(name)));
}
