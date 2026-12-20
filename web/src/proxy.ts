import createMiddleware from "next-intl/middleware";
import type { NextRequest } from "next/server";
import { routing } from "@/i18n/routing";
import { buildCspReportOnly, CSP_HEADER, originOf } from "@/lib/security/csp";

const handleI18n = createMiddleware(routing);

const reportOnlyPolicy = buildCspReportOnly({
  apiOrigin: originOf(process.env.NEXT_PUBLIC_API_BASE_URL),
  supabaseOrigin: originOf(process.env.NEXT_PUBLIC_SUPABASE_URL),
});

export function proxy(request: NextRequest) {
  const response = handleI18n(request);
  response.headers.set(CSP_HEADER, reportOnlyPolicy);
  response.headers.set("Reporting-Endpoints", 'csp="/csp-report"');
  return response;
}

export const config = {
  matcher: ["/((?!_next|csp-report|serwist|manifest\\.webmanifest|icons|.*\\..*).*)"],
};
