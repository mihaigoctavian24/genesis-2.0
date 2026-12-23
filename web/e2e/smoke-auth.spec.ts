import { forEachLocale } from "./support/locales";
import { expect, test } from "./support/session";

// The fixture session opens the signed-in area; without one the proxy sends the visitor to sign-in with the page
// asked for in `next`.
forEachLocale((locale) => {
  test.describe(`[${locale}] session`, () => {
    test(`[${locale}] a signed-in visitor stays on the home page`, async ({ page }) => {
      await page.goto(`/${locale}`);
      await expect(page).toHaveURL(new RegExp(`/${locale}/?$`));
      await expect(page.locator("main")).toBeVisible();
    });

    test.describe("anonymous", () => {
      test.use({ fixtureUser: "anonymous" });

      test(`[${locale}] a visitor without a session is sent to sign-in`, async ({ request }) => {
        const response = await request.get(`/${locale}`, { maxRedirects: 0 });
        expect(response.status()).toBe(307);
        const location = new URL(response.headers()["location"] ?? "", "http://localhost");
        expect(location.pathname).toBe(`/${locale}/login`);
        expect(location.searchParams.get("next")).toBe(`/${locale}`);
      });
    });
  });
});
