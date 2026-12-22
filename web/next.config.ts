import type { NextConfig } from "next";
import { withSerwist } from "@serwist/turbopack";
import createNextIntlPlugin from "next-intl/plugin";
import { buildEnforcedCsp } from "./src/lib/security/csp";

// Messages are compiled at build time, so the browser does not ship the ICU message parser.
const withNextIntl = createNextIntlPlugin({
  requestConfig: "./src/i18n/request.ts",
  experimental: {
    messages: { path: "./messages", format: "json", locales: "infer", precompile: true },
  },
});

const securityHeaders = [
  // No `preload` until the university domain is decided (Phase 14): preload lists are hard to leave.
  { key: "Strict-Transport-Security", value: "max-age=63072000; includeSubDomains" },
  // Framing is denied by enforced headers; the Report-Only CSP does not stop anything.
  { key: "X-Frame-Options", value: "DENY" },
  {
    key: "Content-Security-Policy",
    // Vercel deployments are always HTTPS; local and CI servers are plain HTTP.
    value: buildEnforcedCsp({ upgradeInsecureRequests: process.env.VERCEL === "1" }),
  },
  { key: "X-Content-Type-Options", value: "nosniff" },
  { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
  { key: "Permissions-Policy", value: "camera=(), microphone=(), geolocation=(), payment=()" },
  { key: "Cross-Origin-Opener-Policy", value: "same-origin" },
];

const nextConfig: NextConfig = {
  output: "standalone",
  reactCompiler: true,
  cacheComponents: true,
  poweredByHeader: false,
  images: {
    // The sign-in cover is a 5632 px master; phones crop it tall, so they need the large widths too.
    formats: ["image/avif", "image/webp"],
    qualities: [72],
    deviceSizes: [640, 828, 1080, 1440, 1920, 2560, 3840],
  },
  async headers() {
    return [{ source: "/:path*", headers: securityHeaders }];
  },
};

export default withSerwist(withNextIntl(nextConfig));
