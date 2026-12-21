// Sums the compressed JavaScript that the prerendered pages load up front and fails over the ADR-0015 budget.
// Lighthouse CI measures the sign-in and offline pages; the signed-in pages redirect an anonymous browser to
// sign-in, so their weight is checked here from the build output instead (IN-11). Run after `npm run build`.
import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { gzipSync } from "node:zlib";

const BUDGET_BYTES = Number(process.env.JS_BUDGET_BYTES ?? 204_800);
const pages = (process.env.BUNDLE_PAGES ?? "ro,en,ro/login,en/login").split(",");
const appDir = ".next/server/app";

let failed = false;
for (const page of pages) {
  const html = join(appDir, `${page}.html`);
  if (!existsSync(html)) {
    console.error(`FAIL ${page}: no prerendered HTML at ${html}`);
    failed = true;
    continue;
  }
  const sources = [
    ...new Set(
      [...readFileSync(html, "utf8").matchAll(/<script[^>]+>/g)]
        .map((match) => match[0])
        // `noModule` scripts are polyfills that modern browsers never download.
        .filter((tag) => !/\snoModule/i.test(tag))
        .map((tag) => /src="(\/_next\/static\/[^"]+\.js)"/.exec(tag)?.[1])
        .filter((source) => source !== undefined),
    ),
  ];
  let total = 0;
  for (const source of sources) {
    total += gzipSync(readFileSync(join(".next", source.replace(/^\/_next\//, "")))).length;
  }
  const kib = (total / 1024).toFixed(1);
  if (total > BUDGET_BYTES) {
    failed = true;
    console.error(`FAIL /${page}: ${kib} KiB of JavaScript (gzip) over ${BUDGET_BYTES / 1024} KiB`);
  } else {
    console.log(`ok   /${page}: ${kib} KiB of JavaScript (gzip), ${sources.length} files`);
  }
}
process.exit(failed ? 1 : 0);
