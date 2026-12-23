import type { FetchQueryOptions } from "@tanstack/react-query";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { dashboardQuery } from "@/lib/query/aggregates";
import { academicYearsQuery, buildingsQuery, roomsQuery } from "@/lib/query/reference";
import type { IconName } from "./icons";

/*
 * The zones of every role, as data (P11.3). One set of shell components reads them, so a new role or screen is a
 * line here. A zone appears only when its screen exists in this phase (the force majeure, escalations, archive
 * and reports zones of the general secretariat have no screen yet and are not listed); screen plans do not edit
 * this file. `prefetch` names the main resource of the zone, only where a query factory exists: the rail warms it
 * on hover and focus (ADR-0015 §3); other zones rely on the `<Link>` prefetch of Next.
 */

export interface Zone {
  /** English, camelCase; the label is the `zones.<id>` message of the `Shell` namespace. */
  id: string;
  /** The path after the locale; `{faculty}` is the short code of the active faculty. */
  path: string;
  icon: IconName;
  /** In the rail, in the project panel, or in both (the rail item that opens the panel is the "home" zone). */
  place: "rail" | "panel" | "both";
  /** The rail item that belongs to the project panel: it lights up while a panel screen is open. */
  ownsPanel?: boolean;
  /** The active state of the zone needs the exact path (the home screen), not a prefix. */
  exact?: boolean;
  /** The paths that light the zone up, besides `path` (prefixes, after the locale). */
  also?: readonly string[];
  /** On a phone: `tab` zones fill the bar (the first is Acasă), the rest go to the "More" drawer under `group`. */
  phone: "tab" | "more";
  group?: "year" | "university";
  /** The query warmed on intent. */
  prefetch?: () => FetchQueryOptions;
}

export const ZONES: Record<ActiveRoleName, readonly Zone[]> = {
  general_secretariat: [
    {
      id: "dashboard",
      path: "/sg",
      icon: "landmark",
      place: "both",
      ownsPanel: true,
      exact: true,
      phone: "tab",
      prefetch: () => dashboardQuery("current") as FetchQueryOptions,
    },
    {
      id: "academicYear",
      path: "/sg/an/current",
      also: ["/sg/an"],
      icon: "calendar-range",
      place: "panel",
      phone: "more",
      group: "year",
      prefetch: () => academicYearsQuery() as FetchQueryOptions,
    },
    {
      id: "semester",
      path: "/sg/semestru/current",
      also: ["/sg/semestru"],
      icon: "calendar-cog",
      place: "panel",
      phone: "tab",
    },
    {
      id: "rooms",
      path: "/sg/sali",
      also: ["/sg/rezervari"],
      icon: "door-open",
      place: "panel",
      phone: "more",
      group: "year",
      prefetch: () => roomsQuery() as FetchQueryOptions,
    },
    {
      id: "resources",
      path: "/sg/resurse",
      icon: "building-2",
      place: "rail",
      phone: "more",
      group: "university",
      prefetch: () => buildingsQuery() as FetchQueryOptions,
    },
  ],
  faculty_secretariat: [
    {
      id: "workshop",
      path: "/f/{faculty}",
      icon: "hammer",
      place: "both",
      ownsPanel: true,
      exact: true,
      phone: "tab",
    },
    {
      id: "data",
      path: "/f/{faculty}/onboarding",
      also: ["/f/{faculty}/oferte", "/f/{faculty}/restrictii"],
      icon: "database",
      place: "rail",
      phone: "tab",
    },
  ],
  teacher: [
    { id: "myWeek", path: "/profesor", icon: "calendar-days", place: "rail", phone: "tab" },
  ],
  student: [{ id: "today", path: "/student", icon: "calendar-check", place: "rail", phone: "tab" }],
  admin: [{ id: "users", path: "/admin/utilizatori", icon: "users", place: "rail", phone: "tab" }],
  dean_office: [
    { id: "building", path: "/decanat/{faculty}", icon: "landmark", place: "rail", phone: "tab" },
  ],
};

export interface ZoneContext {
  locale: string;
  /** The short code of the faculty of the active role, for the zones of a faculty. */
  faculty?: string | null | undefined;
}

/** The URL of a zone for a locale (and a faculty). */
export function zoneHref(zone: Zone, { locale, faculty }: ZoneContext): string {
  return `/${locale}${zone.path.replace("{faculty}", faculty ?? "")}`;
}

/** Whether `pathname` (with its locale) belongs to the zone: its path, or a screen below one of its prefixes. */
export function isZoneActive(zone: Zone, pathname: string, context: ZoneContext): boolean {
  const base = zoneHref(zone, context);
  if (pathname === base || pathname === `${base}/`) {
    return true;
  }
  if (zone.exact) {
    return false;
  }
  const prefixes = [zone.path, ...(zone.also ?? [])].map(
    (path) => `/${context.locale}${path.replace("{faculty}", context.faculty ?? "")}`,
  );
  return prefixes.some((prefix) => pathname === prefix || pathname.startsWith(`${prefix}/`));
}

/** The zones of a role that sit in the rail. */
export function railZones(role: ActiveRoleName): Zone[] {
  return ZONES[role].filter((zone) => zone.place !== "panel");
}

/** The zones of a role that sit in the project panel. */
export function panelZones(role: ActiveRoleName): Zone[] {
  return ZONES[role].filter((zone) => zone.place !== "rail");
}

/** The settings screen shared by every role (D-31). */
export function settingsHref(locale: string): string {
  return `/${locale}/setari`;
}
