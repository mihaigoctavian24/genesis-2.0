// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { afterAnimations, canMorph } from "./motion";

type Timing = { endTime: number };

function fakeAnimation(endTime: number, finished: Promise<unknown>) {
  return { effect: { getComputedTiming: (): Timing => ({ endTime }) }, finished };
}

function elementWith(animations: ReturnType<typeof fakeAnimation>[]): Element {
  const element = document.createElement("div");
  (element as unknown as { getAnimations: () => unknown[] }).getAnimations = () => animations;
  return element;
}

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("afterAnimations", () => {
  it("calls back at once when the browser has no Web Animations API", () => {
    const done = vi.fn();
    afterAnimations(document.createElement("div"), done);
    expect(done).toHaveBeenCalledTimes(1);
  });

  it("ignores endless animations (a blinking caret, a spinner)", () => {
    const done = vi.fn();
    afterAnimations(elementWith([fakeAnimation(Infinity, new Promise(() => {}))]), done);
    expect(done).toHaveBeenCalledTimes(1);
  });

  it("waits for the exit to finish, once", async () => {
    let finish: () => void = () => {};
    const finished = new Promise<void>((resolve) => (finish = resolve));
    const done = vi.fn();
    afterAnimations(elementWith([fakeAnimation(160, finished)]), done);
    expect(done).not.toHaveBeenCalled();
    finish();
    await finished;
    await Promise.resolve();
    expect(done).toHaveBeenCalledTimes(1);
  });

  it("gives up after the limit, so a stalled animation never keeps the window open", () => {
    vi.useFakeTimers();
    const done = vi.fn();
    afterAnimations(elementWith([fakeAnimation(160, new Promise(() => {}))]), done, 400);
    vi.advanceTimersByTime(399);
    expect(done).not.toHaveBeenCalled();
    vi.advanceTimersByTime(1);
    expect(done).toHaveBeenCalledTimes(1);
  });
});

describe("canMorph", () => {
  it("is off without the View Transitions API", () => {
    expect(canMorph()).toBe(false);
  });

  it("is off under reduced motion or on a narrow screen", () => {
    vi.stubGlobal("matchMedia", (query: string) => ({ matches: !query.includes("min-width") }));
    (document as unknown as { startViewTransition: unknown }).startViewTransition = () => ({});
    try {
      expect(canMorph()).toBe(false);
      vi.stubGlobal("matchMedia", () => ({ matches: true }));
      expect(canMorph()).toBe(true);
    } finally {
      delete (document as unknown as { startViewTransition?: unknown }).startViewTransition;
    }
  });
});
