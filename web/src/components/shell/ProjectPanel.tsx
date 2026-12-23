"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { dashboardQuery } from "@/lib/query/aggregates";
import { usePrefetchOnIntent } from "@/lib/query/prefetch";
import { academicYearsQuery, facultiesQuery } from "@/lib/query/reference";
import { institutionQuery, meQuery } from "@/lib/query/resources";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { AccountTrigger } from "./AccountMenuLazy";
import { Avatar } from "./Avatar";
import { Icon } from "./icons";
import { useShell } from "./ShellProvider";
import { isZoneActive, panelZones, zoneHref, type Zone } from "./zones";

const STATUS_DOT = {
  done: "bg-c-ok",
  incomplete: "bg-c-warn",
  missing: "bg-c-err",
} as const;

function PanelItem({
  zone,
  faculty,
  count,
  onNavigate,
}: {
  zone: Zone;
  faculty: string | null;
  count: number | null;
  onNavigate?: (() => void) | undefined;
}) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const pathname = usePathname();
  const intent = usePrefetchOnIntent(zone.prefetch?.());
  const context = { locale, faculty };
  const active = isZoneActive(zone, pathname, context);
  return (
    <Link
      href={zoneHref(zone, context)}
      aria-current={active ? "page" : undefined}
      data-motion="lift press"
      onClick={onNavigate}
      {...intent}
      className={`flex h-10 items-center gap-3 pr-2.5 pl-3 text-14 text-c-ink outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime ${
        active ? "glass-pill rim font-medium" : "shell-row rounded-[14px]"
      }`}
    >
      <Icon name={zone.icon} size={17} />
      <span className="min-w-0 flex-1 truncate">{t(`zones.${zone.id}`)}</span>
      {count !== null ? (
        <span className="flex h-[22px] items-center rounded-[11px] bg-c-inset px-[7px] font-mono text-11 font-semibold text-c-text-2">
          {count}
        </span>
      ) : null}
    </Link>
  );
}

/** The year and the stage of every faculty, from the command-centre aggregate (E1) the layout prefetched. */
function SgYear() {
  const t = useTranslations("Shell");
  const dashboard = useQuery(dashboardQuery());
  const years = useQuery(academicYearsQuery());
  const year = years.data
    ?.find((candidate) => candidate.id === dashboard.data?.semester.academicYearId)
    ?.label.replace("-", "–");
  return year ? <p className="text-12 text-c-text-3">{t("panel.year", { year })}</p> : null;
}

/** The line under the person in the faculty's panel: the faculty (the frame's "IM · Orarul Sem. II 2026–2027"). */
function FacultyProject({ faculty }: { faculty: string | null }) {
  const t = useTranslations("Shell");
  const faculties = useQuery(facultiesQuery());
  const full = faculties.data?.find((candidate) => candidate.shortCode === faculty);
  return faculty && full ? (
    <p className="truncate text-12 text-c-text-3">
      {t("panel.project", { code: full.shortCode, name: full.name })}
    </p>
  ) : null;
}

function FacultyStages() {
  const t = useTranslations("Shell");
  const dashboard = useQuery(dashboardQuery());
  const faculties = useQuery(facultiesQuery());
  return (
    <>
      <hr className="h-px border-0 bg-c-line" />
      <h2 className="text-12 font-normal text-c-text-3">{t("panel.faculties")}</h2>
      {dashboard.data && dashboard.data.faculties.length > 0 ? (
        <ul className="flex flex-col gap-3.5" data-motion="stagger">
          {dashboard.data.faculties.map((entry, index) => {
            const status = entry.checklistStatus in STATUS_DOT ? entry.checklistStatus : "missing";
            const full = faculties.data?.find((candidate) => candidate.id === entry.facultyId);
            return (
              <li
                key={entry.facultyId}
                title={full?.name}
                style={{ "--motion-order": index } as React.CSSProperties}
                className="enter-rise flex items-center gap-2.5 px-1 py-px"
              >
                <span
                  aria-hidden="true"
                  className={`h-2 w-2 shrink-0 rounded-full ${STATUS_DOT[status as keyof typeof STATUS_DOT]}`}
                />
                <span className="w-[52px] shrink-0 font-mono text-12 font-medium text-c-ink">
                  {entry.shortCode}
                </span>
                <span className="min-w-0 truncate text-12 text-c-text-2">
                  {t(`panel.status.${status as keyof typeof STATUS_DOT}`)}
                </span>
              </li>
            );
          })}
        </ul>
      ) : (
        <p className="text-12 text-c-text-2">{dashboard.isPending ? "" : t("panel.empty")}</p>
      )}
    </>
  );
}

