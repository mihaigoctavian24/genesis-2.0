import { useTranslations } from "next-intl";
import { deriveStrip } from "@/lib/week-mask";
import { maskFromSeries, type SeriesWeeks } from "./logic";

/*
 * Pencil: toedk / r165Qv (the "Săptămânile" cell of a row in A7.2 "Lista ofertelor", H1ZQWl): one cell per week,
 * 3 px gap, cells 12 px high with a 3 px radius, c-lime when the series meets that week and c-inset when it does not.
 */
export function WeekStrip({
  series,
  weekCount,
  periodCode = null,
}: {
  series: SeriesWeeks;
  weekCount: number;
  periodCode?: string | null;
}) {
  const t = useTranslations("Components.week");
  const strip = deriveStrip(maskFromSeries(series), weekCount, periodCode);
  return (
    <div
      role="group"
      aria-label={t("strip.label")}
      className="flex w-full gap-[3px]"
      data-motion="stagger"
    >
      {strip.cells.map((active, index) => (
        <span
          key={index}
          role="img"
          aria-label={t("strip.cell", {
            week: index + 1,
            state: t(active ? "state.active" : "state.inactive"),
          })}
          data-active={active}
          data-module-end={strip.moduleSeparatorAfter === index + 1 ? "" : undefined}
          style={{ "--motion-order": index } as React.CSSProperties}
          className={`enter-fade h-3 flex-1 rounded-[3px] ${active ? "bg-c-lime" : "bg-c-inset"}`}
        />
      ))}
    </div>
  );
}
