"use client";

import dynamic from "next/dynamic";
import { useTranslations } from "next-intl";
import { useRef, useState, type ReactNode } from "react";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { preloadOn } from "./lazy";

const loadAccountMenu = () => import("./AccountMenu");
const AccountMenu = dynamic(() => loadAccountMenu().then((module) => module.AccountMenu), {
  ssr: false,
});

/**
 * The element a person clicks to open the account menu: the name row of the panel, or the portrait of a header
 * that has no panel. It renders with the page; the menu itself (Radix and the card) is fetched on the first hover,
 * focus or touch and mounted on the first click, then kept so that it animates out when it closes (R-UI-6).
 */
export function AccountTrigger({
  role,
  faculty,
  align,
  triggerHeight,
  iconOnly = false,
  className,
  children,
}: {
  role: ActiveRoleName;
  faculty: string | null;
  align: "start" | "end";
  triggerHeight: number;
  /** The trigger has no text of its own (a portrait), so it needs an accessible name. */
  iconOnly?: boolean;
  className: string;
  children: ReactNode;
}) {
  const t = useTranslations("Shell");
  const ref = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const [seen, setSeen] = useState(false);

  return (
    <>
      <button
        ref={ref}
        type="button"
        aria-haspopup="dialog"
        aria-expanded={open}
        aria-label={iconOnly ? t("account.open") : undefined}
        data-motion="lift press"
        data-shell-region="account"
        onClick={() => {
          setSeen(true);
          setOpen((current) => !current);
        }}
        {...preloadOn(loadAccountMenu)}
        className={className}
      >
        {children}
      </button>
      {seen ? (
        <AccountMenu
          open={open}
          onClose={() => setOpen(false)}
          anchorRef={ref}
          role={role}
          faculty={faculty}
          align={align}
          triggerHeight={triggerHeight}
        />
      ) : null}
    </>
  );
}
