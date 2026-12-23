import { queryOptions } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";
import { retryUnlessDecided, staleTime } from "./resources";
import { unwrap, type ApiClient } from "./unwrap";

/*
 * The reference data every screen shares (faculties, buildings, rooms, calendar, time grids), declared once so
 * the screens, the shell and the server prefetch use the same keys and the same freshness (ADR-0015 §1).
 * Each factory takes the client to call with: the browser client by default, the server client in a layout.
 */

export type { ApiClient };

export type RoomsParams = NonNullable<paths["/api/v1/rooms"]["get"]["parameters"]["query"]>;
export type SemestersParams = NonNullable<paths["/api/v1/semesters"]["get"]["parameters"]["query"]>;

export function facultiesQuery(client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["faculties"],
    queryFn: () => unwrap(client.GET("/api/v1/faculties")),
    staleTime: staleTime.reference,
  });
}

export function buildingsQuery(client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["buildings"],
    queryFn: () => unwrap(client.GET("/api/v1/buildings")),
    staleTime: staleTime.reference,
  });
}

export function roomsQuery(params: RoomsParams = {}, client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["rooms", params],
    queryFn: () => unwrap(client.GET("/api/v1/rooms", { params: { query: params } })),
    staleTime: staleTime.reference,
  });
}

export function roomFeaturesQuery(client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["room-features"],
    queryFn: () => unwrap(client.GET("/api/v1/room-features")),
    staleTime: staleTime.reference,
  });
}

export function academicYearsQuery(client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["academic-years"],
    queryFn: () => unwrap(client.GET("/api/v1/academic-years")),
    staleTime: staleTime.calendar,
  });
}

export function semestersQuery(params: SemestersParams = {}, client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["semesters", params],
    queryFn: () => unwrap(client.GET("/api/v1/semesters", { params: { query: params } })),
    staleTime: staleTime.calendar,
  });
}

export function timeGridsQuery(client: ApiClient = api) {
  return queryOptions({
    retry: retryUnlessDecided,
    queryKey: ["time-grids"],
    queryFn: () => unwrap(client.GET("/api/v1/time-grids")),
    staleTime: staleTime.reference,
  });
}