/** The number on the "Rooms" row: the active rooms of the aggregate; nothing while it is unknown or zero. */
function RoomsCount({
  zone,
  faculty,
  onNavigate,
}: {
  zone: Zone;
  faculty: string | null;
  onNavigate?: (() => void) | undefined;
}) {
  const count = useQuery(dashboardQuery()).data?.rooms.activeRooms ?? 0;
  return (
    <PanelItem
      zone={zone}
      faculty={faculty}
      count={count > 0 ? count : null}
      onNavigate={onNavigate}
    />
  );
}

/**
 * The content of the project panel: the person, the academic year, the zones of the role that open inside it and,
 * for the general secretariat, the stage of every faculty.
 */
export function PanelBody({
  role,
  faculty,
  onNavigate,
  onCollapse,
}: {
  role: ActiveRoleName;
  faculty: string | null;
  /** Closes the drawer that shows the panel on a tablet. */
  onNavigate?: () => void;
  onCollapse?: () => void;
}) {
  const t = useTranslations("Shell");
  const me = useQuery(meQuery());
  const institution = useQuery(institutionQuery());
  const isSg = role === "general_secretariat";
  const isFaculty = role === "faculty_secretariat";
  const name = me.data?.displayName ?? "";
  const roleLine = [t(`roles.${role}`), faculty ?? institution.data?.shortName]
    .filter(Boolean)
    .join(" · ");

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-3.5">
      <div className="relative h-[15px] shrink-0">
        {onCollapse ? (
          <button
            type="button"
            onClick={onCollapse}
            aria-label={t("panel.collapse")}
            data-motion="press"
            className="shell-lift absolute -top-3.5 right-0 flex h-11 w-11 items-center justify-end rounded-full text-c-text-3 outline-offset-2 hover:text-c-ink focus-visible:outline-2 focus-visible:outline-c-lime"
          >
            <Icon name="panel-left" size={15} />
          </button>
        ) : null}
      </div>
      <div
        className="-mx-1 flex min-h-0 flex-1 flex-col gap-3.5 overflow-y-auto px-1"
        data-shell-scroll="panel"
      >
        <AccountTrigger
          role={role}
          faculty={faculty}
          align="start"
          triggerHeight={52}
          className="flex w-full items-center gap-3 rounded-[14px] py-1 text-left outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
        >
          <Avatar name={name} size={44} />
          <span className="flex min-w-0 flex-1 flex-col gap-px">
            <span className="flex items-center gap-1">
              <span className="truncate text-15 font-medium text-c-ink">{name}</span>
              <Icon name="chevron-down" size={13} className="shrink-0 text-c-text-2" />
            </span>
            <span className="truncate text-12 text-c-text-3">{roleLine}</span>
          </span>
        </AccountTrigger>
        {isSg ? <SgYear /> : null}
        {isFaculty ? <FacultyProject faculty={faculty} /> : null}
        <nav aria-label={t("nav.panel")} className="flex flex-col gap-3.5">
          {panelZones(role).map((zone) =>
            isSg && zone.id === "rooms" ? (
              <RoomsCount key={zone.id} zone={zone} faculty={faculty} onNavigate={onNavigate} />
            ) : (
              <PanelItem
                key={zone.id}
                zone={zone}
                faculty={faculty}
                count={null}
                onNavigate={onNavigate}
              />
            ),
          )}
        </nav>
        {isSg ? <FacultyStages /> : null}
      </div>
    </div>
  );
}

/**
 * The project panel of the desktop (≥ 1280 px): 272 px, folded by the button of its header or by the rail zone
 * that owns it. Folding changes its width and keeps its content, so the scroll position and the focus inside it
 * survive; its state lives in the shell, not in the page.
 */
export function ProjectPanel({ role, faculty }: { role: ActiveRoleName; faculty: string | null }) {
  const t = useTranslations("Shell");
  const { collapsed, setCollapsed } = useShell();
  return (
    <aside
      aria-label={t("nav.panel")}
      data-shell-region="panel"
      data-motion="enter"
      data-collapsed={collapsed ? "" : undefined}
      inert={collapsed}
      className={`panel-fold enter-pop frame hidden shrink-0 overflow-hidden bg-c-surface xl:block ${
        collapsed ? "ml-0 w-0 opacity-0" : "ml-3 w-[272px]"
      }`}
    >
      <div className="flex h-full w-[272px] flex-col px-4 py-[18px]">
        <PanelBody role={role} faculty={faculty} onCollapse={() => setCollapsed(true)} />
      </div>
    </aside>
  );
}
