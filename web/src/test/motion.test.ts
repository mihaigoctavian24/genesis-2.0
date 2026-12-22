// @vitest-environment jsdom
import { describe, expect, it } from "vitest";
import {
  expectMotion,
  expectReducedMotionRules,
  motionsOf,
  readGlobalsCss,
  reducedMotionBlocks,
} from "./motion";

function html(markup: string): Element {
  const host = document.createElement("div");
  host.innerHTML = markup;
  return host.firstElementChild as Element;
}

describe("expectMotion", () => {
  it("passes when the element declares the motions", () => {
    expectMotion(html('<section data-motion="enter lift"></section>'), ["enter", "lift"]);
  });

  it("looks at the descendants too", () => {
    const section = html(
      '<section data-motion="enter"><button data-motion="press nudge"></button></section>',
    );
    expect([...motionsOf(section)].sort()).toEqual(["enter", "nudge", "press"]);
    expectMotion(section, ["enter", "press"]);
  });

  it("fails and names what is missing", () => {
    expect(() =>
      expectMotion(html('<section data-motion="enter"></section>'), ["enter", "lift"]),
    ).toThrow(/lacks lift/);
  });

  it("fails for an element that is not there", () => {
    expect(() => expectMotion(null, ["enter"])).toThrow();
  });
});

describe("expectReducedMotionRules", () => {
  it("reads nested blocks of a stylesheet", () => {
    const css =
      ".a { x: y } @media (prefers-reduced-motion: reduce) { :root { --motion-rise: 0px; } .b { animation: none } } .c {}";
    expect(reducedMotionBlocks(css)).toHaveLength(1);
    expectReducedMotionRules(css, ["--motion-rise", ".b"]);
    expect(() => expectReducedMotionRules(css, ["--motion-lift"])).toThrow(/--motion-lift/);
  });

  it("finds the rules of the real stylesheet for the tokens that move things", () => {
    expectReducedMotionRules(readGlobalsCss(), [
      "--motion-rise",
      "--motion-scale",
      "--motion-lift",
      "--motion-press",
      "--motion-nudge",
      "--motion-sheet-from",
    ]);
  });
});
