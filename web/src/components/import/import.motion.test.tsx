// @vitest-environment jsdom
import { createElement } from "react";
import { describe, it, vi } from "vitest";
import { expectMotion } from "@/test/motion";
import { render } from "@/test/render";
import { ImportPreview } from "./ImportPreview";
import { ImportWizard } from "./ImportWizard";

describe("import motion", () => {
  it("the wizard enters, its steps enter and its buttons press", async () => {
    const { container } = await render(
      createElement(ImportWizard, {
        step: "preview",
        title: "T",
        subtitle: "S",
        errors: [],
        confirmLabel: "C",
        cancelLabel: "A",
        closeLabel: "X",
        onCancel: vi.fn(),
        onConfirm: vi.fn(),
      }),
    );
    expectMotion(container, ["enter", "press", "nudge"]);
  });

  it("the preview staggers its counts and error rows", async () => {
    const { container } = await render(
      createElement(ImportPreview, {
        summary: { rows: 1, valid: 0, warnings: 0, errors: 1 },
        tab: "errors",
        onTabChange: vi.fn(),
        errors: [{ row: 1, code: "x", message: "m" }],
        tabLabels: { valid: "V", warnings: "W", errors: "E" },
        countLabels: { rows: "r", valid: "v", warnings: "w", errors: "e" },
        fixLabel: "F",
        excludeLabel: "X",
      }),
    );
    expectMotion(container, ["enter", "stagger", "lift", "press"]);
  });
});
