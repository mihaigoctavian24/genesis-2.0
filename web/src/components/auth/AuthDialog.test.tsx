// @vitest-environment jsdom
import { act, createElement, type ComponentType, type ReactNode } from "react";
import { createRoot } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AuthDialog } from "./AuthDialog";
import { PasswordField } from "./AuthField";
import { KEYBOARD_PROXY_ATTRIBUTE } from "./keyboard-proxy";

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

// `children` is passed as the third argument of createElement, which its typing cannot see.
const Dialog = AuthDialog as ComponentType<
  Omit<Parameters<typeof AuthDialog>[0], "children"> & { children?: ReactNode }
>;

afterEach(() => document.body.replaceChildren());

function mount(props: { dismissOnVeil?: boolean; coverEdge?: boolean; onClose?: () => void } = {}) {
  const page = document.createElement("div");
  page.id = "page";
  page.innerHTML = '<button id="opener">open</button>';
  document.body.append(page);
  const opener = document.getElementById("opener") as HTMLButtonElement;
  opener.focus();
  const onClose = props.onClose ?? vi.fn();
  const root = createRoot(page.appendChild(document.createElement("div")));
  act(() => {
    root.render(
      createElement(
        Dialog,
        { title: "Intră în GENESIS", closeLabel: "Închide", onClose, ...props },
        createElement("form", null, [
          createElement("input", { key: "a", id: "first" }),
          createElement("button", { key: "b", id: "submit", type: "submit" }, "Intră"),
        ]),
      ),
    );
  });
  return { page, opener, onClose, unmount: () => act(() => root.unmount()) };
}

const dialog = () => document.querySelector<HTMLElement>("[role=dialog]")!;
const press = (key: string, shiftKey = false) =>
  act(() => {
    document.dispatchEvent(new KeyboardEvent("keydown", { key, shiftKey, bubbles: true }));
  });

describe("AuthDialog (IN-08)", () => {
  it("makes the rest of the page inert while open and restores it on close", () => {
    const { page, unmount } = mount();
    expect(page.hasAttribute("inert")).toBe(true);
    expect(dialog().getAttribute("aria-modal")).toBe("true");
    unmount();
    expect(page.hasAttribute("inert")).toBe(false);
  });

  it("leaves the stand-in field that holds the iOS keyboard live (SRS-IAM-01)", () => {
    const proxy = document.createElement("input");
    proxy.setAttribute(KEYBOARD_PROXY_ATTRIBUTE, "");
    document.body.append(proxy);
    const { page, unmount } = mount();
    expect(page.hasAttribute("inert")).toBe(true);
    expect(proxy.hasAttribute("inert")).toBe(false);
    unmount();
  });

  it("carries the veiled cover's edge for the status bar only over the sign-in cover", () => {
    const plain = mount();
    expect(document.querySelector(".cover-edge-veiled")).toBeNull();
    plain.unmount();
    mount({ coverEdge: true });
    expect(document.querySelector(".cover-edge-veiled")?.getAttribute("aria-hidden")).toBe("true");
  });

  it("veils the whole page, down under the iOS keyboard, not only the layer the keyboard shrinks (SRS-IAM-01)", () => {
    mount({ coverEdge: true });
    const veil = document.querySelector<HTMLElement>("[data-auth-veil]")!;
    const classes = veil.className.split(" ");
    expect(classes).toContain("fixed");
    expect(classes).not.toContain("absolute");
    expect(classes).toContain("bottom-[-100lvh]");
  });

  it("brings Tab back into the window when focus fell out of it, and closes on Escape", () => {
    const onClose = vi.fn();
    mount({ onClose });
    (document.activeElement as HTMLElement | null)?.blur();
    expect(document.activeElement).toBe(document.body);

    press("Tab");
    expect(dialog().contains(document.activeElement)).toBe(true);

    (document.activeElement as HTMLElement).blur();
    press("Escape");
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it("ignores a click on the veil while a step is under way", () => {
    const onClose = vi.fn();
    mount({ onClose, dismissOnVeil: false });
    const veil = dialog().previousElementSibling as HTMLElement;
    act(() => veil.click());
    expect(onClose).not.toHaveBeenCalled();
  });

  it("closes on a click on the veil on the first step", () => {
    const onClose = vi.fn();
    mount({ onClose });
    const veil = dialog().previousElementSibling as HTMLElement;
    act(() => veil.click());
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it("returns focus to what opened it", () => {
    const { opener, unmount } = mount();
    expect(document.activeElement).not.toBe(opener);
    unmount();
    expect(document.activeElement).toBe(opener);
  });

  it("plays the exit before closing, with the page and the focus given back at once", async () => {
    let finish: () => void = () => {};
    const finished = new Promise<void>((resolve) => (finish = resolve));
    const exit = { effect: { getComputedTiming: () => ({ endTime: 160 }) }, finished };
    const proto = HTMLElement.prototype as unknown as { getAnimations?: () => unknown[] };
    proto.getAnimations = () => [exit];
    try {
      const onClose = vi.fn();
      const { page, opener } = mount({ onClose });
      press("Escape");
      expect(dialog().parentElement?.hasAttribute("data-closing")).toBe(true);
      expect(onClose).not.toHaveBeenCalled();
      expect(page.hasAttribute("inert")).toBe(false);
      expect(document.activeElement).toBe(opener);
      press("Escape");
      finish();
      await finished;
      await Promise.resolve();
      expect(onClose).toHaveBeenCalledTimes(1);
    } finally {
      delete proto.getAnimations;
    }
  });
});

describe("PasswordField (IN-07)", () => {
  it("keeps one label and reports the state with aria-pressed", () => {
    const host = document.body.appendChild(document.createElement("div"));
    const root = createRoot(host);
    act(() =>
      root.render(
        createElement(PasswordField, {
          id: "p",
          label: "Parolă",
          value: "",
          onChange: () => undefined,
          showLabel: "Arată parola",
        }),
      ),
    );
    const toggle = host.querySelector<HTMLButtonElement>("button")!;
    expect(toggle.getAttribute("aria-label")).toBe("Arată parola");
    expect(toggle.getAttribute("aria-pressed")).toBe("false");
    act(() => toggle.click());
    expect(toggle.getAttribute("aria-label")).toBe("Arată parola");
    expect(toggle.getAttribute("aria-pressed")).toBe("true");
    expect(host.querySelector("input")?.type).toBe("text");
    act(() => root.unmount());
  });
});
