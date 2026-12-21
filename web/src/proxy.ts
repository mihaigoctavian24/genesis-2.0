import createMiddleware from "next-intl/middleware";
import { NextResponse, type NextRequest } from "next/server";
import { routing } from "@/i18n/routing";
import { buildCspReportOnly, CSP_HEADER, originOf } from "@/lib/security/csp";
import { isPublicPath, localeOfPath } from "@/lib/auth/paths";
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

/**
 * Locale routing, then the session refresh. This is not an authorization layer: it only sends a visitor without
 * verified claims to the sign-in page; the API decides what every caller may do.
 */
export async function proxy(request: NextRequest) {
  const response = handleI18n(request);
  const isRedirect = response.status >= 300 && response.status < 400;
  if (isRedirect) {
    return withSecurityHeaders(response);
  }

  const supabase = createProxySupabase(request, response);
  // Nothing between the client creation and getClaims(): it verifies the token and refreshes the cookies.
  const { data } = await supabase.auth.getClaims();

  const { pathname, search } = request.nextUrl;
  if (data?.claims || isPublicPath(pathname)) {
    return withSecurityHeaders(response);
  }

  const login = request.nextUrl.clone();
  login.pathname = `/${localeOfPath(pathname)}/login`;
  login.search = "";
  login.searchParams.set("next", `${pathname}${search}`);
  const redirect = NextResponse.redirect(login);
  for (const cookie of response.cookies.getAll()) {
    redirect.cookies.set(cookie);
  }
  redirect.headers.set("Cache-Control", "private, no-store");
  return withSecurityHeaders(redirect);
}

export const config = {
  matcher: ["/((?!_next|csp-report|serwist|manifest\\.webmanifest|icons|.*\\..*).*)"],
};
