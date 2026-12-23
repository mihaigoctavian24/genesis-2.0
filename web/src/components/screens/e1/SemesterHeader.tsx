"use client";

import { useFormatter, useTranslations } from "next-intl";
import { ScreenHeading } from "@/components/shell/ScreenHeading";
import { hourOf } from "@/lib/format";
import { useInstitutionFormatter } from "@/lib/format/client";
import { roman } from "@/components/shell/roman";
import { useQuery } from "@tanstack/react-query";
import { meQuery } from "@/lib/query/resources";
import type { Dashboard } from "./model";
import { notStarted } from "./model";

/*
 * The title block of E1 (Pencil `HC` of `ArX8B` and of `rktrm`): the greeting from the hour in the institution's zone,
 * the date, and the state of the semester: the week while it runs, the opening date before it starts.
 */
export function SemesterHeader({ dashboard }: { dashboard: Dashboard | undefined }) {
  const t = useTranslations("Shell");
  const te = useTranslations("E1.notStarted");
  const me = useQuery(meQuery());
  const format = useInstitutionFormatter();
  const intl = useFormatter();
  const now = new Date();
  const hour = hourOf(now, format.timeZone);
  const part = hour < 12 ? "morning" : hour < 18 ? "day" : "evening";
  const firstName = me.data?.displayName.split(/\s+/)[0] ?? "";
  const semester = dashboard?.semester;
  let line: string | null = null;
  if (semester && dashboard) {
    if (notStarted(dashboard)) {
      const date = intl.dateTime(new Date(`${semester.startDate}T12:00:00`), {
        day: "numeric",
        month: "long",
        timeZone: format.timeZone,
      });
      line = te("subtitleDate", { roman: roman(semester.number), date });
    } else {
      line = t("loading.week", {
        roman: roman(semester.number),
        week: semester.currentWeek ?? 0,
        total: semester.weekCount,
      });
    }
  }
  const date = format.weekdayDate(now);
  const dateLine = date.charAt(0).toLocaleUpperCase() + date.slice(1);
  let eyebrow: string | undefined;
  if (semester && dashboard) {
    eyebrow = notStarted(dashboard)
      ? `${dateLine} · ${te("subtitle", { roman: roman(semester.number) })}`
      : te("eyebrow", { week: semester.currentWeek ?? 0, total: semester.weekCount });
  }
  return (
    <ScreenHeading
      {...(eyebrow ? { eyebrow } : {})}
      title={<span suppressHydrationWarning>{t(`heading.${part}`, { name: firstName })}</span>}
      subtitle={
        <span suppressHydrationWarning>
          {[date.charAt(0).toLocaleUpperCase() + date.slice(1), line].filter(Boolean).join(" · ")}
        </span>
      }
    />
  );
}
