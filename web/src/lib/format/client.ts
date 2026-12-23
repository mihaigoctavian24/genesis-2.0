"use client";

import { useQuery } from "@tanstack/react-query";
import { useFormatter } from "next-intl";
import { institutionQuery } from "@/lib/query/resources";
import { resolveTimeZone } from "./index";

/** The next-intl formatter in the browser, in the zone of the institution's record (cache only, no fetch). */
export function useInstitutionFormatter() {
  const { data } = useQuery(institutionQuery({ enabled: false }));
  const timeZone = resolveTimeZone(data?.timeZone);
  const format = useFormatter();
  return {
    timeZone,
    time: (value: Date) => format.dateTime(value, "time", { timeZone }),
    dateTime: (value: Date) => format.dateTime(value, "dateTime", { timeZone }),
    weekdayDate: (value: Date) => format.dateTime(value, "weekdayDate", { timeZone }),
    short: (value: Date) => format.dateTime(value, "short", { timeZone }),
    percent: (value: number) => format.number(value, "percent"),
  };
}
