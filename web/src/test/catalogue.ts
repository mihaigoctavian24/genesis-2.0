/** The catalogue of a locale as `{ [Namespace]: messages }`, read from `messages/<locale>/*.json` (tests only). */
const files = import.meta.glob<Record<string, unknown>>("../../messages/*/*.json", {
  eager: true,
  import: "default",
});

export function catalogue(locale: string): Record<string, unknown> {
  const out: Record<string, unknown> = {};
  for (const [file, content] of Object.entries(files)) {
    const match = /messages\/([^/]+)\/([^/]+)\.json$/.exec(file);
    if (match?.[1] === locale && match[2] !== undefined) {
      out[match[2]] = content;
    }
  }
  return out;
}

/** The namespace files of a locale, by name. */
export function namespaces(locale: string): string[] {
  return Object.keys(catalogue(locale)).sort();
}
