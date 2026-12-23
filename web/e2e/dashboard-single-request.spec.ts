import { forEachLocale } from "./support/locales";
import { expect, test } from "./support/session";
import { apiPort } from "../scripts/fixtures/env.mjs";

/*
 * SRS-NFR-PRF-12 and D-16: the command centre is rendered on the server from the single aggregate
 * `GET /semesters/current/dashboard`; the browser makes no data request to the API before the first interaction.
 */

const API = `http://localhost:${apiPort()}`;
const DASHBOARD = "/api/v1/semesters/current/dashboard";

interface Entry {
  method: string;
  path: string;
  source: string | null;
}

test.describe.configure({ mode: "serial" });

forEachLocale((locale) => {
  test(`[${locale}] the server asks for the aggregate once and the browser asks for no data`, async ({
    page,
    request,
  }) => {
    await request.delete(`${API}/__log`);
    const fromBrowser: string[] = [];
    page.on("request", (candidate) => {
      if (new URL(candidate.url()).pathname.startsWith("/api/v1/")) {
        fromBrowser.push(candidate.url());
      }
    });

    await page.goto(`/${locale}/sg`);
    await expect(page.locator("[data-window]:visible").first()).toBeVisible();
    await page.waitForLoadState("networkidle");

    const log = (await (await request.get(`${API}/__log`)).json()) as Entry[];
    const aggregate = log.filter((entry) => entry.method === "GET" && entry.path === DASHBOARD);
    expect(aggregate).toHaveLength(1);
    expect(aggregate[0]?.source).toBe("ssr");
    expect(fromBrowser).toEqual([]);
    const toApi = log.filter((entry) => entry.source !== "ssr");
    expect(toApi).toEqual([]);
  });
});
