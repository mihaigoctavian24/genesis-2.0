// @vitest-environment jsdom
import { act, createElement } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { click, render, settle } from "@/test/render";
import { MaskEditor } from "./MaskEditor";
import { MaskEditorLazy } from "./MaskEditorLazy";
import { RecurrenceBadge } from "./RecurrenceBadge";
import { WeekStrip } from "./WeekStrip";

const period = Array.from({ length: 14 }, (_, i) => i + 1);
const odd = [1, 3, 5, 7, 9, 11, 13];
const even = [2, 4, 6, 8, 10, 12, 14];

afterEach(() => {
  document.body.innerHTML = "";
});

describe("RecurrenceBadge", () => {
  it.each([
    [period, "S", "În fiecare săptămână"],
    [odd, "I", "Săptămânile impare"],
    [even, "P", "Săptămânile pare"],
    [[3], "S3", "Doar în săptămâna 3"],
    [[1, 2, 5], "3 săpt.", "Într-un set de 3 săptămâni"],
  ])("shows the badge of %j", async (weeks, text, label) => {
    const { container } = await render(
      createElement(RecurrenceBadge, { series: { weeks }, periodWeeks: period }),
    );
    const badge = container.querySelector("[data-badge]");
    expect(badge?.textContent).toBe(text);
    expect(badge?.getAttribute("aria-label")).toBe(label);
  });

  it("marks two sessions per week with x2", async () => {
    const { container } = await render(
      createElement(RecurrenceBadge, {
        series: { weeks: period },
        periodWeeks: period,
        meetingsPerWeek: 2,
      }),
    );
    expect(container.textContent).toBe("Sx2");
    expect(container.querySelector("[data-badge]")?.getAttribute("aria-label")).toContain(
      "două ședințe",
    );
  });

  it("reads the hex form, never a number", async () => {
    const { container } = await render(
      createElement(RecurrenceBadge, { series: { hex: "1555" }, periodWeeks: period }),
    );
    expect(container.querySelector("[data-badge]")?.textContent).toBe("I");
  });
});

describe("WeekStrip", () => {
  it("has one cell per semester week and marks the active ones", async () => {
    const { container } = await render(
      createElement(WeekStrip, { series: { weeks: odd }, weekCount: 14 }),
    );
    const cells = [...container.querySelectorAll("[data-active]")];
    expect(cells).toHaveLength(14);
    expect(cells.filter((c) => c.getAttribute("data-active") === "true")).toHaveLength(7);
    expect(cells[0]?.getAttribute("aria-label")).toBe("Săptămâna 1, activă");
    expect(cells[1]?.getAttribute("aria-label")).toBe("Săptămâna 2, inactivă");
  });

  it("marks the module boundary for M1 and M2 only", async () => {
    const withModule = await render(
      createElement(WeekStrip, { series: { weeks: period }, weekCount: 14, periodCode: "M1" }),
    );
    expect(withModule.container.querySelectorAll("[data-module-end]")).toHaveLength(1);
    const without = await render(
      createElement(WeekStrip, { series: { weeks: period }, weekCount: 14 }),
    );
    expect(without.container.querySelectorAll("[data-module-end]")).toHaveLength(0);
  });
});

describe("MaskEditor", () => {
  const buttons = (root: HTMLElement) =>
    [...root.querySelectorAll<HTMLButtonElement>("button[aria-pressed]")].slice(0, 14);

  it("toggles a week and reports hex and weeks, never a number", async () => {
    const onChange = vi.fn();
    const { container } = await render(
      createElement(MaskEditor, { value: { weeks: odd }, weekCount: 14, required: 7, onChange }),
    );
    const week3 = buttons(container)[2] as HTMLButtonElement;
    expect(week3.getAttribute("aria-label")).toBe("Săptămâna 3, impară, activă");
    expect(week3.getAttribute("aria-pressed")).toBe("true");
    await click(week3);
    expect(week3.getAttribute("aria-pressed")).toBe("false");
    const value = onChange.mock.calls[0]?.[0] as { hex: string; weeks: number[] };
    expect(typeof value.hex).toBe("string");
    expect(value.weeks).toEqual([1, 5, 7, 9, 11, 13]);
    expect(container.querySelector("[role=status]")?.textContent).toBe("6 ședințe · planul cere 7");
  });

  it("applies the presets as masks", async () => {
    const onChange = vi.fn();
    const { container } = await render(
      createElement(MaskEditor, { value: { weeks: odd }, weekCount: 14, onChange }),
    );
    const preset = (name: string) =>
      [...container.querySelectorAll("button")].find(
        (b) => b.getAttribute("aria-label") === name,
      ) as HTMLButtonElement;
    await click(preset("Săptămânile pare"));
    expect((onChange.mock.calls.at(-1)?.[0] as { weeks: number[] }).weeks).toEqual(even);
    await click(preset("Toate săptămânile"));
    expect((onChange.mock.calls.at(-1)?.[0] as { weeks: number[] }).weeks).toEqual(period);
    await click(preset("Primele 10 săptămâni"));
    expect((onChange.mock.calls.at(-1)?.[0] as { weeks: number[] }).weeks).toHaveLength(10);
  });

  it("moves the focus with the arrow keys and keeps one tab stop", async () => {
    const { container } = await render(
      createElement(MaskEditor, { value: { weeks: odd }, weekCount: 14 }),
    );
    const cells = buttons(container);
    expect(cells.filter((c) => c.tabIndex === 0)).toHaveLength(1);
    cells[0]?.focus();
    act(() => {
      cells[0]?.dispatchEvent(new KeyboardEvent("keydown", { key: "ArrowRight", bubbles: true }));
    });
    await settle();
    expect(document.activeElement).toBe(cells[1]);
    expect(cells[1]?.tabIndex).toBe(0);
    expect(container.querySelector("[role=group]")).not.toBeNull();
  });
});

describe("MaskEditorLazy", () => {
  it("loads the editor on intent, not before", async () => {
    const { container } = await render(
      createElement(MaskEditorLazy, { value: { weeks: odd }, weekCount: 14 }),
    );
    expect(container.querySelector("button[aria-pressed]")).toBeNull();
    expect(container.querySelector("[role=status]")).not.toBeNull();
    const wrapper = container.firstElementChild as HTMLElement;
    act(() => {
      wrapper.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
    });
    await vi.waitFor(() => expect(container.querySelector("button[aria-pressed]")).not.toBeNull());
  });
});
