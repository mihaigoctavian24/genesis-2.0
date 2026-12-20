/// <reference lib="webworker" />
import type { PrecacheEntry, SerwistGlobalConfig } from "serwist";
import { Serwist } from "serwist";
import { locales } from "@/i18n/locales";
import { offlineLocaleOf, offlinePage } from "@/lib/pwa/offline";
import { runtimeCaching } from "@/lib/pwa/runtime-caching";
import { originOf } from "@/lib/security/csp";

declare global {
  interface WorkerGlobalScope extends SerwistGlobalConfig {
    __SW_MANIFEST: (PrecacheEntry | string)[] | undefined;
  }
}

declare const self: ServiceWorkerGlobalScope;

const serwist = new Serwist({
  precacheEntries: self.__SW_MANIFEST,
  skipWaiting: true,
  clientsClaim: true,
  navigationPreload: true,
  // Not Serwist's defaultCache: it caches cross-origin GETs (the API, Supabase Auth) and same-origin pages.
  runtimeCaching: runtimeCaching(self.location.origin, {
    // Inlined at build time by the esbuild `define` in src/app/serwist/[path]/route.ts.
    apiOrigin: originOf(process.env.NEXT_PUBLIC_API_BASE_URL),
    supabaseOrigin: originOf(process.env.NEXT_PUBLIC_SUPABASE_URL),
  }),
  fallbacks: {
    entries: locales.map((locale) => ({
      url: offlinePage(locale),
      matcher({ request }: { request: Request }) {
        return (
          request.destination === "document" && offlineLocaleOf(new URL(request.url)) === locale
        );
      },
    })),
  },
});

serwist.addEventListeners();
