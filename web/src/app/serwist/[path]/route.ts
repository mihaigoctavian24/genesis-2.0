import { randomUUID } from "node:crypto";
import { createSerwistRoute } from "@serwist/turbopack";
import { offlinePages } from "@/lib/pwa/offline";

// A new revision on every build, so the precached offline pages follow each deploy's HTML and hashed assets.
const revision = process.env.VERCEL_GIT_COMMIT_SHA ?? process.env.GITHUB_SHA ?? randomUUID();

export const { dynamic, dynamicParams, revalidate, generateStaticParams, GET } = createSerwistRoute(
  {
    swSrc: "src/app/sw.ts",
    useNativeEsbuild: true,
    additionalPrecacheEntries: offlinePages.map((url) => ({ url, revision })),
    esbuildOptions: {
      define: {
        "process.env.NEXT_PUBLIC_API_BASE_URL": JSON.stringify(
          process.env.NEXT_PUBLIC_API_BASE_URL ?? "",
        ),
        "process.env.NEXT_PUBLIC_SUPABASE_URL": JSON.stringify(
          process.env.NEXT_PUBLIC_SUPABASE_URL ?? "",
        ),
      },
    },
  },
);
