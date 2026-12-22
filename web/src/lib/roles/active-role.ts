import type { components } from "@/lib/api/schema";

type Me = components["schemas"]["MeDto"];
type Faculty = components["schemas"]["FacultyDto"];

/** The roles of `role_assignment`, in the order of P11.3: the first one a person holds is the default. */
export const ACTIVE_ROLES = [
  "general_secretariat",
  "faculty_secretariat",
  "teacher",
  "student",
  "admin",
  "dean_office",
] as const;
export type ActiveRoleName = (typeof ACTIVE_ROLES)[number];

/** The roles that belong to one faculty (the cookie value carries its short code: `faculty_secretariat:IM`). */
const FACULTY_ROLES: ReadonlySet<string> = new Set(["faculty_secretariat", "dean_office"]);

export const ACTIVE_ROLE_COOKIE = "active_role";
/** One year, in seconds. */
export const ACTIVE_ROLE_MAX_AGE = 60 * 60 * 24 * 365;

export interface ActiveRole {
  role: ActiveRoleName;
  facultyId: string | null;
  shortCode: string | null;
}

function isRole(value: string): value is ActiveRoleName {
  return (ACTIVE_ROLES as readonly string[]).includes(value);
}

/**
 * The `active_role` cookie for a role (`general_secretariat`) or a role on a faculty (`faculty_secretariat:IM`):
 * one year, the whole site, SameSite=Lax, Secure over HTTPS. It only says which shell to show; the API authorises
 * every request from the real grants (T-06-30).
 */
export function activeRoleCookie(value: string, secure: boolean): string {
  const [role = ""] = value.split(":");
  if (!isRole(role)) {
    throw new Error(`Unknown role: ${role}`);
  }
  const parts = [
    `${ACTIVE_ROLE_COOKIE}=${encodeURIComponent(value)}`,
    "Path=/",
    `Max-Age=${ACTIVE_ROLE_MAX_AGE}`,
    "SameSite=Lax",
  ];
  if (secure) {
    parts.push("Secure");
  }
  return parts.join("; ");
}

/**
 * The role to show: the one in the cookie when the person really holds it, otherwise the first role they hold in
 * the order of P11.3 (`null` for a person without roles). A faculty role carries the faculty of the grant.
 */
export function resolveActiveRole(
  me: Pick<Me, "roles">,
  cookie: string | undefined,
  faculties: readonly Faculty[] = [],
): ActiveRole | null {
  const shortCodeOf = (facultyId: string | null) =>
    faculties.find((faculty) => faculty.id === facultyId)?.shortCode ?? null;
  const toActive = (role: ActiveRoleName, facultyId: string | null): ActiveRole => ({
    role,
    facultyId,
    shortCode: shortCodeOf(facultyId),
  });

  if (cookie !== undefined) {
    let decoded = cookie;
    try {
      decoded = decodeURIComponent(cookie);
    } catch {
      // A malformed cookie is no choice at all.
    }
    const [role = "", code] = decoded.split(":");
    if (isRole(role)) {
      const grant = me.roles.find(
        (candidate) =>
          candidate.role === role &&
          (code === undefined || shortCodeOf(candidate.facultyId) === code),
      );
      if (grant) {
        return toActive(role, grant.facultyId);
      }
    }
  }

  for (const role of ACTIVE_ROLES) {
    const grant = me.roles.find((candidate) => candidate.role === role);
    if (grant) {
      return toActive(role, FACULTY_ROLES.has(role) ? grant.facultyId : null);
    }
  }
  return null;
}

/** The value to store in the cookie for a role. */
export function activeRoleValue(active: ActiveRole): string {
  return active.shortCode === null ? active.role : `${active.role}:${active.shortCode}`;
}

/** The "home" screen of a role (P11.3): where the logo, the first tab and a fresh sign-in lead. */
export function homePathFor(
  active: ActiveRole,
  faculties: readonly Faculty[],
  locale: string,
): string {
  const code =
    active.shortCode ?? faculties.find((faculty) => faculty.id === active.facultyId)?.shortCode;
  switch (active.role) {
    case "general_secretariat":
      return `/${locale}/sg`;
    case "faculty_secretariat":
      return code ? `/${locale}/f/${code}` : `/${locale}`;
    case "admin":
      return `/${locale}/admin/utilizatori`;
    case "teacher":
      return `/${locale}/profesor`;
    case "student":
      return `/${locale}/student`;
    case "dean_office":
      return code ? `/${locale}/decanat/${code}` : `/${locale}`;
  }
}
