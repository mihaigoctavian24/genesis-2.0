// @vitest-environment jsdom
import { createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/client";
import { expectMotion } from "@/test/motion";
import { click, render } from "@/test/render";
import { ConnectionBanner } from "./ConnectionBanner";
import { EmptyState } from "./EmptyState";
import { LoadError } from "./LoadError";
import { StaleConflict } from "./StaleConflict";

describe("LoadError", () => {
  it("names what did not load and retries", async () => {
    const onRetry = vi.fn();
    const { container } = await render(
      createElement(LoadError, {
        error: new Error("network"),
        what: "tabelul „Urmărire”",
        staleAt: "09:58",
        onRetry,
      }),
    );
    expect(container.querySelector("[role=alert]")?.textContent).toContain(
      "Nu am putut încărca tabelul „Urmărire”. Reîncearcă.",
    );
    expect(container.textContent).toContain("neactualizate · 09:58");
    await click(container.querySelector("button") as Element);
    expect(onRetry).toHaveBeenCalledTimes(1);
    expectMotion(container, ["enter", "lift", "press"]);
  });

  it("falls back to the catalogue message of the error", async () => {
    const error = new ApiError(
      { code: "resource.not_found", title: "x", status: 404, traceId: "t1" },
      404,
    );
    const { container } = await render(createElement(LoadError, { error, onRetry: vi.fn() }));
    expect(container.textContent).toContain("Înregistrarea căutată nu mai există.");
    expect(container.querySelector("p")?.getAttribute("title")).toContain("Înregistrarea căutată");
  });
});

describe("StaleConflict", () => {
  it("offers dismiss and apply again, and keeps the person's own version visible", async () => {
    const onReapply = vi.fn();
    const onDismiss = vi.fn();
    const { container } = await render(
      createElement(StaleConflict, {
        message: "Ana a schimbat între timp rezervarea",
        yours: "Aula A1 · 16:20",
        onDismiss,
        onReapply,
      }),
    );
    expect(container.textContent).toContain("Aula A1 · 16:20");
    const byText = (text: string) =>
      [...container.querySelectorAll("button")].find((b) => b.textContent === text) as Element;
    await click(byText("Aplică din nou"));
    await click(byText("Renunță"));
    expect(onReapply).toHaveBeenCalledTimes(1);
    expect(onDismiss).toHaveBeenCalledTimes(1);
    expectMotion(container, ["enter", "nudge"]);
  });
});

describe("EmptyState", () => {
  it.each([
    ["attention", { count: 10 }, "Nimic nu cere atenția ta acum.", "Toate cele 10 facultăți"],
    ["bookings", undefined, "Nicio rezervare SG săptămâna aceasta.", "Arată sălile libere"],
    ["audit", { range: "10–11 nov" }, "Niciun eveniment în intervalul ales.", "10–11 nov"],
    [
      "resources",
      { criteria: "peste 200 de locuri" },
      "Nicio sală pentru filtrele alese.",
      "peste 200 de locuri",
    ],
  ] as const)("shows the %s variant", async (variant, values, title, extra) => {
    const onAction = vi.fn();
    const { container } = await render(createElement(EmptyState, { variant, values, onAction }));
    expect(container.textContent).toContain(title);
    expect(container.textContent).toContain(extra);
    await click(container.querySelector("button") as Element);
    expect(onAction).toHaveBeenCalled();
    expectMotion(container, ["enter"]);
  });
});

describe("ConnectionBanner", () => {
  it("is absent online and speaks when reconnecting or offline", async () => {
    const online = await render(createElement(ConnectionBanner, { forced: "online" }));
    expect(online.container.querySelector("[role=status]")).toBeNull();
    const reconnecting = await render(createElement(ConnectionBanner, { forced: "reconnecting" }));
    expect(reconnecting.container.textContent).toContain("Reîncercăm");
    const onRetry = vi.fn();
    const offline = await render(
      createElement(ConnectionBanner, { forced: "offline", since: "10:12", onRetry }),
    );
    expect(offline.container.textContent).toContain("Date de la 10:12.");
    await click(offline.container.querySelector("button") as Element);
    expect(onRetry).toHaveBeenCalledTimes(1);
    expectMotion(offline.container, ["sheet"]);
  });
});
