// Computes the CSP hashes of the inline scripts of the prerendered pages, from the build output (D-36).
// The prerendered pages carry no per-request nonce, so their policy lists `'sha256-…'` sources instead. The hashes
// are written to src/lib/security/csp-hashes.generated.json, which the proxy reads; `npm run build` builds twice, so
// the second build ships the proxy that knows the hashes of the first one. The build id is fixed (next.config.ts), so
// the HTML of both passes is the same, and `check-csp-hashes.mjs` proves it. Run after `next build`.
import { createHash } from "node:crypto";
import { existsSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = fileURLToPath(new URL("..", import.meta.url));
export const HASHES_FILE = join(root, "src", "lib", "security", "csp-hashes.generated.json");

const LOCALES = ["ro", "en"];
/** Prerendered pages by the path the proxy sees, with their HTML under `.next/server/app`. */
export const STATIC_PAGES = [
  ...LOCALES.flatMap((locale) => [
    { route: `/${locale}/login`, file: `${locale}/login.html`, required: true },
    { route: `/${locale}/~offline`, file: `${locale}/~offline.html`, required: true },
  ]),
  { route: "_not-found", file: "_not-found.html", required: true },
  { route: "_global-error", file: "_global-error.html", required: false },
];

const INLINE_SCRIPT = /<script(?![^>]*\ssrc=)[^>]*>([\s\S]*?)<\/script>/g;

/** The `'sha256-…'` source of each non-empty inline script of an HTML document, sorted and without repeats. */
export function inlineScriptHashes(html) {
  const hashes = new Set();
  for (const match of html.matchAll(INLINE_SCRIPT)) {
    const body = match[1] ?? "";
    if (body.length > 0) {
      hashes.add(`sha256-${createHash("sha256").update(body, "utf8").digest("base64")}`);
    }
  }
  return [...hashes].sort();
}

export function readBuildId(nextDir) {
  return readFileSync(join(nextDir, "BUILD_ID"), "utf8").trim();
}

/**
 * Where the build left a prerendered page: `server/app` for a plain `next build`, `server/route-cache/APP_PAGE/<id>/$`
 * when the Vercel adapter ran (it moves the pages and names the folder by a hash).
 */
function locateHtml(nextDir, file) {
  const plain = join(nextDir, "server", "app", file);
  if (existsSync(plain)) {
    return plain;
  }
  const cache = join(nextDir, "server", "route-cache", "APP_PAGE");
  if (existsSync(cache)) {
    for (const entry of readdirSync(cache, { withFileTypes: true })) {
      const candidate = join(cache, entry.name, "$", file);
      if (entry.isDirectory() && existsSync(candidate)) {
        return candidate;
      }
    }
  }
  return undefined;
}

/** A listing of where the build put its HTML, for the error of a missing page (CI logs are the only view of it). */
function describeBuildOutput(nextDir) {
  const found = [];
  const walk = (dir, depth) => {
    if (depth > 6 || !existsSync(dir)) {
      return;
    }
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const path = join(dir, entry.name);
      if (entry.isDirectory()) {
        if (entry.name !== "node_modules" && entry.name !== "cache") {
          walk(path, depth + 1);
        }
      } else if (entry.name.endsWith(".html")) {
        found.push(path);
      }
    }
  };
  walk(nextDir, 0);
  walk(join(root, ".vercel"), 0);
  return `HTML files found:\n${found.map((path) => `  ${path}`).join("\n") || "  none"}`;
}

/** The hashes of every prerendered page of a build; a required page that is missing is an error. */
export function collectHashes(nextDir) {
  const routes = {};
  for (const { route, file, required } of STATIC_PAGES) {
    const path = locateHtml(nextDir, file);
    if (path === undefined) {
      if (required) {
        console.error(describeBuildOutput(nextDir));
        throw new Error(`the build has no ${file}; the prerendered pages changed`);
      }
      continue;
    }
    routes[route] = inlineScriptHashes(readFileSync(path, "utf8"));
  }
  return { buildId: readBuildId(nextDir), routes };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const nextDir = join(root, ".next");
  const result = collectHashes(nextDir);
  writeFileSync(HASHES_FILE, `${JSON.stringify(result, null, 2)}\n`);
  const count = Object.values(result.routes).reduce((sum, list) => sum + list.length, 0);
  console.log(
    `csp-hashes: ${count} script hashes for ${Object.keys(result.routes).length} pages (build ${result.buildId})`,
  );
}
