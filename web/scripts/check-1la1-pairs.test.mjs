import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import { afterEach, describe, expect, it } from "vitest";
import { checkPairs } from "./check-1la1-pairs.mjs";

const script = fileURLToPath(new URL("./check-1la1-pairs.mjs", import.meta.url));
const dirs = [];
afterEach(() => {
  for (const dir of dirs.splice(0)) {
    rmSync(dir, { recursive: true, force: true });
  }
});

function folder(names) {
  const dir = mkdtempSync(join(tmpdir(), "pairs-"));
  dirs.push(dir);
  for (const name of names) {
    writeFileSync(join(dir, name), "");
  }
  return dir;
}

const pair = (n) => [
  `0${n}-principal-desktop-light-pagina.png`,
  `0${n}-principal-desktop-light-pencil.png`,
];
const run = (dir, ...args) =>
  spawnSync(process.execPath, [script, dir, ...args], { encoding: "utf8" });

describe("check-1la1-pairs", () => {
  it("passes with enough complete pairs", () => {
    const dir = folder([1, 2, 3, 4].flatMap(pair));
    expect(run(dir, "--min", "4").status).toBe(0);
  });

  it("fails when a page shot has no Pencil pair", () => {
    const dir = folder([...[1, 2, 3, 4].flatMap(pair), "05-extra-desktop-dark-pagina.png"]);
    expect(checkPairs(dir).missing).toEqual(["05-extra-desktop-dark-pagina.png"]);
    expect(run(dir, "--min", "4").status).toBe(1);
  });

  it("fails with too few pairs", () => {
    const dir = folder([1, 2].flatMap(pair));
    expect(run(dir, "--min", "4").status).toBe(1);
  });
});
