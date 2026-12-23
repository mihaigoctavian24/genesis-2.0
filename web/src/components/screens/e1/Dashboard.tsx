"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { useMemo, useState } from "react";
import { LoadError } from "@/components/states/LoadError";
import { Icon } from "@/components/shell/icons";
import { useConnectionState } from "@/components/states/connection";
import { useInstitutionFormatter } from "@/lib/format/client";
import { dashboardQuery } from "@/lib/query/aggregates";
import { facultiesQuery } from "@/lib/query/reference";
import { EscalationsCard, ForceMajeureCard } from "./Cards";
import { FacultyStages } from "./FacultyStages";
import { PhoneDeck } from "./PhoneDeck";
import { RoomsCard } from "./RoomsCard";
import { SemesterHeader } from "./SemesterHeader";
import { defaultSelection, entriesOf, notStarted } from "./model";
import { HomeLoading } from "@/components/shell/HomeLoading";

/*
 * E1, the command centre of the general secretariat (SRS-IAM-09), from the single aggregate `dashboardQuery("current")`
 * the page prefetched: the semester, the stage of every faculty, the rooms, and the sections that have no source yet
 * (force majeure, escalations, generations), which show the empty states of the frames. Pencil: section `kupNJ`.
 */
/** The header action of a semester that has not started (Pencil `Semestru` of `rktrm`): opens its setup. */
function SetupAction() {
  const t = useTranslations("E1.notStarted");
  const locale = useLocale();
  return (
    <Link
      href={`/${locale}/sg/semestru/current`}
      data-motion="lift press"
      className="shell-lift absolute top-6 right-[78px] z-10 hidden h-[42px] items-center gap-2.5 rounded-[21px] bg-c-contrast py-1 pr-5 pl-1 text-14 font-medium text-c-on-contrast md:flex"
    >
      <span className="flex size-[34px] items-center justify-center rounded-full bg-c-lime text-c-on-lime">
        <Icon name="calendar-cog" size={16} />
      </span>
      {t("setup")}
    </Link>
  );
}

export function Dashboard() {
  const t = useTranslations("E1");
  const dashboard = useQuery(dashboardQuery());
  const faculties = useQuery(facultiesQuery());
  const connection = useConnectionState();
  const format = useInstitutionFormatter();
  const data = dashboard.data;
  const entries = useMemo(
    () => (data ? entriesOf(data, faculties.data) : []),
    [data, faculties.data],
  );
  const [chosen, setChosen] = useState<string | null | undefined>(undefined);
  const selectedId = chosen === undefined ? null : chosen;
  const phoneSelected = chosen ?? defaultSelection(entries);

  if (dashboard.isPending) {
    return <HomeLoading />;
  }
  if (!data) {
    return (
      <>
        <SemesterHeader dashboard={undefined} />
        <div className="px-4 md:px-0">
          <LoadError
            error={dashboard.error}
            what={t("loadError")}
            onRetry={() => void dashboard.refetch()}
          />
        </div>
      </>
    );
  }
  const idle = notStarted(data);
  const since =
    dashboard.dataUpdatedAt > 0 ? format.time(new Date(dashboard.dataUpdatedAt)) : undefined;
  const offline = connection !== "online";
  const failed = dashboard.isError;
  return (
    <>
      <SemesterHeader dashboard={data} />
      {idle ? <SetupAction /> : null}
      {offline ? (
        <p
          role="status"
          data-motion="enter"
          className="enter-drop -mt-3 flex items-center gap-[5px] px-5 text-11 font-medium text-c-warn md:mt-0 md:px-0"
        >
          <Icon name="wifi-off" size={12} />
          {since ? t("offline.banner", { time: since }) : t("offline.bannerNoTime")}
        </p>
      ) : null}
      <div className="hidden min-h-0 flex-1 flex-col gap-4 md:flex">
        <FacultyStages
          dashboard={data}
          entries={entries}
          selectedId={selectedId}
          onSelect={(id) => setChosen(id === selectedId ? null : id)}
          onClose={() => setChosen(null)}
          compact={offline}
        />
        <div className="flex min-h-0 flex-1 flex-wrap gap-4 xl:flex-nowrap">
          <EscalationsCard items={data.escalations} />
          <ForceMajeureCard items={data.forceMajeure} offline={offline} />
          <RoomsCard
            rooms={data.rooms}
            idle={idle}
            failed={failed}
            offline={offline}
            onRetry={() => void dashboard.refetch()}
          />
        </div>
      </div>
      <PhoneDeck
        dashboard={data}
        entries={entries}
        selectedId={phoneSelected}
        onSelect={(id) => setChosen(id)}
        idle={idle}
      />
    </>
  );
}
