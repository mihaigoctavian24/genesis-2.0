import type { Page } from "@playwright/test";
import { expect, test } from "../support/session";
import { capture, type CaptureTheme } from "./capture";

/*
 * The 1:1 pairs of the SG shell (plan 06-08): the page at the size of its Pencil frame, light and dark, written to
 * GENESIS_1LA1_DIR next to the Pencil exports. Run on a developer machine: `GENESIS_1LA1_DIR=... npx playwright test
 * e2e/visual/shell-sg.visual.spec.ts --project=chromium-desktop`. Motion is switched off so the frame is at rest; on
 * a phone the 46 px of the frames' status bar (the real one, in a browser) is put back so the offsets compare.
 */

test.use({ deviceScaleFactor: 2, reducedMotion: "reduce" });
// Without a folder for the pairs there is nothing to write: the suite is for a developer machine.
test.skip(!process.env.GENESIS_1LA1_DIR, "set GENESIS_1LA1_DIR to capture");

const THEMES: CaptureTheme[] = ["light", "dark"];

async function statusBar(page: Page) {
  // After hydration, which would otherwise reset the node.
  await page.waitForLoadState("networkidle");
  // A browser on a phone starts the page under the status bar; the frames draw it, so its 46 px come back here, for
  // the page and for the drawers that sit at the top of the screen (a constructed sheet, which the CSP allows).
  await page.evaluate(() => {
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(
      "[data-shell]{padding-top:46px !important}[role=dialog].sheet-motion{top:65px !important}[role=dialog].pop-motion{top:46px !important}",
    );
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
  });
}

for (const theme of THEMES) {
  test(`@visual desktop loading ${theme}`, async ({ page }, info) => {
    test.skip(info.project.name !== "chromium-desktop");
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/ro/sg");
    await capture(page, {
      screen: "shell-sg",
      state: "incarcare",
      variant: "desktop",
      theme,
      ready: "h1",
    });
  });

  test(`@visual desktop notifications ${theme}`, async ({ page }, info) => {
    test.skip(info.project.name !== "chromium-desktop");
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/ro/sg");
    await page.getByRole("button", { name: "Notificări" }).click();
    await page.getByRole("dialog").waitFor();
    await capture(page, {
      screen: "shell-sg",
      state: "notificari",
      variant: "desktop",
      theme,
      ready: "[role=dialog]",
    });
  });

  test(`@visual tablet panel closed ${theme}`, async ({ page }, info) => {
    test.skip(info.project.name !== "chromium-desktop");
    await page.setViewportSize({ width: 1180, height: 820 });
    await page.goto("/ro/sg");
    await capture(page, {
      screen: "shell-sg",
      state: "panou-inchis",
      variant: "tableta",
      theme,
      ready: "h1",
    });
  });

  test(`@visual tablet drawer ${theme}`, async ({ page }, info) => {
    test.skip(info.project.name !== "chromium-desktop");
    await page.setViewportSize({ width: 1180, height: 820 });
    await page.goto("/ro/sg");
    await page.getByRole("button", { name: "Panoul de proiect" }).click();
    await page.getByRole("dialog").waitFor();
    await capture(page, {
      screen: "shell-sg",
      state: "sertar-panou",
      variant: "tableta",
      theme,
      ready: "[role=dialog]",
    });
  });

  test(`@visual phone loading ${theme}`, async ({ page }, info) => {
    test.skip(info.project.name !== "chromium-telefon");
    await page.goto("/ro/sg");
    await statusBar(page);
    await capture(page, {
      screen: "shell-sg",
      state: "incarcare",
      variant: "telefon",
      theme,
      ready: "h1",
    });
  });

  test(`@visual phone more ${theme}`, async ({ page }, info) => {
    test.skip(info.project.name !== "chromium-telefon");
    await page.goto("/ro/sg");
    await statusBar(page);
    await page.getByRole("button", { name: "Mai multe" }).click();
    await page.getByRole("dialog").waitFor();
    await capture(page, {
      screen: "shell-sg",
      state: "mai-multe",
      variant: "telefon",
      theme,
      ready: "[role=dialog]",
    });
  });

  test(`@visual phone notifications ${theme}`, async ({ page }, info) => {
    test.skip(info.project.name !== "chromium-telefon");
    await page.goto("/ro/sg");
    await statusBar(page);
    await page.getByRole("button", { name: "Notificări" }).click();
    await page.getByRole("dialog").waitFor();
    await capture(page, {
      screen: "shell-sg",
      state: "notificari",
      variant: "telefon",
      theme,
      ready: "[role=dialog]",
    });
  });
}

test("@visual the shell paints", async ({ page }) => {
  await page.goto("/ro/sg");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
});
