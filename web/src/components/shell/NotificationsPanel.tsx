"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { Sheet, SheetClose } from "@/components/ui/sheet";
import { meQuery } from "@/lib/query/resources";
import { Avatar } from "./Avatar";
import { Icon } from "./icons";

/**
 * The notifications (E1.3). On a desktop and a tablet a panel from the right edge over a veil; on a phone a page of
 * its own over the canvas, with the tab bar left in view and "Notificări" lit (the mobile frame). No notification
 * source exists yet, so it opens in its empty state; the list, the filters and the counters come with the
 * notification screens (T4). The footer links lead to their settings screens (D-31).
 */
export function NotificationsPanel({ open, onClose }: { open: boolean; onClose: () => void }) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const me = useQuery(meQuery());
  return (
    <Sheet
      open={open}
      onClose={onClose}
      title={t("notifications.title")}
      motion="pop"
      veil="bg-[#1C1C1E40] backdrop-blur-[3px] max-md:hidden"
      className="top-4 right-4 bottom-4 flex w-[448px] max-w-[calc(100vw-2rem)] flex-col gap-3.5 rounded-[28px] bg-c-surface px-3.5 pt-[22px] pb-4 shadow-(--shadow-panel) outline outline-1 -outline-offset-[0.5px] outline-c-highlight max-md:top-[env(safe-area-inset-top)] max-md:right-0 max-md:bottom-0 max-md:left-0 max-md:w-auto max-md:max-w-none max-md:rounded-none max-md:bg-c-canvas max-md:px-4 max-md:pt-1 max-md:pb-[110px] max-md:shadow-none max-md:outline-0"
    >
      <div className="flex items-center gap-2.5 px-1.5 max-md:px-1">
        <div className="flex flex-1 flex-col gap-0.5">
          <h2 className="font-display text-26 font-medium tracking-[-0.4px] text-c-ink max-md:font-semibold">
            {t("notifications.title")}
          </h2>
          <p className="text-12 text-c-text-3 max-md:order-first">{t("notifications.empty")}</p>
        </div>
        <SheetClose
          aria-label={t("notifications.close")}
          data-motion="lift press"
          className="glass-button rim shell-lift h-11 w-11 shrink-0 outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime max-md:hidden"
        >
          <Icon name="x" size={16} />
        </SheetClose>
        <span className="hidden max-md:inline-flex">
          <Avatar name={me.data?.displayName ?? ""} size={40} />
        </span>
      </div>
      <div className="flex min-h-0 flex-1 flex-col items-center justify-center gap-1.5 px-6 text-center">
        <span className="flex h-12 w-12 items-center justify-center rounded-full bg-c-inset text-c-text-2">
          <Icon name="bell" size={20} />
        </span>
        <p className="text-15 font-medium text-c-ink">{t("notifications.empty")}</p>
        <p className="text-12 text-c-text-3">{t("notifications.emptyHint")}</p>
      </div>
      <Link
        href={`/${locale}/setari/notificari/toate`}
        onClick={onClose}
        data-motion="lift press"
        className="shell-lift contour flex h-10 items-center justify-center gap-1.5 rounded-[20px] text-[12.5px] font-semibold text-c-ink outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
      >
        {t("notifications.all")}
        <Icon name="arrow-right" size={14} />
      </Link>
      <div className="flex items-center gap-2 border-t border-c-line px-1.5 pt-3">
        <Icon name="mail" size={14} className="shrink-0 text-c-text-3" />
        <p className="flex-1 text-11 text-c-text-3">{t("notifications.email")}</p>
        <Link
          href={`/${locale}/setari/notificari`}
          onClick={onClose}
          className="text-11 font-semibold text-c-ink outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
        >
          {t("notifications.preferences")}
        </Link>
      </div>
    </Sheet>
  );
}
