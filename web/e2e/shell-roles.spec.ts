import { forEachLocale, message } from "./support/locales";
import { expect, test } from "./support/session";
import { expectRegionPersists, openRail } from "./support/shell";

/*
 * The shells of the faculty secretariat and of the administrator, the account menu with the role switcher and the
 * "no permissions" state (plan 06-09). Moving inside a role keeps the rail, the bell and the panel as the very same
 * DOM nodes and animates none of them; switching the role may rebuild the shell, so it is not held to that.
 */

const isPhone = (name: string) => name.includes("telefon");

forEachLocale((locale) => {
  test.describe(`[${locale}] shell SF`, () => {
    test.use({ fixtureUser: "sf" });

    test(`[${locale}] the rail and the bell survive a navigation inside the faculty`, async ({
      page,
    }, info) => {
      test.skip(isPhone(info.project.name), "the rail is a desktop and tablet region");
      await page.goto(`/${locale}/f/IM`);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();

      await expectRegionPersists(page, '[data-shell-region="rail"]', async () => {
        await openRail(page, locale, "data");
        await expect(page).toHaveURL(new RegExp(`/${locale}/f/IM/onboarding$`));
        await expect(page.getByRole("heading", { level: 1 })).toHaveText(
          message(locale, "Shell.notFound.title"),
        );
      });
      await expectRegionPersists(page, '[data-shell-region="bell"]', async () => {
        await page.getByRole("link", { name: message(locale, "Shell.notFound.home") }).click();
        await expect(page).toHaveURL(new RegExp(`/${locale}/f/IM$`));
      });
    });

    test(`[${locale}] the panel is the faculty's: the person, the faculty and the workshop`, async ({
      page,
    }, info) => {
      test.skip(
        isPhone(info.project.name) || (page.viewportSize()?.width ?? 0) < 1280,
        "the panel is a column from 1280 px",
      );
      await page.goto(`/${locale}/f/IM`);
      const panel = page.locator('[data-shell-region="panel"]');
      await expect(panel).toContainText("Ioana Marin");
      await expect(panel).toContainText(
        `${message(locale, "Shell.roles.faculty_secretariat")} · IM`,
      );
      await expect(
        panel.getByRole("link", { name: message(locale, "Shell.zones.workshop") }),
      ).toHaveAttribute("aria-current", "page");
    });

    test(`[${locale}] the name row opens the account menu; Escape closes it and returns the focus`, async ({
      page,
    }, info) => {
      test.skip(
        isPhone(info.project.name) || (page.viewportSize()?.width ?? 0) < 1280,
        "the panel is a column from 1280 px",
      );
      await page.goto(`/${locale}/f/IM`);
      const trigger = page.locator('[data-shell-region="panel"] [data-shell-region="account"]');
      await trigger.click();
      const menu = page.getByRole("dialog", { name: message(locale, "Shell.account.menu") });
      await expect(menu).toBeVisible();
      await expect(menu).toContainText("sf@ura.example");
      await expect(
        menu.getByRole("link", { name: new RegExp(message(locale, "Shell.account.settings")) }),
      ).toHaveAttribute("href", `/${locale}/setari`);
      // One role: no switcher.
      await expect(menu.getByRole("group")).toHaveCount(0);
      await page.keyboard.press("Escape");
      await expect(menu).toBeHidden();
      await expect(trigger).toBeFocused();
    });

    test(`[${locale}] the phone opens the account rows from the avatar`, async ({ page }, info) => {
      test.skip(!isPhone(info.project.name), "a phone only");
      await page.goto(`/${locale}/f/IM`);
      await page.locator('[data-shell-region="avatar"]').click();
      const drawer = page.getByRole("dialog", { name: message(locale, "Shell.more.title") });
      await expect(drawer).toBeVisible();
      await expect(drawer).toContainText("sf@ura.example");
    });

    for (const [where, path] of [
      ["the general secretariat", `/${locale}/sg`],
      ["another faculty", `/${locale}/f/DR`],
      ["a faculty that does not exist", `/${locale}/f/XX`],
      ["the administrator", `/${locale}/admin/utilizatori`],
    ] as const) {
      test(`[${locale}] ${where} shows "no permissions" in the shell of the role: 200, no redirect`, async ({
        page,
      }, info) => {
        const response = await page.goto(path);
        expect(response?.status()).toBe(200);
        expect(response?.request().redirectedFrom()).toBeNull();
        await expect(page).toHaveURL(new RegExp(`${path}$`));
        await expect(
          page.getByRole("heading", { name: message(locale, "Shell.noPermission.title") }),
        ).toBeVisible();
        if (!isPhone(info.project.name)) {
          // The shell is the person's own: the workshop zone of the faculty is in its rail.
          await expect(
            page
              .getByRole("navigation", { name: message(locale, "Shell.nav.rail") })
              .getByRole("link", { name: message(locale, "Shell.zones.workshop"), exact: true }),
          ).toBeVisible();
        }
        await expect(
          page.getByRole("link", {
            name: message(locale, "Shell.noPermission.home").replace(
              "{zone}",
              message(locale, "Shell.zones.workshop"),
            ),
          }),
        ).toHaveAttribute("href", `/${locale}/f/IM`);
      });
    }
  });

  test.describe(`[${locale}] shell admin`, () => {
    test.use({ fixtureUser: "admin" });

    test(`[${locale}] the rail survives a navigation and the portrait opens the account menu`, async ({
      page,
    }, info) => {
      test.skip(isPhone(info.project.name), "the rail is a desktop and tablet region");
      await page.goto(`/${locale}/admin/utilizatori`);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
      await expect(page.locator('[data-shell-region="panel"]')).toHaveCount(0);

      await page.goto(`/${locale}/admin/inexistent`);
      await expect(page.getByRole("heading", { level: 1 })).toHaveText(
        message(locale, "Shell.notFound.title"),
      );
      await expectRegionPersists(page, '[data-shell-region="rail"]', async () => {
        await page.getByRole("link", { name: message(locale, "Shell.notFound.home") }).click();
        await expect(page).toHaveURL(new RegExp(`/${locale}/admin/utilizatori$`));
      });

      await page.locator('[data-shell-region="account"]').click();
      const menu = page.getByRole("dialog", { name: message(locale, "Shell.account.menu") });
      await expect(menu).toContainText("admin@ura.example");
      await page.keyboard.press("Escape");
      await expect(menu).toBeHidden();
    });

    test(`[${locale}] the general secretariat shows "no permissions" in the admin's shell`, async ({
      page,
    }) => {
      const response = await page.goto(`/${locale}/sg`);
      expect(response?.status()).toBe(200);
      await expect(
        page.getByRole("heading", { name: message(locale, "Shell.noPermission.title") }),
      ).toBeVisible();
    });
  });

  test.describe(`[${locale}] person without a role`, () => {
    test.use({ fixtureUser: "norole" });

    test(`[${locale}] gets "no permissions" in a bare frame, leading to the account`, async ({
      page,
    }) => {
      const response = await page.goto(`/${locale}/admin/utilizatori`);
      expect(response?.status()).toBe(200);
      await expect(
        page.getByRole("heading", { name: message(locale, "Shell.noPermission.title") }),
      ).toBeVisible();
      await expect(page.locator('[data-shell-region="rail"]')).toHaveCount(0);
      await expect(
        page.getByRole("link", { name: message(locale, "Shell.noPermission.homeAccount") }),
      ).toHaveAttribute("href", `/${locale}`);
    });
  });

  test.describe(`[${locale}] two roles`, () => {
    test.use({ fixtureUser: "sg" });

    test(`[${locale}] the account menu switches from the general secretariat to the faculty`, async ({
      page,
      context,
    }, info) => {
      test.skip(
        isPhone(info.project.name) || (page.viewportSize()?.width ?? 0) < 1280,
        "the panel is a column from 1280 px",
      );
      await page.goto(`/${locale}/sg`);
      await page.locator('[data-shell-region="panel"] [data-shell-region="account"]').click();
      const menu = page.getByRole("dialog", { name: message(locale, "Shell.account.menu") });
      const group = menu.getByRole("group", { name: message(locale, "Shell.account.roles") });
      await expect(group.getByRole("button")).toHaveCount(2);
      await group
        .getByRole("button", {
          name: `${message(locale, "Shell.roles.faculty_secretariat")} · IM`,
        })
        .click();
      await expect(page).toHaveURL(new RegExp(`/${locale}/f/IM$`));
      // The shell is rebuilt for the other role: the faculty's takes the place of the one of the general secretariat
      // (which the router keeps hidden for a way back).
      const panel = page.locator('[data-shell-region="panel"]:visible');
      await expect(panel).toHaveCount(1);
      await expect(panel).toContainText(
        `${message(locale, "Shell.roles.faculty_secretariat")} · IM`,
      );
      const cookie = (await context.cookies()).find((entry) => entry.name === "active_role");
      expect(cookie?.value).toBe("faculty_secretariat%3AIM");
      expect(cookie?.sameSite).toBe("Lax");
    });
  });
});
