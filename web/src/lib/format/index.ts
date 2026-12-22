import type { Formats } from "next-intl";

/**
 * The institution's time zone: the single place the literal lives (D-43). Dates and times are shown in it, not in
 * the device's zone. `InstitutionDto.timeZone` overrides it through `resolveTimeZone`.
 */
export const INSTITUTION_TIME_ZONE = "Europe/Bucharest";

/** The zone to format in: the institution's own when its record is loaded, else the default above. */
export function resolveTimeZone(institutionTimeZone?: string | null): string {
  return institutionTimeZone && institutionTimeZone.trim() !== ""
    ? institutionTimeZone
    : INSTITUTION_TIME_ZONE;
}

/** Named formats: screens ask for `short` or `time`, never for ad-hoc options. Clock times are 24 h. */
export const FORMATS = {
  dateTime: {
    short: { day: "numeric", month: "short" },
    long: { weekday: "long", day: "numeric", month: "long", year: "numeric" },
    weekdayDate: { weekday: "long", day: "numeric", month: "long" },
    time: { hour: "2-digit", minute: "2-digit", hourCycle: "h23" },
    dateTime: {
      day: "numeric",
      month: "short",
      hour: "2-digit",
      minute: "2-digit",
      hourCycle: "h23",
    },
  },
  number: {
    percent: { style: "percent", minimumFractionDigits: 0, maximumFractionDigits: 2 },
  },
} as const satisfies Formats;

const INTL_LOCALE: Record<string, string> = { ro: "ro-RO", en: "en-GB" };

function intlLocale(locale: string): string {
  return INTL_LOCALE[locale] ?? locale;
}

/** `10:00` style date and time in the institution's zone, for places that have no `useFormatter` (workers, tests). */
export function formatDateTime(
  date: Date,
  locale: string,
  timeZone: string = INSTITUTION_TIME_ZONE,
): string {
  return new Intl.DateTimeFormat(intlLocale(locale), {
    ...FORMATS.dateTime.dateTime,
    timeZone,
  }).format(date);
}

/** The clock time alone (`11:30`), 24 h, in the institution's zone. */
export function formatTime(
  date: Date,
  locale: string,
  timeZone: string = INSTITUTION_TIME_ZONE,
): string {
  return new Intl.DateTimeFormat(intlLocale(locale), {
    ...FORMATS.dateTime.time,
    timeZone,
  }).format(date);
}

/** The hour of the day (0–23) in the institution's zone, for greetings. */
export function hourOf(date: Date, timeZone: string = INSTITUTION_TIME_ZONE): number {
  const hour = new Intl.DateTimeFormat("en-GB", {
    hour: "numeric",
    hourCycle: "h23",
    timeZone,
  }).format(date);
  return Number(hour) % 24;
}
