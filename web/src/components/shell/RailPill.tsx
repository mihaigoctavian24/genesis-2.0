"use client";

import { useQuery } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { dashboardQuery } from "@/lib/query/aggregates";
import { roman } from "./roman";

/** The semester in progress, from the command-centre aggregate the layout prefetched. */
function SemesterSuffix() {
  const t = useTranslations("Shell");
  const number = useQuery(dashboardQuery()).data?.semester.number;
  return number === undefined ? null : ` · ${t("app.semester", { roman: roman(number) })}`;
}

/** The vertical label of the rail: the app and, for the general secretariat, the semester ("GENESIS 2.0 · SEM. I"). */
export function RailPill({ withSemester }: { withSemester: boolean }) {
  const t = useTranslations("Shell");
  return (
    <span className="font-mono text-[9px] tracking-[1.5px] whitespace-nowrap text-c-text-3 rotate-180 [writing-mode:vertical-rl]">
      {t("app.name")}
      {withSemester ? <SemesterSuffix /> : null}
    </span>
  );
}
