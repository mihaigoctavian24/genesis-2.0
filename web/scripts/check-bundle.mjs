// Sums the compressed JavaScript that every route loads up front and fails over the ADR-0015 budget.
// Lighthouse CI measures the sign-in and offline pages; the signed-in pages redirect an anonymous browser to
// sign-in, so their weight is checked here from the build output instead (IN-11). Run after `npm run build`.
//
// Two sources are read, because neither covers every route alone:
//  - the build manifest `.next/diagnostics/route-bundle-stats.json`, which the build writes for each page route, prerendered or not
//    (the signed-in routes are rendered on demand and have no `.html`);
//  - the `<script>` tags of the prerendered `.html` pages, which are what a browser downloads first.
// A route's weight is the gzip size of the union of both lists, so a chunk is counted once.
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { gzipSync } from "node:zlib";

/** 250 KB of gzip per route (ADR-0015 §4). */
export const DEFAULT_BUDGET_BYTES = 256_000;

const STATS_FILE = join("diagnostics", "route-bundle-stats.json");

/** The `src` of every script a browser that supports modules downloads; `noModule` tags are polyfills. */
export function scriptsOfHtml(html) {
  return [
    ...new Set(
      [...html.matchAll(/<script[^>]+>/g)]
        .map((match) => match[0])
        .filter((tag) => !/\snoModule/i.test(tag))
        .map((tag) => /src="(\/_next\/static\/[^"]+\.js)"/.exec(tag)?.[1])
        .filter((source) => source !== undefined)
        .map((source) => source.replace(/^\/_next\//, "")),
    ),
  ];
}

/** The routes a page of the build's diagnostics lists, with their initial chunks relative to the `.next` directory. */
export function routesOfStats(nextDir) {
  const file = join(nextDir, STATS_FILE);
  if (!existsSync(file)) {
    return [];
  }
  return JSON.parse(readFileSync(file, "utf8")).map((entry) => ({
    route: entry.route,
    chunks: entry.firstLoadChunkPaths
      .filter((path) => path.endsWith(".js"))
      .map((path) => path.replace(/^\.next\//, "")),
  }));
}

/** Every route of the build, as `{ label, chunks }`. `only` limits the result to the named routes (labels). */
export function collectRoutes(nextDir, { pages, only } = {}) {
  const appDir = join(nextDir, "server", "app");
  const routes = new Map();
  const add = (label, chunks) => {
    routes.set(label, new Set([...(routes.get(label) ?? []), ...chunks]));
  };

  for (const { route, chunks } of routesOfStats(nextDir)) {
    // A route that also has a prerendered shell adds the scripts of that shell to its list.
    const shell = join(appDir, `${route}.html`);
    add(route, [
      ...chunks,
      ...(existsSync(shell) ? scriptsOfHtml(readFileSync(shell, "utf8")) : []),
    ]);
  }

  const failures = [];
  for (const page of pages ?? defaultPages(appDir)) {
    const html = join(appDir, `${page}.html`);
    if (!existsSync(html)) {
      failures.push(`/${page}: no prerendered HTML at ${html}`);
      continue;
    }
    add(`/${page}`, scriptsOfHtml(readFileSync(html, "utf8")));
  }

  const wanted = only === undefined ? undefined : new Set(only);
  return {
    failures,
    routes: [...routes]
      .filter(([label]) => wanted === undefined || wanted.has(label))
      .map(([label, chunks]) => ({ label, chunks: [...chunks] })),
  };
}

/** The prerendered pages of the build that a visitor opens first: the home and sign-in pages of each locale. */
function defaultPages(appDir) {
  if (!existsSync(appDir)) {
    return [];
  }
  const locales = readdirSync(appDir).filter((name) => /^[a-z]{2}$/.test(name));
  return locales.flatMap((locale) =>
    [locale, `${locale}/login`].filter((page) => existsSync(join(appDir, `${page}.html`))),
  );
}

export function gzipSizeOf(nextDir, chunks) {
  let total = 0;
  for (const chunk of chunks) {
    total += gzipSync(readFileSync(join(nextDir, chunk))).length;
  }
  return total;
}

/** Measures every route and returns the lines to print and whether the budget holds. */
export function checkBudget({
  nextDir = ".next",
  budget = DEFAULT_BUDGET_BYTES,
  pages,
  only,
} = {}) {
  const { routes, failures } = collectRoutes(nextDir, { pages, only });
  const lines = [];
  let failed = failures.length > 0;
  for (const failure of failures) {
    lines.push({ error: true, text: `FAIL ${failure}` });
  }
  if (routes.length === 0) {
    failed = true;
    lines.push({ error: true, text: "FAIL no route to measure: run `npm run build` first" });
  }
  for (const { label, chunks } of routes) {
    const total = gzipSizeOf(nextDir, chunks);
    const kib = (total / 1024).toFixed(1);
    if (total > budget) {
      failed = true;
      lines.push({
        error: true,
        text: `FAIL ${label}: ${kib} KiB of JavaScript (gzip) over ${(budget / 1024).toFixed(1)} KiB`,
      });
    } else {
      lines.push({
        error: false,
        text: `ok   ${label}: ${kib} KiB of JavaScript (gzip), ${chunks.length} files`,
      });
    }
  }
  return { failed, lines };
}

function list(value) {
  return value === undefined || value === ""
    ? undefined
    : value.split(",").map((item) => item.trim());
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const { failed, lines } = checkBudget({
    budget: Number(process.env.JS_BUDGET_BYTES ?? DEFAULT_BUDGET_BYTES),
    pages: list(process.env.BUNDLE_PAGES),
    only: list(process.env.BUDGET_ROUTES),
  });
  for (const line of lines) {
    (line.error ? console.error : console.log)(line.text);
  }
  process.exit(failed ? 1 : 0);
}
