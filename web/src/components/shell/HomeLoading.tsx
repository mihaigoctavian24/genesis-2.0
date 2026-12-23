"use client";

import { useQuery } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { useInstitutionFormatter } from "@/lib/format/client";
import { hourOf } from "@/lib/format";
import { dashboardQuery } from "@/lib/query/aggregates";
import { meQuery } from "@/lib/query/resources";
import { roman } from "./roman";
import { ScreenHeading } from "./ScreenHeading";

/** The greeting of the command centre: the title and the line of the date and the week, from the cached `/me` and dashboard. */
export function HomeHeading() {
  const t = useTranslations("Shell");
  const me = useQuery(meQuery());
  const dashboard = useQuery(dashboardQuery());
  const format = useInstitutionFormatter();
  const now = new Date();
  const hour = hourOf(now, format.timeZone);
  const part = hour < 12 ? "morning" : hour < 18 ? "day" : "evening";
  const firstName = me.data?.displayName.split(/\s+/)[0] ?? "";
  const semester = dashboard.data?.semester;
  const weekLine =
    semester?.currentWeek == null
      ? null
      : t("loading.week", {
          roman: roman(semester.number),
          week: semester.currentWeek,
          total: semester.weekCount,
        });
  const date = format.weekdayDate(now);
  return (
    <ScreenHeading
      title={<span suppressHydrationWarning>{t(`heading.${part}`, { name: firstName })}</span>}
      subtitle={
        <span suppressHydrationWarning>
          {[date.charAt(0).toLocaleUpperCase() + date.slice(1), weekLine]
            .filter(Boolean)
            .join(" · ")}
        </span>
      }
    />
  );
}

/** A card that rests on the surface while its content loads: the raised card of the frames, empty. */
export function LoadingCard({ className = "" }: { className?: string }) {
  return (
    <div
      aria-hidden="true"
      className={`skeleton rounded-[24px] bg-c-raised bg-[linear-gradient(to_right,var(--c-sheen-0)_45%,var(--c-sheen)_100%)] shadow-(--shadow-card) ${className}`}
    />
  );
}

/**
 * The loading state of the command centre (E1 · S3 `rNiyV`): the heading is real, the scene and the cards are
 * placeholders. Plan 12 replaces the placeholders with the screen; this stays as its `loading.tsx`.
 */
export function HomeLoading() {
  const t = useTranslations("Shell");
  return (
    <>
      <HomeHeading />
      <div role="status" aria-label={t("loading.label")} className="contents">
        <div className="hidden min-h-0 flex-1 flex-col gap-4 md:flex">
          <div
            aria-hidden="true"
            className="skeleton h-[392px] shrink-0 rounded-[26px] bg-c-inset/60 xl:h-[440px]"
          />
          <div className="flex min-h-0 flex-1 gap-4 xl:h-[287px] xl:flex-none xl:shrink-0">
            <LoadingCard className="flex-1 xl:w-[300px] xl:flex-none" />
            <div
              aria-hidden="true"
              className="skeleton flex-1 rounded-[24px] bg-c-contrast shadow-[0_14px_28px_#0000002E]"
            />
            <LoadingCard className="hidden w-[300px] xl:block" />
          </div>
        </div>
        <div className="flex flex-col gap-3 px-4 md:hidden">
          <LoadingCard className="h-[268px]" />
          <div className="flex gap-2.5">
            <LoadingCard className="h-[49px] flex-1" />
            <LoadingCard className="h-[49px] flex-1" />
            <LoadingCard className="h-[49px] flex-1" />
          </div>
          <div aria-hidden="true" className="mt-2 flex items-center justify-center gap-1.5">
            <span className="h-1.5 w-[18px] rounded-full bg-c-ink" />
            <span className="h-1.5 w-1.5 rounded-full bg-c-ink/20" />
            <span className="h-1.5 w-1.5 rounded-full bg-c-ink/20" />
            <span className="h-1.5 w-1.5 rounded-full bg-c-ink/20" />
          </div>
        </div>
      </div>
    </>
  );
}
