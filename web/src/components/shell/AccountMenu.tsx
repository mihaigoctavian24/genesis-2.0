"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useLocale, useTranslations } from "next-intl";
import type { RefObject } from "react";
import { useSignOut } from "@/components/auth/use-sign-out";
import { PopoverMenu } from "@/components/ui/popover-menu";
import { institutionQuery, meQuery } from "@/lib/query/resources";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { Avatar } from "./Avatar";
import { Icon } from "./icons";
import { RoleSwitcher, useRoleOptions } from "./RoleSwitcher";
import { settingsHref } from "./zones";

/*
 * Pencil: Shell SF · 3 · Meniul contului (`U1XA1`), the menu `cpWV8` (light) and `JS7gd` (dark): a 320 px card whose
 * outline is one shape with the 240 px row of the person (the row sits where the person's row of the panel was, so
 * the menu grows out of it): the row (portrait 44, name 15/500 with a chevron-up, role 12), the e-mail (mono 10), a
 * group on `c-inset` (radius 18, padding 4) with Settings (44) and Language (52), and the Sign out pill (44).
 * The language row opens Settings, the one place the language changes (D-31). The role switcher is not in the
 * frame (a person with several roles is not drawn): it is a second inset group of the same rows, above the first.
 */

const TAB = 256;
const WIDTH = 320;

/** The outline of the card for a height: the tab of the person's row at the top, the body below (frame `qM4G7`). */
function outline(height: number): string {
  return `M34 0h188q34 0 34 34v20q0 22 22 22h18q24 0 24 24v${height - 124}q0 24-24 24h-272q-24 0-24-24v-${height - 58}q0-34 34-34z`;
}

const ROW =
  "shell-row flex items-center gap-3 rounded-[14px] text-14 text-c-ink outline-offset-[-2px] focus-visible:outline-2 focus-visible:outline-c-lime";

export function AccountMenu({
  open,
  onClose,
  anchorRef,
  role,
  faculty,
  align,
  triggerHeight,
}: {
  open: boolean;
  onClose: () => void;
  anchorRef: RefObject<HTMLElement | null>;
  role: ActiveRoleName;
  faculty: string | null;
  /** `start`: the tab of the card is on the left (the panel's row); `end`: on the right (the portrait of the header). */
  align: "start" | "end";
  /** The height of the element the card grows out of, to cover it (the card starts 8 px above it). */
  triggerHeight: number;
}) {
  const t = useTranslations("Shell");
  const locale = useLocale();
  const me = useQuery(meQuery());
  const institution = useQuery(institutionQuery());
  const { signOut, busy, error } = useSignOut();
  const optionsCount = useRoleOptions().length;

  const height = 289 + (optionsCount > 1 ? 18 + 44 * optionsCount : 0) + (error ? 28 : 0);
  const name = me.data?.displayName ?? "";
  const roleLine = [t(`roles.${role}`), faculty ?? institution.data?.shortName]
    .filter(Boolean)
    .join(" · ");
  const end = align === "end";

  return (
    <PopoverMenu
      open={open}
      onClose={onClose}
      anchorRef={anchorRef}
      title={t("account.menu")}
      side="bottom"
      align={align}
      sideOffset={-(triggerHeight + 8)}
      alignOffset={-8}
      className="block"
    >
      <div className="relative" style={{ width: WIDTH, height }}>
        <svg
          aria-hidden="true"
          width={WIDTH}
          height={height}
          viewBox={`0 0 ${WIDTH} ${height}`}
          className="absolute inset-0 overflow-visible"
          style={{
            transform: end ? "scaleX(-1)" : undefined,
            filter:
              "drop-shadow(0 1px 2px var(--c-shadow)) drop-shadow(0 14px 24px #0000001A) drop-shadow(0 24px 48px #0000001F)",
          }}
        >
          <path d={outline(height)} fill="var(--c-raised)" stroke="var(--c-line)" strokeWidth={1} />
        </svg>
        <button
          type="button"
          onClick={onClose}
          data-menu-item=""
          data-motion="press"
          aria-label={t("account.close")}
          style={{ width: TAB - 16, left: end ? WIDTH - 8 - (TAB - 16) : 8 }}
          className="absolute top-2 flex h-[52px] items-center gap-3 rounded-[14px] py-1 text-left outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
        >
          <Avatar name={name} size={44} />
          <span className="flex min-w-0 flex-1 flex-col gap-px">
            <span className="flex items-center gap-1">
              <span className="truncate text-15 font-medium text-c-ink">{name}</span>
              <Icon name="chevron-up" size={13} className="shrink-0 text-c-text-2" />
            </span>
            <span className="truncate text-12 text-c-text-3">{roleLine}</span>
          </span>
        </button>
        <div className="absolute top-[86px] left-3.5 flex w-[292px] flex-col gap-2.5">
          <div className="flex items-center gap-2 pt-1 pr-1.5 pb-0.5 pl-1.5">
            <Icon name="mail" size={14} className="shrink-0 text-c-text-3" />
            <span className="truncate font-mono text-[10px] text-c-text-2">{me.data?.email}</span>
          </div>
          <RoleSwitcher current={{ role, faculty }} onDone={onClose} />
          <div className="flex flex-col rounded-[18px] bg-c-inset p-1">
            <Link
              href={settingsHref(locale)}
              onClick={onClose}
              data-menu-item=""
              data-motion="press"
              className={`${ROW} h-11 pr-3 pl-3.5`}
            >
              <Icon name="settings" size={17} />
              <span className="flex-1">{t("account.settings")}</span>
              <span className="font-mono text-[10px] text-c-text-3">
                {t("account.settingsHint")}
              </span>
            </Link>
            <div className="pr-3 pl-[43px]">
              <hr className="h-px border-0 bg-c-line" />
            </div>
            <Link
              href={settingsHref(locale)}
              onClick={onClose}
              data-menu-item=""
              data-motion="press"
              className={`${ROW} h-[52px] pr-3 pl-3.5`}
            >
              <Icon name="languages" size={17} />
              <span className="flex-1">{t("account.language")}</span>
              <span className="text-13 font-semibold text-c-ink">
                {t(`more.languageName.${locale === "en" ? "en" : "ro"}`)}
              </span>
            </Link>
          </div>
          <button
            type="button"
            disabled={busy}
            onClick={() => void signOut({ scope: "local" })}
            data-menu-item=""
            data-motion="lift press"
            className="shell-lift contour-hi flex h-11 items-center justify-center gap-2.5 rounded-full bg-c-raised text-15 font-medium text-c-ink outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
          >
            <Icon name="log-out" size={17} />
            {t("account.signOut")}
          </button>
          {error ? (
            <p role="alert" className="px-1.5 text-12 text-c-err-ink">
              {error}
            </p>
          ) : null}
        </div>
      </div>
    </PopoverMenu>
  );
}
