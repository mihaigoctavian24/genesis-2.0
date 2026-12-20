import {
  CacheFirst,
  ExpirationPlugin,
  NetworkOnly,
  StaleWhileRevalidate,
  type RuntimeCaching,
} from "serwist";

export interface RuntimeCachingOrigins {
  /** Origin of the Genesis API (`NEXT_PUBLIC_API_BASE_URL`). */
  apiOrigin?: string | undefined;
  /** Origin of Supabase Auth (`NEXT_PUBLIC_SUPABASE_URL`). */
  supabaseOrigin?: string | undefined;
}

/**
 * True for requests the service worker must never answer from a cache: the API and Supabase (their responses
 * carry the user's data and will be authorised with a bearer token), any other cross-origin request, and every
 * same-origin request that is not a static, content-hashed or public asset (documents, RSC payloads, route
 * handlers). Navigations that fail offline still fall back to the precached offline page.
 */
export function isNetworkOnly(
  url: URL,
  selfOrigin: string,
  origins: RuntimeCachingOrigins,
): boolean {
  if (url.origin === origins.apiOrigin || url.origin === origins.supabaseOrigin) {
    return true;
  }
  if (url.origin !== selfOrigin) {
    return true;
  }
  return staticAssetKind(url) === undefined;
}

type StaticAssetKind = "next-static" | "font" | "image" | "style";

/** Classifies same-origin static assets that are safe to cache: they hold no user data. */
export function staticAssetKind(url: URL): StaticAssetKind | undefined {
  const path = url.pathname;
  if (path.startsWith("/_next/static/")) {
    return "next-static";
  }
  if (path.startsWith("/_next/") || path.startsWith("/api/")) {
    return undefined;
  }
  if (/\.(?:woff2?|ttf|otf|eot)$/i.test(path)) {
    return "font";
  }
  if (/\.(?:png|jpe?g|gif|svg|ico|webp|avif)$/i.test(path)) {
    return "image";
  }
  if (/\.css$/i.test(path)) {
    return "style";
  }
  return undefined;
}

/** Runtime caching rules of the service worker; the first matching rule wins. */
export function runtimeCaching(
  selfOrigin: string,
  origins: RuntimeCachingOrigins,
): RuntimeCaching[] {
  const expiration = (maxEntries: number, maxAgeSeconds: number) =>
    new ExpirationPlugin({ maxEntries, maxAgeSeconds, maxAgeFrom: "last-used" });

  return [
    {
      matcher: ({ url }) => isNetworkOnly(url, selfOrigin, origins),
      handler: new NetworkOnly(),
    },
    {
      // Content-hashed build output never changes under the same URL.
      matcher: ({ url }) => staticAssetKind(url) === "next-static",
      handler: new CacheFirst({
        cacheName: "next-static",
        plugins: [expiration(128, 30 * 86_400)],
      }),
    },
    {
      matcher: ({ url }) => staticAssetKind(url) === "font",
      handler: new CacheFirst({
        cacheName: "static-fonts",
        plugins: [expiration(16, 365 * 86_400)],
      }),
    },
    {
      matcher: ({ url }) => {
        const kind = staticAssetKind(url);
        return kind === "image" || kind === "style";
      },
      handler: new StaleWhileRevalidate({
        cacheName: "static-assets",
        plugins: [expiration(64, 30 * 86_400)],
      }),
    },
    {
      matcher: () => true,
      handler: new NetworkOnly(),
    },
  ];
}
