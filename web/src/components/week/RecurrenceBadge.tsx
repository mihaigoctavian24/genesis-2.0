import { useTranslations } from "next-intl";
import { deriveBadge, maskFromSeries, badgeCode, type SeriesWeeks } from "./logic";

/*
 * Pencil: MBuKP/EAsnR (the badge of a table row in A7.2 "Lista ofertelor", H1ZQWl): a 24 px pill, 12 px radius,
 * 8 px side padding, c-inset fill, Inter 11 / 600 in c-ink. The code is derived from the mask (ADR-0003).
 */
export function RecurrenceBadge({
  series,
  periodWeeks,
  periodCode = null,
  meetingsPerWeek = 1,
}: {
  series: SeriesWeeks;
  /** The weeks of the delivery period the series lives in (1-based). */
  periodWeeks: readonly number[];
  periodCode?: string | null;
  meetingsPerWeek?: number;
}) {
  const t = useTranslations("Components.week.badge");
  const periodMask = maskFromSeries({ weeks: periodWeeks });
  const badge = deriveBadge(maskFromSeries(series), periodMask, periodCode, meetingsPerWeek);
  const code = badgeCode(badge);
  const kind = code ?? (badge.kind === "single" ? "single" : "custom");
  const values = { week: badge.singleWeek ?? 0, count: badge.weekCount };
  const label = [t(`label.${kind}`, values), badge.doubled ? t("label.doubled") : null]
    .filter((part) => part !== null)
    .join(", ");
  return (
    <span
      data-motion="enter"
      data-badge={kind}
      aria-label={label}
      title={label}
      className="enter-fade inline-flex h-6 items-center gap-1 rounded-[12px] bg-c-inset px-2 font-ui text-11 font-semibold text-c-ink"
    >
      <span aria-hidden="true">{t(kind, values)}</span>
      {badge.doubled ? <span aria-hidden="true">{t("doubled")}</span> : null}
    </span>
  );
}
