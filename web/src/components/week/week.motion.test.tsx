// @vitest-environment jsdom
import { createElement } from "react";
import { describe, it } from "vitest";
import { expectMotion, expectReducedMotionRules, readGlobalsCss } from "@/test/motion";
import { render } from "@/test/render";
import { MaskEditor } from "./MaskEditor";
import { RecurrenceBadge } from "./RecurrenceBadge";
import { WeekStrip } from "./WeekStrip";

const period = Array.from({ length: 14 }, (_, i) => i + 1);

describe("week components motion", () => {
  it("the strip staggers its cells and the badge enters", async () => {
    const strip = await render(
      createElement(WeekStrip, { series: { weeks: period }, weekCount: 14 }),
    );
    expectMotion(strip.container, ["stagger"]);
    const badge = await render(
      createElement(RecurrenceBadge, { series: { weeks: period }, periodWeeks: period }),
    );
    expectMotion(badge.container, ["enter"]);
  });

  it("the editor presses its buttons and staggers its weeks", async () => {
    const { container } = await render(
      createElement(MaskEditor, { value: { weeks: period }, weekCount: 14 }),
    );
    expectMotion(container, ["enter", "stagger", "press", "lift"]);
  });

  it("every motion token used has a reduced-motion rule", () => {
    expectReducedMotionRules(readGlobalsCss(), [
      "--motion-enter",
      "--motion-stagger",
      "--motion-press",
    ]);
  });
});
