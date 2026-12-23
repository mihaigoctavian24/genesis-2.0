"use client";

import { useTranslations } from "next-intl";
import { ArrowRightIcon } from "@/components/auth/icons";
import { StateIcon } from "./icons";

/*
 * Pencil: H3A8A1, SC 2a-2c (412); the notice b3ggyP of iTGFH (2a): vertical, gap 10, padding 12 14, 16 px radius,
 * c-warn-soft; the message (icon 16 c-warn-ink, text Inter 12.5 / 500 c-ink), the "Varianta ta" box SuMJQ (padding 8 12,
 * 12 px radius, c-raised, caption mono 9.5 c-text-3, value Inter 12.5) and the actions, right aligned, gap 8: "Renunță"
 * (32 px, 16 px radius, c-line outline, 12 / 500) and "Aplică din nou" (the lime pill, 12 / 600, 18 px dark disc with
 * the lime arrow). Reapplying sends the change again with the new ETag; that is the screen's `onReapply`.
 */
export function StaleConflict({
  message,
  yours,
  onDismiss,
  onReload,
  onReapply,
}: {
  /** Who changed what in the meantime, naming the object ("Ana Moldovan a schimbat între timp rezervarea ..."). */
  message: string;
  /** The person's own unsaved version, shown so nothing they typed is lost. */
  yours?: string;
  onDismiss?: () => void;
  onReload?: () => void;
  onReapply: () => void;
}) {
  const t = useTranslations("States.conflict");
  return (
    <div
      role="alert"
      data-motion="enter"
      className="enter-pop flex w-full flex-col gap-2.5 rounded-2xl bg-c-warn-soft px-3.5 py-3"
    >
      <div className="flex w-full gap-2.5">
        <StateIcon name="triangle-alert" className="size-4 flex-none text-c-warn-ink" />
        <p className="flex-1 font-ui text-[12.5px] font-medium text-c-ink">{message}</p>
      </div>
      {yours === undefined ? null : (
        <div className="flex w-full flex-col gap-0.5 rounded-xl bg-c-raised px-3 py-2">
          <span className="font-mono text-[9.5px] text-c-text-3 uppercase">{t("yours")}</span>
          <span className="font-ui text-[12.5px] text-c-ink">{yours}</span>
        </div>
      )}
      <div className="flex w-full justify-end gap-2">
        {onDismiss === undefined ? null : (
          <button
            type="button"
            onClick={onDismiss}
            data-motion="lift press"
            className="shell-lift h-8 rounded-2xl px-3 font-ui text-12 font-medium text-c-ink outline outline-1 -outline-offset-[0.5px] outline-c-line"
          >
            {t("dismiss")}
          </button>
        )}
        {onReload === undefined ? null : (
          <button
            type="button"
            onClick={onReload}
            data-motion="lift press"
            className="shell-lift h-8 rounded-2xl px-3 font-ui text-12 font-medium text-c-ink outline outline-1 -outline-offset-[0.5px] outline-c-line"
          >
            {t("reload")}
          </button>
        )}
        <button
          type="button"
          onClick={onReapply}
          data-motion="lift press nudge"
          className="lime-button rim !h-8 !gap-2 !rounded-2xl !pr-[7px] !pl-3 !text-12"
        >
          {t("reapply")}
          <span
            data-lime-arrow
            className="flex size-[18px] items-center justify-center rounded-full bg-c-on-lime text-c-lime"
          >
            <ArrowRightIcon className="size-[9px]" />
          </span>
        </button>
      </div>
    </div>
  );
}
