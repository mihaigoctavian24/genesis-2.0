import type { Page } from "@playwright/test";
import { apiPort } from "../../scripts/fixtures/env.mjs";
import { expect, test } from "../support/session";
import { capture, statusBar, type CaptureTheme, type CaptureVariant } from "./capture";

/*
 * The 1:1 pairs of E1, the command centre (plan 06-12), written to GENESIS_1LA1_DIR next to the Pencil exports. Run on
 * a developer machine: `GENESIS_1LA1_DIR=... npx playwright test e2e/visual/e1.visual.spec.ts --project=chromium-desktop`
 * (and `--project=chromium-telefon` for the phone frames). Motion is off so the frame is at rest.
 */

test.use({ deviceScaleFactor: 2, reducedMotion: "reduce" });
test.skip(!process.env.GENESIS_1LA1_DIR, "set GENESIS_1LA1_DIR to capture");

const THEMES: CaptureTheme[] = ["light", "dark"];

const API = `http://localhost:${apiPort()}`;

async function open(page: Page, variant: CaptureVariant, scenario: string | null) {
  // The server renders the page, so the scenario is the stack's default, not a cookie of the browser.
  await page.request.post(`${API}/__scenario`, { data: { scenario } });
  await page.goto("/ro/sg");
  if (variant === "telefon") {
    await statusBar(page);
  } else {
    await page.waitForLoadState("networkidle");
  }
}

test.afterEach(async ({ page }) => {
  await page.request.post(`${API}/__scenario`, { data: { scenario: null } });
});

for (const theme of THEMES) {
  for (const variant of ["desktop", "telefon"] as const) {
    const project = variant === "desktop" ? "chromium-desktop" : "chromium-telefon";
    const ready =
      variant === "desktop"
        ? "[data-testid=hero] [data-window]"
        : "[data-testid=phone-deck] [data-window]";

    test(`@visual ${variant} principal ${theme}`, async ({ page }, info) => {
      test.skip(info.project.name !== project);
      await open(page, variant, null);
      await capture(page, { screen: "e1", state: "principal", variant, theme, ready });
    });

    test(`@visual ${variant} semestru neinceput ${theme}`, async ({ page }, info) => {
      test.skip(info.project.name !== project);
      await open(page, variant, "not-started");
      await capture(page, { screen: "e1", state: "neinceput", variant, theme, ready });
    });

    test(`@visual ${variant} facultate fara date ${theme}`, async ({ page }, info) => {
      test.skip(info.project.name !== project);
      await open(page, variant, null);
      if (variant === "desktop") {
        await page.locator("[data-testid=hero] [data-window=ECO]").click();
        await expect(page.getByTestId("faculty-note")).toBeVisible();
      }
      await capture(page, { screen: "e1", state: "fara-date", variant, theme, ready });
    });

    test(`@visual ${variant} fara retea ${theme}`, async ({ page, context }, info) => {
      test.skip(info.project.name !== project);
      await open(page, variant, null);
      await context.setOffline(true);
      await expect(
        page
          .getByRole("status")
          .filter({ hasText: /offline/i })
          .first(),
      ).toBeVisible();
      await capture(page, { screen: "e1", state: "fara-retea", variant, theme, ready });
    });
  }
}
