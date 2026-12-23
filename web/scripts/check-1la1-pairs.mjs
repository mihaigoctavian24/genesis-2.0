// Checks the folder of a screen's 1:1 pairs: every `<name>-pagina.png` (the page) needs its `<name>-pencil.png`
// (the Pencil export of the frame), and there must be at least --min pairs (light and dark, desktop and phone).
// Usage: node scripts/check-1la1-pairs.mjs <dir> [--min 4]
import { existsSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

/** The page shots of a folder that have no Pencil pair, and the number of complete pairs. */
export function checkPairs(dir) {
  const pages = readdirSync(dir).filter((name) => name.endsWith("-pagina.png"));
  const missing = pages.filter(
    (name) => !existsSync(join(dir, name.replace(/-pagina\.png$/, "-pencil.png"))),
  );
  return { pairs: pages.length - missing.length, missing };
}

function main(argv) {
  const dir = argv.find((arg) => !arg.startsWith("--") && arg !== argv[argv.indexOf("--min") + 1]);
  const minIndex = argv.indexOf("--min");
  const min = minIndex === -1 ? 4 : Number(argv[minIndex + 1]);
  if (!dir || !Number.isInteger(min)) {
    console.error("usage: check-1la1-pairs.mjs <dir> [--min N]");
    return 2;
  }
  if (!existsSync(dir)) {
    console.error(`no such folder: ${dir}`);
    return 1;
  }
  const { pairs, missing } = checkPairs(dir);
  for (const name of missing) {
    console.error(`no Pencil pair for ${name}`);
  }
  if (pairs < min) {
    console.error(`${pairs} complete pair(s) in ${dir}, at least ${min} needed`);
    return 1;
  }
  console.log(`${pairs} pair(s) in ${dir}`);
  return missing.length > 0 ? 1 : 0;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  process.exit(main(process.argv.slice(2)));
}
