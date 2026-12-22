import hashes from "./csp-hashes.generated.json";

interface GeneratedHashes {
  buildId: string;
  routes: Record<string, string[]>;
}

const generated: GeneratedHashes = hashes;

/**
 * The `'sha256-…'` sources of the inline scripts of a prerendered page. The file is written by
 * `scripts/csp-hashes.mjs` between the two build passes; an unknown static path (a sign-in sub-path that 404s) gets
 * the list of the not-found page, which is what it renders.
 */
export function staticScriptHashes(pathname: string): readonly string[] {
  const key = pathname.length > 1 ? pathname.replace(/\/+$/, "") : pathname;
  return generated.routes[key] ?? generated.routes["_not-found"] ?? [];
}
