// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { holdKeyboard, KEYBOARD_PROXY_ATTRIBUTE } from "./keyboard-proxy";

function pointer(coarse: boolean) {
  vi.stubGlobal(
    "matchMedia",
    vi.fn((query: string) => ({ matches: coarse && query === "(pointer: coarse)" })),
  );
}

afterEach(() => {
  vi.unstubAllGlobals();
  document.body.replaceChildren();
});

describe("holdKeyboard (SRS-IAM-01)", () => {
  it("focuses a hidden 16 px stand-in field on a touch screen and removes it on release", () => {
    pointer(true);
    const release = holdKeyboard();
    const proxy = document.querySelector<HTMLInputElement>(`[${KEYBOARD_PROXY_ATTRIBUTE}]`);
    expect(proxy).not.toBeNull();
    expect(document.activeElement).toBe(proxy);
    expect(proxy?.style.fontSize).toBe("16px");
    expect(proxy?.tabIndex).toBe(-1);
    expect(proxy?.getAttribute("aria-hidden")).toBe("true");
    release();
    expect(document.querySelector(`[${KEYBOARD_PROXY_ATTRIBUTE}]`)).toBeNull();
  });

  it("does nothing on a screen without touch", () => {
    pointer(false);
    const before = document.activeElement;
    holdKeyboard()();
    expect(document.querySelector(`[${KEYBOARD_PROXY_ATTRIBUTE}]`)).toBeNull();
    expect(document.activeElement).toBe(before);
  });
});
