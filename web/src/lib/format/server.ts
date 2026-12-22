import { getFormatter } from "next-intl/server";
import { INSTITUTION_TIME_ZONE, resolveTimeZone } from "./index";

/** The next-intl formatter of the request, pinned to the institution's zone (server components). */
export async function getInstitutionFormatter(institutionTimeZone?: string | null) {
  const timeZone = resolveTimeZone(institutionTimeZone ?? INSTITUTION_TIME_ZONE);
  const format = await getFormatter();
  return {
    timeZone,
    time: (value: Date) => format.dateTime(value, "time", { timeZone }),
    dateTime: (value: Date) => format.dateTime(value, "dateTime", { timeZone }),
    short: (value: Date) => format.dateTime(value, "short", { timeZone }),
    percent: (value: number) => format.number(value, "percent"),
  };
}
