"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { facultiesQuery } from "@/lib/query/reference";
import { meQuery } from "@/lib/query/resources";
import {
  activeRoleCookie,
  activeRoleValue,
  homePathFor,
  roleOptions,
  type ActiveRole,
  type ActiveRoleName,
} from "@/lib/roles/active-role";
import { Icon, type IconName } from "./icons";

const ROLE_ICON: Record<ActiveRoleName, IconName> = {
  general_secretariat: "landmark",
  faculty_secretariat: "hammer",
  admin: "users",
  teacher: "calendar-days",
  student: "calendar-check",
  dean_office: "landmark",
};

/** The choice is a one-year cookie the server layouts read back (`activeRoleCookie`); it is not an authorisation. */
function saveActiveRole(option: ActiveRole): void {
  document.cookie = activeRoleCookie(
    activeRoleValue(option),
    window.location.protocol === "https:",
  );
}

/** The roles the signed-in person can switch between (the ones that have a shell), from the cached `/me`. */
export function useRoleOptions(): ActiveRole[] {
  const me = useQuery(meQuery());
  const faculties = useQuery(facultiesQuery());
  return me.data ? roleOptions(me.data, faculties.data ?? []) : [];
}

/**
 * The role switcher of the account menu and of the "More" drawer (D-09): one row per role the person holds, the
 * active one marked. Choosing a role writes the `active_role` cookie (a preference of the interface, never an
 * authorisation: the API checks every request against the real grants) and opens the home screen of that role.
 * A person with a single role does not see it.
 */
export function RoleSwitcher({
  current,
  onDone,
}: {
  current: { role: ActiveRoleName; faculty: string | null };
  onDone: () => void;
}) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const router = useRouter();
  const faculties = useQuery(facultiesQuery());
  const options = useRoleOptions();
  if (options.length < 2) {
    return null;
  }

  function choose(option: ActiveRole) {
    saveActiveRole(option);
    onDone();
    router.push(homePathFor(option, faculties.data ?? [], locale));
  }

  return (
    <div
      role="group"
      aria-label={t("account.roles")}
      className="flex flex-col rounded-[18px] bg-c-inset p-1"
    >
      {options.map((option) => {
        const active =
          option.role === current.role && (option.shortCode ?? null) === (current.faculty ?? null);
        const label = option.shortCode
          ? t("account.roleOn", { role: t(`roles.${option.role}`), faculty: option.shortCode })
          : t(`roles.${option.role}`);
        return (
          <button
            key={`${option.role}:${option.shortCode ?? ""}`}
            type="button"
            data-menu-item=""
            data-motion="press"
            aria-current={active ? "true" : undefined}
            onClick={() => choose(option)}
            className="shell-row flex h-11 items-center gap-3 rounded-[14px] pr-3 pl-3.5 text-left text-14 text-c-ink outline-offset-[-2px] focus-visible:outline-2 focus-visible:outline-c-lime"
          >
            <Icon name={ROLE_ICON[option.role]} size={17} />
            <span className={`min-w-0 flex-1 truncate ${active ? "font-medium" : ""}`}>
              {label}
            </span>
            {active ? <Icon name="check" size={15} className="text-c-ink" /> : null}
          </button>
        );
      })}
    </div>
  );
}
