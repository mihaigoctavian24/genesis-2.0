import { expect, type Page } from "@playwright/test";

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
