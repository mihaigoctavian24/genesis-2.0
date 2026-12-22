import type { Page } from "@playwright/test";
import { forEachLocale, message } from "./support/locales";
import { expect, test } from "./support/session";
import { expectRegionPersists } from "./support/shell";

/*
 * The persistent shell of the general secretariat (plan 06-08): moving between two screens of the segment keeps
 * the rail, the project panel and the common header as the very same DOM nodes, animates only the main frame, and
 * keeps the state of the panel. Every address under /sg that has no screen yet renders the segment's not-found
 * screen inside the shell, so two routes exist to move between before the screens do.
 */

const isPhone = (name: string) => name.includes("telefon");

/**
 * Clicks a zone of the rail. The pointer's own transitions (the lift on hover, the sink and the release of a press,
 * the name tip) are part of the click, so they are let to settle before the click and after it; a navigation
 * itself changes the lit zone instantly and starts no animation on the rail, which is what the check afterwards
 * looks for (a CSS animation, such as an entrance, is never waited out).
 */
async function openRail(page: Page, locale: "ro" | "en", zone: string) {
  const rail = page.getByRole("navigation", { name: message(locale, "Shell.nav.rail") });
  const link = rail.getByRole("link", {
    name: message(locale, `Shell.zones.${zone}`),
    exact: true,
  });
  const running = () =>
    rail.evaluate(
      (node) =>
        node
          .getAnimations({ subtree: true })
          .filter((animation) => animation instanceof CSSTransition).length,
    );
  await link.hover();
  await expect.poll(running).toBe(0);
  await link.click();
  await expect.poll(running).toBe(0);
}

forEachLocale((locale) => {
  test.describe(`[${locale}] shell SG`, () => {
    test(`[${locale}] the rail and the panel survive a navigation and only the screen changes`, async ({
      page,
    }, info) => {
      test.skip(isPhone(info.project.name), "the rail is a desktop and tablet region");
      await page.goto(`/${locale}/sg`);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();

      await expectRegionPersists(page, '[data-shell-region="rail"]', async () => {
        await openRail(page, locale, "resources");
        await expect(page).toHaveURL(new RegExp(`/${locale}/sg/resurse$`));
        await expect(page.getByRole("heading", { level: 1 })).toHaveText(
          message(locale, "Shell.notFound.title"),
        );
      });
      await expectRegionPersists(page, '[data-shell-region="bell"]', async () => {
        await page.goBack();
        await expect(page).toHaveURL(new RegExp(`/${locale}/sg$`));
      });
    });

    test(`[${locale}] a folded panel stays folded across screens and reloads`, async ({
      page,
    }, info) => {
      test.skip(
        isPhone(info.project.name) || (page.viewportSize()?.width ?? 0) < 1280,
        "the panel is a column from 1280 px",
      );
      await page.goto(`/${locale}/sg`);
      const panel = page.locator('[data-shell-region="panel"]');
      await expect(panel).toBeVisible();
      await page.getByRole("button", { name: message(locale, "Shell.panel.collapse") }).click();
      await expect(panel).toHaveAttribute("data-collapsed", "");
      // Let the fold itself finish, so only what a navigation starts is looked for.
      await expect.poll(() => panel.evaluate((node) => node.getAnimations().length)).toBe(0);

      // A folded panel is not visible, so the node is tagged by hand instead of through `expectRegionPersists`.
      await panel.evaluate((node) => {
        (node as HTMLElement).dataset.persistTag = "kept";
      });
      await openRail(page, locale, "resources");
      await expect(page).toHaveURL(new RegExp(`/${locale}/sg/resurse$`));
      await expect(
        page.locator('[data-shell-region="panel"][data-persist-tag="kept"]'),
      ).toHaveCount(1);
      await expect(panel).toHaveAttribute("data-collapsed", "");

      await page.reload();
      await expect(page.locator('[data-shell-region="panel"]')).toHaveAttribute(
        "data-collapsed",
        "",
      );
      // The zone that owns the panel opens it again.
      await page
        .getByRole("link", { name: message(locale, "Shell.zones.dashboard"), exact: true })
        .first()
        .click();
      await expect(page.locator('[data-shell-region="panel"]')).not.toHaveAttribute(
        "data-collapsed",
        "",
      );
    });

    test(`[${locale}] the bell opens the notifications drawer with the empty state`, async ({
      page,
    }, info) => {
      test.skip(isPhone(info.project.name), "the phone opens it from the tab bar");
      await page.goto(`/${locale}/sg`);
      await page
        .getByRole("button", { name: message(locale, "Shell.header.notifications") })
        .click();
      const dialog = page.getByRole("dialog", {
        name: message(locale, "Shell.notifications.title"),
      });
      await expect(dialog).toBeVisible();
      await expect(
        dialog.getByText(message(locale, "Shell.notifications.empty")).first(),
      ).toBeVisible();
      await page.keyboard.press("Escape");
      await expect(dialog).toBeHidden();
    });

    test(`[${locale}] the phone has the tab bar and the More drawer`, async ({ page }, info) => {
      test.skip(!isPhone(info.project.name), "a phone only");
      await page.goto(`/${locale}/sg`);
      const tabs = page.getByRole("navigation", { name: message(locale, "Shell.nav.tabs") });
      await expect(tabs).toBeVisible();
      await expect(page.locator('[data-shell-region="rail"]')).toBeHidden();
      await tabs.getByRole("button", { name: message(locale, "Shell.tabs.more") }).click();
      const drawer = page.getByRole("dialog", { name: message(locale, "Shell.more.title") });
      await expect(drawer).toBeVisible();
      await expect(
        drawer.getByRole("link", { name: new RegExp(message(locale, "Shell.more.settings")) }),
      ).toHaveAttribute("href", `/${locale}/setari`);
      await page.keyboard.press("Escape");
      await expect(drawer).toBeHidden();
    });

    test(`[${locale}] the tablet opens the panel in a drawer`, async ({ page }, info) => {
      test.skip(isPhone(info.project.name), "a desktop browser at tablet width");
      await page.setViewportSize({ width: 1180, height: 820 });
      await page.goto(`/${locale}/sg`);
      await expect(page.locator('[data-shell-region="panel"]')).toBeHidden();
      await page.getByRole("button", { name: message(locale, "Shell.header.panel") }).click();
      const drawer = page.getByRole("dialog", { name: message(locale, "Shell.nav.panel") });
      await expect(drawer).toBeVisible();
      await page.keyboard.press("Escape");
      await expect(drawer).toBeHidden();
    });
  });
});
