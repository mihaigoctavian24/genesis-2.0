// Lighthouse CI runs this before it loads each URL. The signed-in pages need the session cookie of a test user
// (minted against the key the fixture stack published), so the cookie is set on the browser here; the sign-in and
// offline pages are measured as an anonymous visitor, because a signed-in one is sent away from sign-in.
// FIXTURE_USER picks the test user (sg by default), FIXTURE_ACTIVE_ROLE the `active_role` cookie. The `theme` cookie
// (FIXTURE_THEME, light by default) pins the theme, so a runner or a machine in dark mode measures the same page as CI:
// the dark rail carries a 485 KB grain image that becomes the LCP element on a phone.

module.exports = async (browser, context) => {
    const { sessionCookies } = await import("./fixtures/session-cookie.mjs");
    const { isAnonymousPath, sessionCookieName } = await import("./fixtures/env.mjs");
    const url = new URL(context.url);
    const page = await browser.newPage();
    try {
        const name = sessionCookieName();
        const stale = (await page.cookies(url.origin)).filter(
            (cookie) => cookie.name === name || cookie.name.startsWith(`${name}.`),
        );
        if (stale.length > 0) {
            await page.deleteCookie(...stale);
        }
        if (isAnonymousPath(url.pathname)) {
            return;
        }
        const locale = url.pathname.split("/")[1] === "en" ? "en" : "ro";
        const cookies = sessionCookies({ user: process.env.FIXTURE_USER ?? "sg" }).map(
            ([cookieName, value]) => ({
                name: cookieName,
                value,
                url: url.origin,
                sameSite: "Lax",
            }),
        );
        cookies.push({
            name: "theme",
            value: process.env.FIXTURE_THEME ?? "light",
            url: url.origin,
            sameSite: "Lax",
        });
        cookies.push({ name: "NEXT_LOCALE", value: locale, url: url.origin, sameSite: "Lax" });
        if (process.env.FIXTURE_ACTIVE_ROLE) {
            cookies.push({
                name: "active_role",
                value: process.env.FIXTURE_ACTIVE_ROLE,
                url: url.origin,
                sameSite: "Lax",
            });
        }
        await page.setCookie(...cookies);
    } finally {
        await page.close();
    }
};
