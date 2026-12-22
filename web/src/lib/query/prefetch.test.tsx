// @vitest-environment jsdom
import { QueryClient } from "@tanstack/react-query";
import { act, createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { render } from "@/test/render";
import { usePrefetchOnIntent } from "./prefetch";
import { meQuery } from "./resources";

function Probe({ enabled }: { enabled: boolean }) {
  const handlers = usePrefetchOnIntent(enabled ? meQuery() : undefined);
  return createElement("button", { type: "button", ...handlers }, "go");
}

async function mount(enabled: boolean) {
  const client = new QueryClient();
  const spy = vi.spyOn(client, "prefetchQuery").mockResolvedValue(undefined);
  const view = await render(createElement(Probe, { enabled }), { client });
  const button = view.container.querySelector("button");
  if (!button) {
    throw new Error("no button");
  }
  return { spy, button, view };
}

describe("usePrefetchOnIntent", () => {
  it("prefetches the query on pointer enter", async () => {
    const { spy, button, view } = await mount(true);
    act(() => {
      button.dispatchEvent(new PointerEvent("pointerover", { bubbles: true }));
    });
    expect(spy).toHaveBeenCalledTimes(1);
    expect(spy.mock.calls[0]?.[0]?.queryKey).toEqual(["me"]);
    view.unmount();
  });

  it("prefetches once per mount, whatever the next signal is", async () => {
    const { spy, button, view } = await mount(true);
    act(() => {
      button.dispatchEvent(new PointerEvent("pointerover", { bubbles: true }));
    });
    act(() => {
      button.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
    });
    expect(spy).toHaveBeenCalledTimes(1);
    view.unmount();
  });

  it("prefetches on keyboard focus", async () => {
    const { spy, button, view } = await mount(true);
    act(() => {
      button.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
    });
    expect(spy).toHaveBeenCalledTimes(1);
    view.unmount();
  });

  it("prefetches on the first touch, for devices without hover", async () => {
    const { spy, button, view } = await mount(true);
    act(() => {
      button.dispatchEvent(new Event("touchstart", { bubbles: true }));
    });
    expect(spy).toHaveBeenCalledTimes(1);
    view.unmount();
  });

  it("does nothing without options", async () => {
    const { spy, button, view } = await mount(false);
    act(() => {
      button.dispatchEvent(new PointerEvent("pointerover", { bubbles: true }));
    });
    expect(spy).not.toHaveBeenCalled();
    view.unmount();
  });
});
