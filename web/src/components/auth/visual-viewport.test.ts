// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { fitToVisualViewport, followVisualViewport, revealFocused } from "./visual-viewport";

function rect(top: number, bottom: number): DOMRect {
  return {
    top,
    bottom,
    left: 0,
    right: 0,
    width: 0,
    height: bottom - top,
    x: 0,
    y: top,
  } as DOMRect;
}

afterEach(() => {
  vi.unstubAllGlobals();
  document.body.innerHTML = "";
});

describe("fitToVisualViewport", () => {
  it("leaves the layer alone when the visual viewport covers the layout viewport", () => {
    expect(fitToVisualViewport(714, { height: 714, offsetTop: 0, scale: 1 })).toBeNull();
  });

  it("moves the layer above the iOS keyboard", () => {
    expect(fitToVisualViewport(714, { height: 384, offsetTop: 0, scale: 1 })).toEqual({
      top: 0,
      height: 384,
      keyboard: true,
    });
  });

  it("follows the page scroll iOS makes to reach the focused field", () => {
    expect(fitToVisualViewport(714, { height: 384, offsetTop: 134, scale: 1 })).toEqual({
      top: 134,
      height: 384,
      keyboard: true,
    });
  });

  it("does not fight the user's own zoom", () => {
    expect(fitToVisualViewport(714, { height: 300, offsetTop: 40, scale: 2 })).toBeNull();
  });
});

describe("revealFocused", () => {
  function setup(fieldTop: number, fieldBottom: number) {
    const panel = document.createElement("div");
    const field = document.createElement("div");
    field.dataset.field = "";
    const input = document.createElement("input");
    field.append(input);
    panel.append(field);
    document.body.append(panel);
    panel.getBoundingClientRect = () => rect(0, 368);
    field.getBoundingClientRect = () => rect(fieldTop, fieldBottom);
    input.focus();
    return panel;
  }

  it("scrolls the window down to a field under its bottom edge, label included", () => {
    const panel = setup(400, 460);
    revealFocused(panel);
    expect(panel.scrollTop).toBe(108);
  });

  it("scrolls the window up to a field above its top edge", () => {
    const panel = setup(-40, 20);
    panel.scrollTop = 100;
    revealFocused(panel);
    expect(panel.scrollTop).toBe(44);
  });

  it("brings the form's submit button along when the field and the button fit together", () => {
    const panel = setup(400, 460);
    const form = document.createElement("form");
    const field = panel.firstElementChild as HTMLElement;
    const button = document.createElement("button");
    button.type = "submit";
    button.getBoundingClientRect = () => rect(480, 520);
    form.append(field, button);
    panel.append(form);
    (field.querySelector("input") as HTMLInputElement).focus();
    revealFocused(panel);
    expect(panel.scrollTop).toBe(168);
  });

  it("keeps only the field in view when the button does not fit with it", () => {
    const panel = setup(400, 460);
    const form = document.createElement("form");
    const field = panel.firstElementChild as HTMLElement;
    const button = document.createElement("button");
    button.type = "submit";
    button.getBoundingClientRect = () => rect(800, 840);
    form.append(field, button);
    panel.append(form);
    (field.querySelector("input") as HTMLInputElement).focus();
    revealFocused(panel);
    expect(panel.scrollTop).toBe(108);
  });

  it("leaves a visible field where it is", () => {
    const panel = setup(100, 160);
    revealFocused(panel);
    expect(panel.scrollTop).toBe(0);
  });
});

describe("followVisualViewport", () => {
  it("does nothing without the Visual Viewport API", () => {
    vi.stubGlobal("visualViewport", undefined);
    const layer = document.createElement("div");
    const stop = followVisualViewport(layer, document.createElement("div"));
    expect(layer.hasAttribute("data-fit")).toBe(false);
    stop();
  });

  it("sets the fit on the layer while the keyboard is open and clears it after", () => {
    const listeners = new Map<string, () => void>();
    const viewport = {
      height: 384,
      offsetTop: 0,
      scale: 1,
      addEventListener: (type: string, listener: () => void) => listeners.set(type, listener),
      removeEventListener: (type: string) => listeners.delete(type),
    };
    vi.stubGlobal("visualViewport", viewport);
    vi.stubGlobal("requestAnimationFrame", (callback: () => void) => {
      callback();
      return 1;
    });
    Object.defineProperty(document.documentElement, "clientHeight", {
      configurable: true,
      value: 714,
    });
    const layer = document.createElement("div");
    const stop = followVisualViewport(layer, document.createElement("div"));
    expect(layer.hasAttribute("data-fit")).toBe(true);
    expect(layer.hasAttribute("data-keyboard")).toBe(true);
    expect(layer.style.getPropertyValue("--vv-height")).toBe("384px");

    viewport.height = 714;
    listeners.get("resize")?.();
    expect(layer.hasAttribute("data-fit")).toBe(false);
    expect(layer.style.getPropertyValue("--vv-height")).toBe("");

    stop();
    expect(listeners.size).toBe(0);
  });
});
