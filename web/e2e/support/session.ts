import { test as base, expect } from "@playwright/test";
import { sessionCookies, type FixtureUserName } from "../../scripts/fixtures/session-cookie.mjs";

export type FixtureUser = FixtureUserName | "anonymous";

/**
 * Playwright's `test` with the session of a test user in the browser context: `test.use({ fixtureUser: "sf" })`.
 * The default is `sg`; `anonymous` sends no session cookie. The cookie is signed with the key of the running
 * fixture stack, so it is only good for the fake Supabase.
 */
export const test = base.extend<{ fixtureUser: FixtureUser }>({
  fixtureUser: ["sg", { option: true }],
  context: async ({ context, fixtureUser, baseURL }, use) => {
    if (fixtureUser !== "anonymous") {
      await context.addCookies(
        sessionCookies({ user: fixtureUser }).map(([name, value]) => ({
          name,
          value,
          url: baseURL ?? "http://localhost:3000",
          sameSite: "Lax" as const,
        })),
      );
    }
    await use(context);
  },
});

export { expect };
