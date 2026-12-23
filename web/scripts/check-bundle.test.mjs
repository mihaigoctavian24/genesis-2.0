import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { randomBytes } from "node:crypto";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { checkBudget, DEFAULT_BUDGET_BYTES, scriptsOfHtml } from "./check-bundle.mjs";

let next;

function write(path, content) {
  const file = join(next, path);
  mkdirSync(dirname(file), { recursive: true });
  writeFileSync(file, content);
}

/** Random bytes do not compress, so a chunk of `bytes` bytes weighs about that much gzipped. */
function chunk(name, bytes) {
  write(`static/chunks/${name}.js`, randomBytes(bytes));
}

function page(path, scripts, extra = "") {
  const tags = scripts.map(
    (name) => `<script src="/_next/static/chunks/${name}.js" async=""></script>`,
  );
  write(`server/app/${path}.html`, `<html><body>${tags.join("")}${extra}</body></html>`);
}

function stats(routes) {
  write(
    "diagnostics/route-bundle-stats.json",
    JSON.stringify(
      routes.map(([route, names]) => ({
        route,
        firstLoadUncompressedJsBytes: 0,
        firstLoadChunkPaths: names.map((name) => `.next/static/chunks/${name}.js`),
      })),
    ),
  );
}

const run = (options = {}) => checkBudget({ nextDir: next, ...options });

beforeEach(() => {
  next = mkdtempSync(join(tmpdir(), "check-bundle-"));
});
afterEach(() => {
  rmSync(next, { recursive: true, force: true });
});

describe("check-bundle", () => {
  it("reports a prerendered page and a route that only the build manifest lists", () => {
    chunk("shared", 1000);
    chunk("login-only", 500);
    chunk("app-only", 700);
    page("ro/login", ["shared", "login-only"]);
    stats([
      ["/[locale]/login", ["shared", "login-only"]],
      ["/[locale]/schedule", ["shared", "app-only"]],
    ]);

    const { failed, lines } = run();

    expect(failed).toBe(false);
    const text = lines.map((line) => line.text).join("\n");
    expect(text).toContain("/ro/login");
    expect(text).toContain("/[locale]/login");
    expect(text).toContain("/[locale]/schedule");
  });

  it("fails and names the route when it goes over the budget", () => {
    chunk("big", 4000);
    stats([["/[locale]/schedule", ["big"]]]);

    const { failed, lines } = run({ budget: 2000 });

    expect(failed).toBe(true);
    const errors = lines.filter((line) => line.error).map((line) => line.text);
    expect(errors).toHaveLength(1);
    expect(errors[0]).toContain("/[locale]/schedule");
  });

  it("passes at the default 250 KB budget for a small route", () => {
    chunk("small", 1000);
    stats([["/[locale]/schedule", ["small"]]]);

    expect(DEFAULT_BUDGET_BYTES).toBe(256_000);
    expect(run().failed).toBe(false);
  });

  it("counts a chunk shared by the page and the manifest once", () => {
    chunk("shared", 3000);
    page("ro", ["shared"]);
    stats([["/[locale]", ["shared"]]]);

    const { lines } = run({ budget: 4000 });

    expect(lines.every((line) => !line.error)).toBe(true);
  });

  it("ignores noModule scripts and chunks that are loaded on demand", () => {
    chunk("main", 1000);
    chunk("poly", 5000);
    chunk("lazy", 5000);
    page(
      "ro",
      ["main"],
      '<script src="/_next/static/chunks/poly.js" noModule=""></script>' +
        '<script>self.__next_f.push([1,"static/chunks/lazy.js"])</script>',
    );
    stats([["/[locale]", ["main"]]]);

    const { failed } = run({ budget: 2000 });

    expect(failed).toBe(false);
    expect(
      scriptsOfHtml(`<script src="/_next/static/chunks/poly.js" noModule=""></script>`),
    ).toEqual([]);
  });

  it("limits the measure to the routes asked for", () => {
    chunk("small", 1000);
    chunk("big", 4000);
    stats([
      ["/[locale]/small", ["small"]],
      ["/[locale]/big", ["big"]],
    ]);

    const { failed, lines } = run({ budget: 2000, only: ["/[locale]/small"] });

    expect(failed).toBe(false);
    expect(lines).toHaveLength(1);
  });

  it("fails when the build left nothing to measure", () => {
    expect(run().failed).toBe(true);
  });

  it("fails when an explicitly named prerendered page is missing", () => {
    chunk("small", 100);
    stats([["/[locale]/schedule", ["small"]]]);

    const { failed, lines } = run({ pages: ["ro"] });

    expect(failed).toBe(true);
    expect(lines.some((line) => line.error && line.text.includes("/ro"))).toBe(true);
  });
});
