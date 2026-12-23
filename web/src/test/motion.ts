import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect } from "vitest";

/*
 * Test helpers for the micro-animations of a screen (P11 · Mișcare). Every element that moves says so with a
 * `data-motion` attribute holding one or more of the motion names (`enter`, `exit`, `lift`, `press`, `nudge`,
 * `stagger`, `sheet`, `settle`), separated by spaces, and the CSS that drives it reads the --motion-* tokens.
 */

export type Motion = "enter" | "exit" | "lift" | "press" | "nudge" | "stagger" | "sheet" | "settle";

/** The motion names the element and its descendants declare. */
export function motionsOf(element: Element): Set<string> {
  const found = new Set<string>();
  for (const node of [element, ...element.querySelectorAll("[data-motion]")]) {
    for (const name of node.getAttribute("data-motion")?.split(/\s+/) ?? []) {
      if (name) {
        found.add(name);
      }
    }
  }
  return found;
}

/** Passes when the element, or a descendant, declares every motion in `expected`. */
export function expectMotion(element: Element | null, expected: readonly Motion[]): void {
  expect(element, "the element that should move").not.toBeNull();
  const declared = motionsOf(element as Element);
  const missing = expected.filter((name) => !declared.has(name));
  expect(
    missing,
    `data-motion lacks ${missing.join(", ")} (declared: ${[...declared].join(", ") || "none"})`,
  ).toEqual([]);
}

/** The text of every `@media (prefers-reduced-motion: reduce) { ... }` block of a stylesheet. */
export function reducedMotionBlocks(css: string): string[] {
  const blocks: string[] = [];
  const opener = /@media\s*\(\s*prefers-reduced-motion\s*:\s*reduce\s*\)\s*\{/g;
  for (let match = opener.exec(css); match; match = opener.exec(css)) {
    let depth = 1;
    let index = opener.lastIndex;
    while (depth > 0 && index < css.length) {
      depth += css[index] === "{" ? 1 : css[index] === "}" ? -1 : 0;
      index += 1;
    }
    blocks.push(css.slice(opener.lastIndex, index - 1));
  }
  return blocks;
}

/** Passes when every token or selector in `used` appears in some reduced-motion block (it has a calmer rule). */
export function expectReducedMotionRules(css: string, used: readonly string[]): void {
  const blocks = reducedMotionBlocks(css);
  expect(blocks.length, "no @media (prefers-reduced-motion: reduce) block").toBeGreaterThan(0);
  const unguarded = used.filter((token) => !blocks.some((block) => block.includes(token)));
  expect(unguarded, `no reduced-motion rule for ${unguarded.join(", ")}`).toEqual([]);
}

/** The stylesheet of the app, for the reduced-motion check. */
export function readGlobalsCss(): string {
  return readFileSync(join(process.cwd(), "src/app/globals.css"), "utf8");
}
