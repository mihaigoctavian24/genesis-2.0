import createMiddleware from "next-intl/middleware";
import { NextResponse, type NextRequest } from "next/server";
import { routing } from "@/i18n/routing";
import {
  buildEnforcedAppCsp,
  buildStaticCsp,
  buildTrustedTypesProbe,
  CSP_ENFORCED_HEADER,
  CSP_REPORT_ONLY_HEADER,
  originOf,
} from "@/lib/security/csp";
import { staticScriptHashes } from "@/lib/security/static-csp";
import { isLoginPath, isPublicPath, localeOfPath, safeNext } from "@/lib/auth/paths";
import { createProxySupabase } from "@/lib/supabase/proxy";

const handleI18n = createMiddleware(routing);

const origins = {
  apiOrigin: originOf(process.env.NEXT_PUBLIC_API_BASE_URL),
  supabaseOrigin: originOf(process.env.NEXT_PUBLIC_SUPABASE_URL),
};
const trustedTypesProbe = buildTrustedTypesProbe();
// Vercel deployments are always HTTPS; local and CI servers are plain HTTP.
const upgradeInsecureRequests = process.env.VERCEL === "1";
const dev = process.env.NODE_ENV === "development";
/** A redirect has no body to run anything: it gets the strictest policy. */
const redirectPolicy = "default-src 'none'; frame-ancestors 'none'";

/** The enforced policy of a page (D-22): by hash for the prerendered pages, by nonce for the signed-in area. */
function pagePolicy(pathname: string, nonce: string | undefined): string {
  if (nonce === undefined) {
    return buildStaticCsp({
      ...origins,
      hashes: staticScriptHashes(pathname),
      dev,
      upgradeInsecureRequests,
    });
  }
  return buildEnforcedAppCsp({ ...origins, nonce, dev, upgradeInsecureRequests });
}

function withSecurityHeaders(response: NextResponse, policy: string): NextResponse {
  response.headers.set(CSP_ENFORCED_HEADER, policy);
  response.headers.set(CSP_REPORT_ONLY_HEADER, trustedTypesProbe);
  response.headers.set("Reporting-Endpoints", 'csp="/csp-report"');
  return response;
}

function redirectTo(url: URL): NextResponse {
  const redirect = NextResponse.redirect(url);
  redirect.headers.set("Cache-Control", "private, no-store");
  return redirect;
}

/**
 * The session refresh, then locale routing. This is not an authorization layer: it only sends a visitor without
 * verified claims to the sign-in page, and a signed-in one away from it; the API decides what every caller may do.
 * The refresh runs first so the locale handling forwards the refreshed cookies to this request's rendering.
 */
export async function proxy(request: NextRequest) {
  const session = createProxySupabase(request);
  // Nothing between the client creation and getClaims(): it verifies the token and refreshes the cookies.
  const { data } = await session.client.auth.getClaims();

  const { pathname, search, searchParams } = request.nextUrl;
  // The prerendered pages cannot carry a nonce; every other page is rendered per request and gets a fresh one.
  const isStatic = isPublicPath(pathname);
  const nonce = isStatic ? undefined : Buffer.from(crypto.randomUUID()).toString("base64");
  const policy = pagePolicy(pathname, nonce);
  if (nonce !== undefined) {
    // Set on the request before the locale handling, which forwards the request headers to the rendering.
    request.headers.set("x-nonce", nonce);
    request.headers.set(CSP_ENFORCED_HEADER, policy);
  }

  const response = session.applyTo(handleI18n(request));
  const isRedirect = response.status >= 300 && response.status < 400;
  if (isRedirect) {
    return withSecurityHeaders(response, redirectPolicy);
  }

  const locale = localeOfPath(pathname);
  const signedIn = Boolean(data?.claims);

  // A signed-in visitor has nothing to do on sign-in, except the second-factor step of an aal1 session.
  if (signedIn && isLoginPath(pathname) && searchParams.get("step") !== "mfa") {
    const target = new URL(safeNext(searchParams.get("next") ?? undefined, locale), request.url);
    return withSecurityHeaders(session.applyTo(redirectTo(target)), redirectPolicy);
  }

  if (signedIn || isStatic) {
    if (!isStatic) {
      // The document carries this request's nonce, so no shared cache may keep it.
      response.headers.set("Cache-Control", "private, no-store");
    }
    return withSecurityHeaders(response, policy);
  }

  const login = request.nextUrl.clone();
  login.pathname = `/${locale}/login`;
  login.search = "";
  login.searchParams.set("next", `${pathname}${search}`);
  return withSecurityHeaders(session.applyTo(redirectTo(login)), redirectPolicy);
}

export const config = {
  // Static files are skipped by their extension in the last segment only, so a path such as `/ro/users/ana.pop`
  // still gets the session refresh, the sign-in redirect and the locale handling.
  // Prefetch requests are left out: they must not mint a nonce that a cached response could then reuse.
  matcher: [
    {
      source:
        "/((?!_next/|csp-report$|serwist/|manifest\\.webmanifest$|icons/|images/|.*\\.(?:ico|png|jpe?g|webp|avif|svg|txt|xml|js|map|css|woff2?)$).*)",
      missing: [
        { type: "header", key: "next-router-prefetch" },
        { type: "header", key: "purpose", value: "prefetch" },
      ],
    },
  ],
};
