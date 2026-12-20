import { randomUUID } from "node:crypto";
import { createSerwistRoute } from "@serwist/turbopack";
import { cacheLife } from "next/cache";
import { offlinePages } from "@/lib/pwa/offline";

// A new revision on every build, so the precached offline pages follow each deploy's HTML and hashed assets.
const revision = process.env.VERCEL_GIT_COMMIT_SHA ?? process.env.GITHUB_SHA ?? randomUUID();

const serwist = createSerwistRoute({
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
});

export const generateStaticParams = serwist.generateStaticParams;

// With Cache Components the route-segment `dynamic = "force-static"` that Serwist exports is ignored, so the
// worker would be bundled at request time from sources the deployed server does not have. The cached helper
// makes the build prerender every worker file instead.
async function workerFile(path: string) {
  "use cache";
  cacheLife("max");
  const response = await serwist.GET(new Request(`http://localhost/serwist/${path}`), {
    params: Promise.resolve({ path }),
  });
  return {
    body: await response.text(),
    contentType: response.headers.get("Content-Type") ?? "text/plain",
  };
}

export async function GET(_request: Request, { params }: { params: Promise<{ path: string }> }) {
  const { path } = await params;
  const file = await workerFile(path);
  return new Response(file.body, {
    headers: { "Content-Type": file.contentType, "Service-Worker-Allowed": "/" },
  });
}
