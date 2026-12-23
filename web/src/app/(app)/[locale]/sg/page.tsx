import { dehydrate, HydrationBoundary } from "@tanstack/react-query";
import { preload } from "react-dom";
import { setRequestLocale } from "next-intl/server";
import { connection } from "next/server";
import { Dashboard } from "@/components/screens/e1/Dashboard";
import { createServerApi, serverQueryClient } from "@/lib/api/server";
import { dashboardQuery } from "@/lib/query/aggregates";

/**
 * The command centre (E1). The aggregate of the semester is read once on the server (the layout asks for the same
 * query on the same client, so they share the request) and handed to the browser dehydrated, which therefore makes no
 * request for data before the first interaction (D-16, SRS-NFR-PRF-12).
 */
export default async function SgHomePage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = await params;
  setRequestLocale(locale);
  // The aggregate is this person's data: it renders per request, never at build time (like the layout around it).
  await connection();
  // The building is the largest thing on the screen (the LCP element): ask for it with the document, not after the script.
  preload("/images/e1/palat-640.webp", {
    as: "image",
    fetchPriority: "high",
    imageSrcSet: "/images/e1/palat-640.webp 640w, /images/e1/palat.webp 1682w",
    imageSizes: "(max-width: 767px) 358px, 841px",
  });
  const queryClient = serverQueryClient();
  await queryClient.prefetchQuery(dashboardQuery("current", createServerApi()));
  return (
    <HydrationBoundary state={dehydrate(queryClient)}>
      <Dashboard />
    </HydrationBoundary>
  );
}
