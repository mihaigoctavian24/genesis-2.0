import { queryOptions } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { retryUnlessDecided, staleTime } from "./resources";
import { unwrap, type ApiClient } from "./unwrap";

/*
 * The aggregates screens share: one request per dashboard-like screen (ADR-0015 §3). The command centre (E1), the
 * faculty workshop (A1) and the onboarding (A7.1) read them; the shell's project panel reads the same dashboard
 * from the cache instead of asking for its own.
 */

/** The command-centre aggregate; `"current"` is the semester in progress, or the next one. */
export function dashboardQuery(semester = "current", client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["dashboard", semester],
    queryFn: () =>
      unwrap(
        client.GET("/api/v1/semesters/{id}/dashboard", { params: { path: { id: semester } } }),
      ),
    staleTime: staleTime.dashboard,
  });
}

/** A faculty's onboarding checklist for a semester. */
export function checklistQuery(facultyId: string, semester = "current", client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["checklist", facultyId, semester],
    queryFn: () =>
      unwrap(
        client.GET("/api/v1/faculties/{id}/checklist", {
          params: { path: { id: facultyId }, query: { semester } },
        }),
      ),
    staleTime: staleTime.checklist,
  });
}
