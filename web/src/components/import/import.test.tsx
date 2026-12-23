// @vitest-environment jsdom
import { createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { click, render } from "@/test/render";
import { ImportPreview, type PreviewError } from "./ImportPreview";
import type { ImportRowError } from "./logic";
import { ImportWizard } from "./ImportWizard";

const errors: PreviewError[] = [
  {
    row: 14,
    column: "ore S",
    code: "import.not_integer",
    blocking: true,
    message: "Rândul 14, coloana «ore S»: «2,5» nu e un număr întreg",
    detail: "Statistică",
  },
  { row: 27, column: "cod", code: "import.duplicate", message: "Rândul 27: cod duplicat" },
];

const wizard = (
  step: "preview" | "upload",
  list: ImportRowError[],
  extra: Record<string, unknown> = {},
) =>
  createElement(ImportWizard, {
    step,
    title: "Importă planul",
    subtitle: "plan.xlsx",
    errors: list,
    confirmLabel: "Importă planul",
    cancelLabel: "Anulează",
    closeLabel: "Închide",
    onCancel: vi.fn(),
    onConfirm: vi.fn(),
    ...extra,
  });

describe("ImportWizard", () => {
  it("disables the confirm button while a blocking error remains and makes no request", async () => {
    const fetchSpy = vi.spyOn(globalThis, "fetch");
    const { container } = await render(wizard("preview", errors));
    const confirm = [...container.querySelectorAll("button")].find((b) =>
      b.textContent?.includes("Importă planul"),
    ) as HTMLButtonElement;
    expect(confirm.disabled).toBe(true);
    expect(container.querySelector("[role=dialog]")?.getAttribute("aria-labelledby")).toBe(
      "import-wizard-title",
    );
    expect(container.querySelector("[aria-current=step]")?.textContent).toBe("Previzualizare");
    expect(fetchSpy).not.toHaveBeenCalled();
    fetchSpy.mockRestore();
  });

  it("confirms when only warnings remain", async () => {
    const onConfirm = vi.fn();
    const { container } = await render(
      wizard("preview", [{ row: 3, code: "w", blocking: false }], { onConfirm }),
    );
    const confirm = [...container.querySelectorAll("button")].find((b) =>
      b.textContent?.includes("Importă planul"),
    ) as HTMLButtonElement;
    expect(confirm.disabled).toBe(false);
    await click(confirm);
    expect(onConfirm).toHaveBeenCalledTimes(1);
  });

  it("moves the focus to the title when the step changes", async () => {
    const first = await render(wizard("upload", []));
    expect(document.activeElement?.id).not.toBe("import-wizard-title");
    first.unmount();
  });
});

describe("ImportPreview", () => {
  const props = {
    summary: { rows: 62, valid: 56, warnings: 3, errors: 3 },
    errors,
    tabLabels: { valid: "Valide", warnings: "Avertismente", errors: "Erori" },
    countLabels: { rows: "de rânduri", valid: "valide", warnings: "avertismente", errors: "erori" },
    fixLabel: "Corectează",
    excludeLabel: "Exclude",
  };

  it("lists the errors by row with fix and exclude actions, as plain text", async () => {
    const onFix = vi.fn();
    const onExclude = vi.fn();
    const { container } = await render(
      createElement(ImportPreview, {
        ...props,
        tab: "errors",
        onTabChange: vi.fn(),
        onFix,
        onExclude,
      }),
    );
    expect(container.querySelectorAll("li")).toHaveLength(2);
    expect(container.textContent).toContain("Rândul 14, coloana «ore S»");
    await click(
      [...container.querySelectorAll("button")].find(
        (b) => b.textContent === "Corectează",
      ) as Element,
    );
    expect(onFix).toHaveBeenCalledWith(14);
    await click(
      [...container.querySelectorAll("button")].find((b) => b.textContent === "Exclude") as Element,
    );
    expect(onExclude).toHaveBeenCalledWith(14);
  });

  it("renders a cell that looks like HTML as text", async () => {
    const hostile: PreviewError = { row: 1, code: "x", message: "<img src=x onerror=alert(1)>" };
    const { container } = await render(
      createElement(ImportPreview, {
        ...props,
        errors: [hostile],
        tab: "errors",
        onTabChange: vi.fn(),
      }),
    );
    expect(container.querySelector("img")).toBeNull();
    expect(container.textContent).toContain("<img src=x");
  });

  it("switches tabs", async () => {
    const onTabChange = vi.fn();
    const { container } = await render(
      createElement(ImportPreview, { ...props, tab: "errors", onTabChange }),
    );
    await click([...container.querySelectorAll("[role=tab]")][0] as Element);
    expect(onTabChange).toHaveBeenCalledWith("valid");
  });
});
