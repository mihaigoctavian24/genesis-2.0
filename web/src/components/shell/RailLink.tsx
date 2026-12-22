"use client";

import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { usePrefetchOnIntent } from "@/lib/query/prefetch";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { Icon } from "./icons";
import { useShell } from "./ShellProvider";
import { isZoneActive, panelZones, settingsHref, ZONES, zoneHref } from "./zones";

/** The name of a rail item, shown to the right of it on hover and keyboard focus (and read by screen readers). */
function Tip({ children }: { children: string }) {
  return (
    <span
      role="presentation"
      className="pointer-events-none absolute top-1/2 left-[calc(100%+10px)] z-20 -translate-y-1/2 rounded-xl bg-c-contrast px-3 py-1.5 text-12 font-medium whitespace-nowrap text-c-on-contrast opacity-0 shadow-(--shadow-panel) transition-opacity duration-(--motion-enter) group-focus-visible:opacity-100 group-hover:opacity-100"
    >
      {children}
    </span>
  );
}

/**
 * One zone of the rail, a client island because it knows the current path and warms the zone's main resource on
 * hover or focus (D-19). The zone that owns the project panel lights up while any screen of the panel is open, and
 * re-opens the panel when it is folded.
 */
export function RailLink({
  role,
  zoneId,
  faculty,
}: {
  role: ActiveRoleName;
  zoneId: string;
  faculty: string | null;
}) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const pathname = usePathname();
  const { collapsed, setCollapsed } = useShell();
  const zone = ZONES[role].find((candidate) => candidate.id === zoneId);
  const intent = usePrefetchOnIntent(zone?.prefetch?.());
  if (zone === undefined) {
    return null;
  }
  const context = { locale, faculty };
  const active = zone.ownsPanel
    ? [zone, ...panelZones(role)].some((candidate) => isZoneActive(candidate, pathname, context))
    : isZoneActive(zone, pathname, context);
  const label = t(`zones.${zone.id}`);

  return (
    <Link
      href={zoneHref(zone, context)}
      aria-label={label}
      aria-current={active ? "page" : undefined}
      data-motion="lift press"
      data-active={active ? "" : undefined}
      onClick={() => {
        if (zone.ownsPanel && collapsed) {
          setCollapsed(false);
        }
      }}
      {...intent}
      className={`group rail-lift relative flex h-[42px] w-[42px] items-center justify-center rounded-[13px] outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime ${
        active ? "rail-active rim text-c-on-rail" : "text-c-rail-icon hover:text-c-on-rail"
      }`}
    >
      <Icon name={zone.icon} size={18} />
      <Tip>{label}</Tip>
    </Link>
  );
}

/** The cog under the rail: the settings of every role (D-31); it takes the lit state while a settings screen is open. */
export function SettingsLink() {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const pathname = usePathname();
  const href = settingsHref(locale);
  const active = pathname === href || pathname.startsWith(`${href}/`);
  return (
    <Link
      href={href}
      aria-label={t("nav.settings")}
      aria-current={active ? "page" : undefined}
      data-motion="lift press"
      className={`group rail-lift relative flex h-10 w-10 items-center justify-center rounded-12 bg-c-contrast text-white outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime ${
        active ? "ring-2 ring-c-lime" : ""
      }`}
    >
      <Icon name="settings" size={17} />
      <Tip>{t("nav.settings")}</Tip>
    </Link>
  );
}
