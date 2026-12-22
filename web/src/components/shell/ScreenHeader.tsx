"use client";

import { useQuery } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { meQuery } from "@/lib/query/resources";
import { Avatar } from "./Avatar";
import { Icon } from "./icons";
import { loadNotifications, loadPanelSheet, preloadOn } from "./lazy";
import { useShell } from "./ShellProvider";

const GLASS_BUTTON =
  "glass-button rim shell-lift h-[42px] w-[42px] outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime";

/**
 * The common header of the shell: the controls that every screen has in the same place, whatever its title. The
 * title and subtitle belong to the screen (`ScreenHeading`), so a navigation re-renders them and leaves these in
 * place. Desktop and tablet: the bell at the top right and, on a tablet, the button of the panel drawer at the top
 * left. Phone: the avatar (the bell is a tab). The search lens stays hidden until the global search exists (D-12).
 */
export function ScreenHeader() {
  const t = useTranslations("Shell");
  const { openOverlay } = useShell();
  const me = useQuery(meQuery());
  return (
    <div data-shell-region="header" className="contents">
      <button
        type="button"
        onClick={() => openOverlay("panel")}
        aria-label={t("header.panel")}
        aria-haspopup="dialog"
        data-motion="lift press"
        {...preloadOn(loadPanelSheet)}
        className={`${GLASS_BUTTON} absolute top-[33.5px] left-6 hidden md:max-xl:flex`}
      >
        <Icon name="panel-left" size={18} />
      </button>
      <button
        type="button"
        onClick={() => openOverlay("notifications")}
        aria-label={t("header.notifications")}
        aria-haspopup="dialog"
        data-shell-region="bell"
        data-motion="lift press"
        {...preloadOn(loadNotifications)}
        className={`${GLASS_BUTTON} absolute top-[33.5px] right-6 hidden md:flex`}
      >
        <Icon name="bell" size={18} />
      </button>
      <span className="absolute top-1 right-5 md:hidden" data-shell-region="avatar">
        <Avatar name={me.data?.displayName ?? ""} size={40} />
      </span>
    </div>
  );
}
