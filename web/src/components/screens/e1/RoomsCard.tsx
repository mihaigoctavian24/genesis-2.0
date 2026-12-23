"use client";

import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { Icon } from "@/components/shell/icons";
import { StateIcon } from "@/components/states/icons";
import type { Dashboard } from "./model";

/*
 * "Săli acum" (Pencil `E087D` of `ArX8B`; S1 `OXiGF`, N2 `n9m94`, N3 `sOFoh`): a raised card, 300 wide, radius 24,
 * padding 18, gap 12; the title in 13 / 500 c-text-2, the count in Geist Mono 11, the big figure in 44 / 500, a grid of
 * 12 px cells with 3 px gaps, the legend, and the 38 px action that opens the rooms screen. The aggregate carries the
 * number of active rooms and the SG bookings of the week, not the occupancy of the moment: the figure and the grid
 * therefore count rooms, not occupied rooms.
 */

export const RAISED =
  "bg-c-raised bg-[linear-gradient(to_right,var(--c-sheen-0)_45%,var(--c-sheen)_100%)] shadow-[0_5px_0_var(--c-ledge),0_14px_24px_#0000001A,inset_0_2px_1px_var(--c-inner-hi)]";

const MAX_CELLS = 60;

export function RoomsAction() {
  const t = useTranslations("E1.rooms");
  const locale = useLocale();
  return (
    <Link
      href={`/${locale}/sg/sali`}
      data-motion="lift press"
      className="shell-lift flex h-[38px] w-full items-center justify-center gap-2 rounded-[19px] bg-c-raised-a text-13 font-medium text-c-ink shadow-[0_1px_2px_var(--c-shadow),0_6px_16px_var(--c-shadow)] outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-ink"
    >
      <Icon name="door-open" size={15} />
      {t("action")}
    </Link>
  );
}

export function RoomsGrid({ count }: { count: number }) {
  const t = useTranslations("E1.rooms");
  const cells = Math.min(count, MAX_CELLS);
  return (
    <div
      role="img"
      aria-label={t("grid")}
      className="grid min-h-0 flex-1 content-center gap-[3px]"
      style={{ gridTemplateColumns: "repeat(15, minmax(0, 1fr))" }}
    >
      {Array.from({ length: cells }, (_, index) => (
        <span
          key={index}
          style={{ "--motion-order": Math.min(index, 20) } as React.CSSProperties}
          className="enter-fade h-3 rounded-[3px] bg-c-ok-soft"
        />
      ))}
    </div>
  );
}

export function RoomsCard({
  rooms,
  idle,
  failed,
  offline,
  onRetry,
}: {
  rooms: Dashboard["rooms"];
  /** The semester has not started: no occupancy yet (S1). */
  idle: boolean;
  /** The last refresh failed while older data is on screen (N2). */
  failed: boolean;
  /** No connection (N3). */
  offline: boolean;
  onRetry: () => void;
}) {
  const t = useTranslations("E1.rooms");
  const to = useTranslations("E1.offline");
  return (
    <section
      data-motion="enter lift"
      aria-label={t("title")}
      className={`enter-rise flex min-h-[260px] flex-1 flex-col gap-3 rounded-[24px] p-[18px] xl:w-[300px] xl:flex-none ${RAISED}`}
    >
      <div className="flex items-center justify-between">
        <h2 className="text-13 font-medium text-c-text-2">{t("title")}</h2>
        {failed ? (
          <span className="flex h-5 items-center gap-1 rounded-[10px] bg-c-warn-soft px-2 text-10 font-semibold text-c-ink">
            <StateIcon name="clock" className="size-[11px]" />
            {t("stale")}
          </span>
        ) : (
          <span className="font-mono text-11 text-c-text-3">
            {t("count", { count: rooms.activeRooms })}
          </span>
        )}
      </div>
      {idle ? (
        <div className="flex flex-1 flex-col items-center justify-center gap-2.5 py-1.5">
          <span className="flex size-12 items-center justify-center rounded-full bg-c-inset text-c-ok outline outline-1 -outline-offset-[0.5px] outline-c-line">
            <Icon name="door-open" size={22} />
          </span>
          <p className="text-center text-15 font-medium text-c-ink">{t("notStarted")}</p>
        </div>
      ) : (
        <>
          <div className="flex items-end gap-2.5">
            <span className="font-display text-[44px] leading-none font-medium tracking-[-1px] text-c-ink">
              {rooms.activeRooms}
            </span>
            <span className="flex-1 text-11 leading-[1.4] text-c-text-2">
              {t("big")} · {t("bookings", { count: rooms.sgBookingsThisWeek })}
            </span>
          </div>
          {failed ? (
            <div
              role="alert"
              data-motion="enter"
              className="enter-drop flex flex-1 items-center gap-2 self-stretch rounded-[14px] bg-c-err-soft py-2 pr-2 pl-3"
            >
              <StateIcon name="triangle-alert" className="size-[15px] flex-none text-c-err" />
              <p className="flex-1 text-12 font-medium text-c-ink">{t("error")}</p>
              <button
                type="button"
                onClick={onRetry}
                data-motion="lift press"
                className="shell-lift h-8 flex-none rounded-full bg-c-raised px-3 text-12 font-medium text-c-ink shadow-(--shadow-panel)"
              >
                {t("retry")}
              </button>
            </div>
          ) : rooms.activeRooms > 0 ? (
            <>
              <RoomsGrid count={rooms.activeRooms} />
              <div className="flex justify-between text-11 text-c-text-2">
                <span className="flex items-center gap-[5px]">
                  <span className="size-2 rounded-[2px] bg-c-ok-soft" />
                  {t("legendActive")}
                  <b className="font-mono font-semibold text-c-ink">{rooms.activeRooms}</b>
                </span>
                <span className="flex items-center gap-[5px]">
                  <span className="size-2 rounded-[2px] bg-c-ink" />
                  {t("legendBooked")}
                  <b className="font-mono font-semibold text-c-ink">{rooms.sgBookingsThisWeek}</b>
                </span>
              </div>
            </>
          ) : (
            <p className="flex-1 text-12 text-c-text-2">{t("none")}</p>
          )}
        </>
      )}
      <RoomsAction />
      {offline ? (
        <p className="flex items-center gap-[5px] text-11 text-c-warn">
          <StateIcon name="triangle-alert" className="size-3 flex-none" />
          {to("rooms")}
        </p>
      ) : null}
    </section>
  );
}
