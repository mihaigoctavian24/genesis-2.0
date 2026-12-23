import { expect, type Page } from "@playwright/test";
import { message } from "./locales";

/**
 * The persistent shell (rail, project panel, common header) lives in a shared layout and is never remounted or
 * animated when the person moves between two screens of the same role. Shell and screen specs call this with the
 * selector of a shell region and a function that navigates (a click on a rail item, `page.goBack()`...): the region
 * must be the very same DOM node afterwards, and nothing inside it may be animating.
 *
 * `page.goto` is a full load and always replaces the node, so navigate with the app's own links.
 */
export async function expectRegionPersists(
  page: Page,
  selector: string,
  navigate: () => Promise<void>,
): Promise<void> {
  const region = page.locator(selector).first();
  await expect(region).toBeVisible();
  const tag = `persist-${Math.random().toString(36).slice(2)}`;
  await region.evaluate((node, value) => {
    (node as HTMLElement).dataset.persistTag = value;
  }, tag);

  await navigate();

  const survivor = page.locator(`${selector}[data-persist-tag="${tag}"]`).first();
  await expect(survivor, `${selector} was replaced by the navigation`).toBeVisible();
  // Give an entrance that wrongly started on the region time to show up before looking for it.
  await page.waitForTimeout(100);
  const running = await survivor.evaluate((node) =>
    node
      .getAnimations({ subtree: true })
      .filter((animation) => animation.playState === "running")
      .map((animation) => animation.id || animation.constructor.name),
  );
  expect(running, `${selector} is animating after the navigation`).toEqual([]);
}

/**
 * Clicks a zone of the rail. The pointer's own transitions (the lift on hover, the sink and the release of a press,
 * the name tip) are part of the click, so they are let to settle before the click and after it; a navigation
 * itself changes the lit zone instantly and starts no animation on the rail, which is what the check afterwards
 * looks for (a CSS animation, such as an entrance, is never waited out).
 */
export async function openRail(page: Page, locale: "ro" | "en", zone: string) {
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
