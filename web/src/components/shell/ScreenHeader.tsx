"use client";

import { useQuery } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { meQuery } from "@/lib/query/resources";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { AccountTrigger } from "./AccountMenuLazy";
import { Avatar } from "./Avatar";
import { Icon } from "./icons";
import { loadMoreSheet, loadNotifications, loadPanelSheet, preloadOn } from "./lazy";
import { useShell } from "./ShellProvider";

const GLASS_BUTTON =
  "glass-button rim shell-lift h-[42px] w-[42px] outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime";

/**
 * The common header of the shell: the controls that every screen has in the same place, whatever its title. The
 * title and subtitle belong to the screen (`ScreenHeading`), so a navigation re-renders them and leaves these in
 * place. Desktop and tablet: the bell at the top right and, on a tablet, the button of the panel drawer at the top
 * left. Phone: the avatar (the bell is a tab). The search lens stays hidden until the global search exists (D-12).
 */
export function ScreenHeader({
  role,
  faculty,
  hasPanel,
}: {
  role: ActiveRoleName;
  faculty: string | null;
  /** A role without a project panel has no name row to open the account menu from: its portrait is in the header. */
  hasPanel: boolean;
}) {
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
        className={`${GLASS_BUTTON} absolute top-[33.5px] ${hasPanel ? "right-6" : "right-[78px]"} hidden md:flex`}
      >
        <Icon name="bell" size={18} />
      </button>
      {hasPanel ? null : (
        <span className="absolute top-[33.5px] right-6 hidden md:block">
          <AccountTrigger
            role={role}
            faculty={faculty}
            align="end"
            triggerHeight={42}
            iconOnly
            className="shell-lift flex h-[42px] w-[42px] items-center justify-center rounded-full outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
          >
            <Avatar name={me.data?.displayName ?? ""} size={42} />
          </AccountTrigger>
        </span>
      )}
      <button
        type="button"
        onClick={() => openOverlay("more")}
        aria-label={t("account.open")}
        aria-haspopup="dialog"
        data-shell-region="avatar"
        data-motion="lift press"
        {...preloadOn(loadMoreSheet)}
        className="shell-lift absolute top-1 right-5 rounded-full outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime md:hidden"
      >
        <Avatar name={me.data?.displayName ?? ""} size={40} />
      </button>
    </div>
  );
}
