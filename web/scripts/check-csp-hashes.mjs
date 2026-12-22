// Fails when the hashes the proxy ships do not match the HTML of the final build (T-06-10): an inline script
// whose hash is missing would be blocked in the browser, and a stale hash is dead weight that widens the policy.
// Run after the second `next build` of `npm run build`.
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { collectHashes, HASHES_FILE } from "./csp-hashes.mjs";

const nextDir = join(fileURLToPath(new URL("..", import.meta.url)), ".next");
const shipped = JSON.parse(readFileSync(HASHES_FILE, "utf8"));
const actual = collectHashes(nextDir);
const problems = [];

if (shipped.buildId !== actual.buildId) {
  problems.push(
    `build id ${actual.buildId} differs from the one the hashes were computed for (${shipped.buildId}); the build id must be deterministic`,
  );
}
for (const [route, hashes] of Object.entries(actual.routes)) {
  const expected = shipped.routes[route] ?? [];
  const missing = hashes.filter((hash) => !expected.includes(hash));
  const stale = expected.filter((hash) => !hashes.includes(hash));
  if (missing.length > 0) {
    problems.push(`${route}: ${missing.length} inline script(s) have no hash in the policy`);
  }
  if (stale.length > 0) {
    problems.push(`${route}: ${stale.length} hash(es) match no inline script of the build`);
  }
}

if (problems.length > 0) {
  console.error(`FAIL csp hashes:\n  ${problems.join("\n  ")}`);
  process.exit(1);
}
console.log(
  `ok   csp hashes match the build (${actual.buildId}): ${Object.keys(actual.routes).length} pages`,
);
