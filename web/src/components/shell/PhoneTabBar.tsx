"use client";

import { useTranslations } from "next-intl";
import Link from "next/link";
import { useLocale } from "next-intl";
import { usePathname } from "next/navigation";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { Icon } from "./icons";
import { loadMoreSheet, loadNotifications, preloadOn } from "./lazy";
import { useShell } from "./ShellProvider";
import { isZoneActive, ZONES, zoneHref, type Zone } from "./zones";

const TAB_BASE =
  "shell-lift relative flex h-full items-center justify-center gap-1.5 outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime";

function tabClass(active: boolean): string {
  return `${TAB_BASE} ${
    active ? "lime-tab rim px-4 text-12 font-semibold" : "flex-1 rounded-[25px] text-white/60"
  }`;
}

/**
 * The floating bar of the phone: the home screen of the role, its second zone, Notifications and More, closed in
 * a rounded ink bar above the bottom edge. The active tab is the lime pill that carries its label; the others show
 * only the icon (their name is the accessible name). Zones that are not tabs are in the "More" drawer.
 */
export function PhoneTabBar({ role, faculty }: { role: ActiveRoleName; faculty: string | null }) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const pathname = usePathname();
  const { overlay, openOverlay, closeOverlay } = useShell();
  const context = { locale, faculty };
  const tabs = ZONES[role].filter((zone) => zone.phone === "tab").slice(0, 2);
  const inMore = ZONES[role].some(
    (zone) => zone.phone === "more" && isZoneActive(zone, pathname, context),
  );
  const moreActive = overlay === "more" || (overlay === null && inMore);
  const notificationsActive = overlay === "notifications";

  function zoneTab(zone: Zone, index: number) {
    const active = overlay === null && isZoneActive(zone, pathname, context);
    const label = index === 0 ? t("tabs.home") : t(`zones.${zone.id}`);
    return (
      <Link
        key={zone.id}
        href={zoneHref(zone, context)}
        aria-label={label}
        aria-current={active ? "page" : undefined}
        data-motion="lift press"
        className={tabClass(active)}
      >
        <Icon name={zone.icon} size={17} />
        {active ? <span>{label}</span> : null}
      </Link>
    );
  }

  return (
    <div
      data-shell-region="tabs"
      className="pointer-events-auto fixed inset-x-0 bottom-0 z-[60] px-4 pt-2 pb-[max(22px,calc(env(safe-area-inset-bottom)+8px))] md:hidden"
    >
      <nav
        aria-label={t("nav.tabs")}
        className="rail-surface flex h-[62px] items-stretch gap-1 p-1.5 [--rail-radius:31px]"
      >
        {tabs.map(zoneTab)}
        <button
          type="button"
          aria-label={t("tabs.notifications")}
          aria-haspopup="dialog"
          data-motion="lift press"
          onClick={() =>
            overlay === "notifications" ? closeOverlay() : openOverlay("notifications")
          }
          {...preloadOn(loadNotifications)}
          className={tabClass(notificationsActive)}
        >
          <Icon name="bell" size={17} />
          {notificationsActive ? <span>{t("tabs.notifications")}</span> : null}
        </button>
        <button
          type="button"
          aria-label={t("tabs.more")}
          aria-haspopup="dialog"
          data-motion="lift press"
          onClick={() => (overlay === "more" ? closeOverlay() : openOverlay("more"))}
          {...preloadOn(loadMoreSheet)}
          className={tabClass(moreActive)}
        >
          <Icon name="ellipsis" size={17} />
          {moreActive ? <span>{t("tabs.more")}</span> : null}
        </button>
      </nav>
    </div>
  );
}
