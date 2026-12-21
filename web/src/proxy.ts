import createMiddleware from "next-intl/middleware";
import { NextResponse, type NextRequest } from "next/server";
import { routing } from "@/i18n/routing";
import { buildCspReportOnly, CSP_HEADER, originOf } from "@/lib/security/csp";
import { isLoginPath, isPublicPath, localeOfPath, safeNext } from "@/lib/auth/paths";
import { createProxySupabase } from "@/lib/supabase/proxy";

const handleI18n = createMiddleware(routing);

const reportOnlyPolicy = buildCspReportOnly({
  apiOrigin: originOf(process.env.NEXT_PUBLIC_API_BASE_URL),
  supabaseOrigin: originOf(process.env.NEXT_PUBLIC_SUPABASE_URL),
});

function withSecurityHeaders(response: NextResponse): NextResponse {
  response.headers.set(CSP_HEADER, reportOnlyPolicy);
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

  const response = session.applyTo(handleI18n(request));
  const isRedirect = response.status >= 300 && response.status < 400;
  if (isRedirect) {
    return withSecurityHeaders(response);
  }

  const { pathname, search, searchParams } = request.nextUrl;
  const locale = localeOfPath(pathname);
  const signedIn = Boolean(data?.claims);

  // A signed-in visitor has nothing to do on sign-in, except the second-factor step of an aal1 session.
  if (signedIn && isLoginPath(pathname) && searchParams.get("step") !== "mfa") {
    const target = new URL(safeNext(searchParams.get("next") ?? undefined, locale), request.url);
    return withSecurityHeaders(session.applyTo(redirectTo(target)));
  }

  if (signedIn || isPublicPath(pathname)) {
    return withSecurityHeaders(response);
  }

  const login = request.nextUrl.clone();
  login.pathname = `/${locale}/login`;
  login.search = "";
  login.searchParams.set("next", `${pathname}${search}`);
  return withSecurityHeaders(session.applyTo(redirectTo(login)));
}

export const config = {
  // Static files are skipped by their extension in the last segment only, so a path such as `/ro/users/ana.pop`
  // still gets the session refresh, the sign-in redirect and the locale handling.
  matcher: [
    "/((?!_next/|csp-report$|serwist/|manifest\\.webmanifest$|icons/|images/|.*\\.(?:ico|png|jpe?g|webp|avif|svg|txt|xml|js|map|css|woff2?)$).*)",
  ],
};
