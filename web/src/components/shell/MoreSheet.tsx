"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import type { ReactNode } from "react";
import { Sheet } from "@/components/ui/sheet";
import { useSignOut } from "@/components/auth/use-sign-out";
import { dashboardQuery } from "@/lib/query/aggregates";
import { academicYearsQuery } from "@/lib/query/reference";
import { institutionQuery, meQuery } from "@/lib/query/resources";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { Avatar } from "./Avatar";
import { Icon, type IconName } from "./icons";
import { RoleSwitcher, useRoleOptions } from "./RoleSwitcher";
import { roman } from "./roman";
import { settingsHref, ZONES, zoneHref, type Zone } from "./zones";

const SECTION =
  "flex justify-between px-1.5 pt-0.5 font-mono text-[10px] tracking-[0.6px] text-c-text-3";
const ROW =
  "shell-row flex h-11 items-center gap-3 pr-3 pl-3.5 text-14 text-c-ink outline-offset-[-2px] focus-visible:outline-2 focus-visible:outline-c-lime";

function Group({ children }: { children: ReactNode[] }) {
  return (
    <div className="flex flex-col rounded-[18px] bg-c-inset py-0.5">
      {children.map((child, index) => (
        <div key={index}>
          {index > 0 ? (
            <div className="pr-3 pl-[43px]">
              <hr className="h-px border-0 bg-c-line" />
            </div>
          ) : null}
          {child}
        </div>
      ))}
    </div>
  );
}

/** The year and week line of the general secretariat, from the cached aggregate. */
function SgYearLine() {
  const t = useTranslations("Shell");
  const dashboard = useQuery(dashboardQuery());
  const years = useQuery(academicYearsQuery());
  const semester = dashboard.data?.semester;
  const year = years.data
    ?.find((candidate) => candidate.id === semester?.academicYearId)
    ?.label.replace("-", "–");
  if (!year || !semester) {
    return null;
  }
  return (
    <p className={SECTION}>
      <span>{t("more.year", { year })}</span>
      {semester.currentWeek === null ? null : (
        <span>
          {t("more.week", {
            roman: roman(semester.number),
            week: semester.currentWeek,
            total: semester.weekCount,
          })}
        </span>
      )}
    </p>
  );
}

/** The number on the "Rooms" row of the drawer. */
function RoomsBadge() {
  const count = useQuery(dashboardQuery()).data?.rooms.activeRooms ?? 0;
  return count > 0 ? (
    <span className="flex h-5 items-center rounded-[10px] bg-c-raised px-[7px] font-mono text-[10px] font-semibold text-c-text-2">
      {count}
    </span>
  ) : null;
}

function ZoneRow({
  zone,
  faculty,
  badge,
  onClose,
}: {
  zone: Zone;
  faculty: string | null;
  badge: boolean;
  onClose: () => void;
}) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  return (
    <Link
      href={zoneHref(zone, { locale, faculty })}
      onClick={onClose}
      data-motion="press"
      className={ROW}
    >
      <Icon name={zone.icon} size={17} />
      <span className="flex-1 truncate">{t(`zones.${zone.id}`)}</span>
      {badge ? <RoomsBadge /> : null}
    </Link>
  );
}

function PlainRow({
  href,
  icon,
  label,
  hint,
  onClose,
}: {
  href: string;
  icon: IconName;
  label: string;
  hint: string;
  onClose: () => void;
}) {
  return (
    <Link href={href} onClick={onClose} data-motion="press" className={ROW}>
      <Icon name={icon} size={17} />
      <span className="flex-1">{label}</span>
      <span className="font-mono text-[10px] text-c-text-3">{hint}</span>
    </Link>
  );
}

/**
 * The "More" drawer of the phone (Shell SG, state 5 of the shell frames): the person, the zones that are not tabs,
 * and the account rows. Settings is the only place the language changes (D-31), so the language row opens it.
 * The search field of the frame stays out until the search exists (D-12); the zones without a screen are not listed.
 */
