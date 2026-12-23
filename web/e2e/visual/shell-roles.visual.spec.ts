import { expect, test } from "../support/session";
import { capture, statusBar, type CaptureTheme } from "./capture";

/*
 * The 1:1 pairs of the SF and admin shells (plan 06-09): the page at the size of its Pencil frame, light and dark,
 * written to GENESIS_1LA1_DIR next to the Pencil exports. One folder per screen: run it once with the folder of
 * `shell-sf` and `-g @sf` (fixture user `sf`), once with the folder of `shell-admin` and `-g @admin`:
 *   GENESIS_1LA1_DIR=... FIXTURE_SUPABASE_PORT=... npx playwright test e2e/visual/shell-roles.visual.spec.ts \
 *     --project=chromium-desktop --project=chromium-telefon -g @sf
 * Motion is switched off so the frame is at rest; on a phone the 46 px of the frames' status bar come back.
 */

test.use({ deviceScaleFactor: 2, reducedMotion: "reduce" });
test.skip(!process.env.GENESIS_1LA1_DIR, "set GENESIS_1LA1_DIR to capture");

const THEMES: CaptureTheme[] = ["light", "dark"];
const desktopOnly = (name: string) => name !== "chromium-desktop";
const phoneOnly = (name: string) => name !== "chromium-telefon";

test.describe("@sf shell SF", () => {
  test.use({ fixtureUser: "sf" });

  for (const theme of THEMES) {
    test(`@visual desktop loading ${theme}`, async ({ page }, info) => {
      test.skip(desktopOnly(info.project.name));
      await page.goto("/ro/f/IM");
      await capture(page, {
        screen: "shell-sf",
        state: "incarcare",
        variant: "desktop",
        theme,
        ready: "h1",
      });
    });

    test(`@visual desktop account menu ${theme}`, async ({ page }, info) => {
      test.skip(desktopOnly(info.project.name));
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.goto("/ro/f/IM");
      await page.waitForLoadState("networkidle");
      await page.locator('[data-shell-region="panel"] [data-shell-region="account"]').click();
      await page.getByRole("dialog").waitFor();
      await capture(page, {
        screen: "shell-sf",
        state: "meniul-contului",
        variant: "desktop",
        theme,
        ready: "[role=dialog]",
      });
    });

    test(`@visual desktop panel folded ${theme}`, async ({ page }, info) => {
      test.skip(desktopOnly(info.project.name));
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.goto("/ro/f/IM");
      await page.getByRole("button", { name: "Strânge panoul" }).click();
      await expect(page.locator('[data-shell-region="panel"]')).toHaveAttribute(
        "data-collapsed",
        "",
      );
      await capture(page, {
        screen: "shell-sf",
        state: "panou-strans",
        variant: "desktop",
        theme,
        ready: "h1",
      });
    });

    test(`@visual desktop rail hover ${theme}`, async ({ page }, info) => {
      test.skip(desktopOnly(info.project.name));
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.goto("/ro/f/IM");
      await page.waitForLoadState("networkidle");
      await page
        .getByRole("navigation", { name: "Zonele aplicației" })
        .getByRole("link", { name: "Date", exact: true })
        .hover();
      await capture(page, {
        screen: "shell-sf",
        state: "hover-zona",
        variant: "desktop",
        theme,
        ready: "h1",
      });
    });

    test(`@visual desktop notifications ${theme}`, async ({ page }, info) => {
      test.skip(desktopOnly(info.project.name));
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.goto("/ro/f/IM");
      await page.waitForLoadState("networkidle");
      await page.getByRole("button", { name: "Notificări" }).click();
      await page.getByRole("dialog").waitFor();
      await capture(page, {
        screen: "shell-sf",
        state: "notificari",
        variant: "desktop",
        theme,
        ready: "[role=dialog]",
      });
    });

    test(`@visual desktop no permissions ${theme}`, async ({ page }, info) => {
      test.skip(desktopOnly(info.project.name));
      await page.goto("/ro/sg");
      await capture(page, {
        screen: "shell-sf",
        state: "fara-permisiuni",
        variant: "desktop",
        theme,
        ready: "h1",
      });
    });

    test(`@visual phone loading ${theme}`, async ({ page }, info) => {
      test.skip(phoneOnly(info.project.name));
      await page.goto("/ro/f/IM");
      await statusBar(page);
      await capture(page, {
        screen: "shell-sf",
        state: "incarcare",
        variant: "telefon",
        theme,
        ready: "h1",
      });
    });

    test(`@visual phone more ${theme}`, async ({ page }, info) => {
      test.skip(phoneOnly(info.project.name));
      await page.goto("/ro/f/IM");
      await statusBar(page);
      await page.getByRole("button", { name: "Mai multe" }).click();
      await page.getByRole("dialog").waitFor();
      await capture(page, {
        screen: "shell-sf",
        state: "mai-multe",
        variant: "telefon",
        theme,
        ready: "[role=dialog]",
      });
    });

    test(`@visual phone no permissions ${theme}`, async ({ page }, info) => {
      test.skip(phoneOnly(info.project.name));
      await page.goto("/ro/sg");
      await statusBar(page);
      await capture(page, {
        screen: "shell-sf",
        state: "fara-permisiuni",
        variant: "telefon",
        theme,
        ready: "h1",
      });
    });
  }
});

test.describe("@admin shell admin", () => {
  test.use({ fixtureUser: "admin" });

  for (const theme of THEMES) {
    test(`@visual desktop loading ${theme}`, async ({ page }, info) => {
      test.skip(desktopOnly(info.project.name));
      await page.goto("/ro/admin/utilizatori");
      await capture(page, {
        screen: "shell-admin",
        state: "incarcare",
        variant: "desktop",
        theme,
        ready: "h1",
      });
    });

    test(`@visual phone loading ${theme}`, async ({ page }, info) => {
      test.skip(phoneOnly(info.project.name));
      await page.goto("/ro/admin/utilizatori");
      await statusBar(page);
      await capture(page, {
        screen: "shell-admin",
        state: "incarcare",
        variant: "telefon",
        theme,
        ready: "h1",
      });
    });

    test(`@visual phone more ${theme}`, async ({ page }, info) => {
      test.skip(phoneOnly(info.project.name));
      await page.goto("/ro/admin/utilizatori");
      await statusBar(page);
      await page.getByRole("button", { name: "Mai multe" }).click();
      await page.getByRole("dialog").waitFor();
      await capture(page, {
        screen: "shell-admin",
        state: "mai-multe",
        variant: "telefon",
        theme,
        ready: "[role=dialog]",
      });
    });
  }
});
