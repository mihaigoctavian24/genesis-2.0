"use client";

import { useQuery } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { hourOf } from "@/lib/format";
import { useInstitutionFormatter } from "@/lib/format/client";
import { facultiesQuery } from "@/lib/query/reference";
import { meQuery } from "@/lib/query/resources";
import { LoadingCard } from "./HomeLoading";
import { ScreenHeading } from "./ScreenHeading";

/**
 * The loading state of the faculty workshop (A1 · 6 `nHPPr`, desktop `o15da`/`t5FOo`, phone `vEWcO`/`x1VCW`): the
 * heading is real (desktop: "Atelier" over the faculty and the date; phone: the greeting over "Secretariat IM"), the
 * scene, the status strip and the cards are placeholders that keep the shape of the frame (the scene 350 px, the
 * three cards of the lower row with the middle one dark). Plan 06-18 builds the screen in their place and keeps
 * this as its `loading.tsx`.
 */
export function WorkshopLoading({ code }: { code: string }) {
  const t = useTranslations("Shell");
  const me = useQuery(meQuery());
  const faculties = useQuery(facultiesQuery());
  const format = useInstitutionFormatter();
  const now = new Date();
  const hour = hourOf(now, format.timeZone);
  const part = hour < 12 ? "morning" : hour < 18 ? "day" : "evening";
  const firstName = me.data?.displayName.split(/\s+/)[0] ?? "";
  const faculty = faculties.data?.find(
    (candidate) => candidate.shortCode.toLocaleUpperCase() === code.toLocaleUpperCase(),
  );
  const shortCode = faculty?.shortCode ?? code.toLocaleUpperCase();
  const date = format.weekdayDate(now);
  return (
    <>
      <ScreenHeading
        title={
          <>
            <span className="md:hidden" suppressHydrationWarning>
              {t(`heading.${part}`, { name: firstName })}
            </span>
            <span className="max-md:hidden">{t("loading.workshopTitle")}</span>
          </>
        }
        eyebrow={t("loading.facultyEyebrow", { code: shortCode })}
        subtitle={
          <span suppressHydrationWarning>
            {[
              faculty ? t("panel.project", { code: shortCode, name: faculty.name }) : shortCode,
              date,
            ]
              .filter(Boolean)
              .join(" · ")}
          </span>
        }
      />
      <div role="status" aria-label={t("loading.workshop")} className="contents">
        <div className="hidden min-h-0 flex-1 flex-col gap-4 md:flex">
          <div
            aria-hidden="true"
            className="skeleton h-[350px] shrink-0 rounded-[26px] bg-c-inset/60"
          />
          <div aria-hidden="true" className="flex gap-3">
            {[0, 1, 2].map((index) => (
              <LoadingCard key={index} className="h-10 flex-1 !rounded-[18px]" />
            ))}
          </div>
          <div className="flex min-h-0 flex-1 gap-4">
            <LoadingCard className="flex-1" />
            <div
              aria-hidden="true"
              className="skeleton flex-1 rounded-[24px] bg-c-contrast shadow-[0_14px_28px_#0000002E]"
            />
            <LoadingCard className="flex-1" />
          </div>
        </div>
        <div className="flex flex-col gap-3 px-4 md:hidden">
          <LoadingCard className="h-[344px]" />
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