export function MoreSheet({
  open,
  onClose,
  role,
  faculty,
}: {
  open: boolean;
  onClose: () => void;
  role: ActiveRoleName;
  faculty: string | null;
}) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const me = useQuery(meQuery());
  const institution = useQuery(institutionQuery());
  const isSg = role === "general_secretariat";
  const { signOut, busy, error } = useSignOut();
  const switchable = useRoleOptions().length > 1;

  const more = ZONES[role].filter((zone) => zone.phone === "more");
  const yearZones = more.filter((zone) => zone.group === "year");
  const universityZones = more.filter((zone) => zone.group === "university");
  const otherZones = more.filter((zone) => zone.group === undefined);
  const roleLine = [t(`roles.${role}`), faculty ?? institution.data?.shortName]
    .filter(Boolean)
    .join(" · ");
  const rows = (zones: Zone[]) =>
    zones.map((zone) => (
      <ZoneRow
        key={zone.id}
        zone={zone}
        faculty={faculty}
        badge={isSg && zone.id === "rooms"}
        onClose={onClose}
      />
    ));

  return (
    <Sheet
      open={open}
      onClose={onClose}
      title={t("more.title")}
      className="top-[calc(env(safe-area-inset-top)+19px)] right-4 left-4 flex max-h-[calc(100dvh-env(safe-area-inset-top)-19px-92px)] flex-col gap-1.5 overflow-y-auto rounded-[28px] border border-c-line bg-c-raised px-3.5 pb-3.5 shadow-[0_1px_2px_var(--c-shadow),0_14px_24px_#0000001A,0_24px_48px_#0000001F] md:hidden"
    >
      <div className="flex h-2.5 shrink-0 items-end justify-center">
        <span className="h-1 w-9 rounded-full bg-c-text-3" />
      </div>
      <div className="flex items-center gap-3 pt-0.5 pr-0.5 pl-1">
        <Avatar name={me.data?.displayName ?? ""} size={44} />
        <div className="flex min-w-0 flex-1 flex-col gap-px">
          <span className="truncate text-15 font-medium text-c-ink">{me.data?.displayName}</span>
          <span className="truncate text-12 text-c-text-3">{roleLine}</span>
          <span className="truncate font-mono text-[10px] text-c-text-3">{me.data?.email}</span>
        </div>
      </div>
      {isSg ? <SgYearLine /> : null}
      {yearZones.length > 0 ? <Group>{rows(yearZones)}</Group> : null}
      {universityZones.length > 0 ? (
        <>
          <p className={SECTION}>{t("more.university")}</p>
          <Group>{rows(universityZones)}</Group>
        </>
      ) : null}
      {otherZones.length > 0 ? (
        <>
          <p className={SECTION}>{t("more.zones")}</p>
          <Group>{rows(otherZones)}</Group>
        </>
      ) : null}
      {switchable ? (
        <>
          <p className={SECTION}>{t("more.role")}</p>
          <RoleSwitcher current={{ role, faculty }} onDone={onClose} />
        </>
      ) : null}
      <p className={SECTION}>{t("more.account")}</p>
      <Group>
        {[
          <PlainRow
            key="settings"
            href={settingsHref(locale)}
            icon="settings"
            label={t("more.settings")}
            hint={t("more.settingsHint")}
            onClose={onClose}
          />,
          <PlainRow
            key="language"
            href={settingsHref(locale)}
            icon="languages"
            label={t("more.language")}
            hint={t(`more.languageName.${locale === "en" ? "en" : "ro"}`)}
            onClose={onClose}
          />,
        ]}
      </Group>
      <button
        type="button"
        disabled={busy}
        onClick={() => void signOut({ scope: "local" })}
        data-motion="lift press"
        className="shell-lift contour mt-0.5 flex h-11 items-center justify-center gap-2.5 rounded-full bg-c-raised text-15 font-medium text-c-ink outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
      >
        <Icon name="log-out" size={17} />
        {t("more.signOut")}
      </button>
      {error ? (
        <p role="alert" className="px-1.5 text-12 text-c-err-ink">
          {error}
        </p>
      ) : null}
    </Sheet>
  );
}
