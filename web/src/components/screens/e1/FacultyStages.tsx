"use client";

import { useFormatter, useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { Icon } from "@/components/shell/icons";
import { Pin, PalaceStage, useScale } from "./Palace";
import {
  STAGE_DOT,
  WINDOW_SLOTS,
  WINDOW_Y,
  publishedCount,
  type Dashboard,
  type Entry,
} from "./model";

/*
 * The hero of the command centre (Pencil `AxAJf` of `ArX8B`, `JnxAN` of S1 `fL2q1`): a 1000 x 440 stage with the title
 * chip at 24, 22, the KPI at 808, 22 (168 wide), the legend at 690, 146, the building and its pins, and, for the
 * selected faculty, the card at 24, 70 (146 wide) tied to its window by a leader line. The stage is scaled down below
 * 1000 px so a tablet shows the same picture.
 */

const CARD =
  "bg-c-raised bg-[linear-gradient(to_right,var(--c-sheen-0)_45%,var(--c-sheen)_100%)] shadow-[0_4px_0_var(--c-ledge-pin),0_18px_30px_#00000026,inset_0_2px_1px_var(--c-inner-hi)]";
const FLOAT = "bg-c-raised-b shadow-[0_1px_2px_var(--c-shadow),0_6px_16px_var(--c-shadow)]";

function FacultyNote({ entry, onClose }: { entry: Entry; onClose: () => void }) {
  const t = useTranslations("E1");
  return (
    <div
      data-motion="enter"
      data-testid="faculty-note"
      className={`enter-pop absolute top-[70px] left-6 flex w-[146px] flex-col gap-2.5 rounded-[22px] p-4 ${CARD}`}
    >
      <div className="flex items-center justify-between">
        <span className="font-mono text-12 font-semibold text-c-ink">{entry.code}</span>
        <button
          type="button"
          onClick={onClose}
          aria-label={t("cartela.close")}
          data-motion="press"
          className="shell-lift -mr-1.5 flex size-5 items-center justify-center rounded-full text-c-text-3 outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-ink"
        >
          <Icon name="x" size={12} />
        </button>
      </div>
      <p className="text-11 text-c-text-3">{entry.name}</p>
      <p className="text-12 font-medium text-c-ink">
        {entry.stage === "missing" ? t("cartela.missingState") : t(`stage.${entry.stage}`)}
      </p>
      <div className="flex flex-col">
        <span className="font-display text-34 font-medium tracking-[-0.5px] text-c-ink">
          {entry.done}
        </span>
        <span className="text-11 text-c-text-3">{t("cartela.steps", { total: entry.total })}</span>
      </div>
      <div className="flex h-2.5 gap-0.5 rounded-[5px] bg-c-inset p-0.5 shadow-[inset_0_2px_4px_#00000014]">
        <span
          className="h-1.5 rounded-[3px] bg-c-ink"
          style={{ width: entry.total ? `${(entry.done / entry.total) * 100}%` : 0 }}
        />
      </div>
      {entry.stage === "missing" ? (
        <p className="text-11 leading-[1.4] text-c-text-2">
          {t("cartela.missingHint", { code: entry.code })}
        </p>
      ) : null}
    </div>
  );
}

function Leader({ entry }: { entry: Entry }) {
  if (entry.slot === null) {
    return null;
  }
  const slot = WINDOW_SLOTS[entry.slot]!;
  const cx = slot.x + slot.w / 2;
  return (
    <>
      <svg
        aria-hidden="true"
        width="1000"
        height="440"
        viewBox="0 0 1000 440"
        className="pointer-events-none absolute top-0 left-0"
        fill="none"
      >
        <path
          d={`M170 130 C ${cx - 30} 130 ${cx} 150 ${cx} ${WINDOW_Y - 2}`}
          stroke="var(--c-ink)"
          strokeWidth="1.5"
        />
      </svg>
      <span
        aria-hidden="true"
        className="absolute top-[126px] left-[166px] size-2 rounded-full bg-c-ink"
      />
    </>
  );
}

function NotStartedOverlay({ dashboard }: { dashboard: Dashboard }) {
  const t = useTranslations("E1.notStarted");
  const format = useFormatter();
  const locale = useLocale();
  const date = format.dateTime(new Date(`${dashboard.semester.startDate}T12:00:00`), {
    day: "numeric",
    month: "long",
  });
  return (
    <div
      data-motion="enter"
      data-testid="not-started"
      className={`enter-pop absolute top-[70px] left-6 flex w-[146px] flex-col gap-2.5 rounded-[22px] p-4 ${CARD}`}
    >
      <span className="flex size-9 items-center justify-center rounded-full bg-c-inset text-c-text-2">
        <Icon name="calendar-cog" size={16} />
      </span>
      <p className="text-15 leading-[1.2] font-medium text-c-ink">{t("title")}</p>
      <p className="text-12 leading-[1.25] text-c-text-2">{t("description", { date })}</p>
      <Link
        href={`/${locale}/sg/semestru/current`}
        data-motion="lift press"
        className="shell-lift text-12 leading-[1.2] font-semibold text-c-ink"
      >
        {t("action")}
      </Link>
    </div>
  );
}

export function FacultyStages({
  dashboard,
  entries,
  selectedId,
  onSelect,
  onClose,
  compact = false,
}: {
  dashboard: Dashboard;
  entries: readonly Entry[];
  selectedId: string | null;
  onSelect: (facultyId: string) => void;
  onClose: () => void;
  /** The banner of a lost connection takes a line of the header: the frames shorten the stage to 422 px (N3). */
  compact?: boolean;
}) {
  const t = useTranslations("E1");
  const [ref, scale] = useScale(1000);
  const selected = entries.find((entry) => entry.facultyId === selectedId) ?? null;
  const published = publishedCount(entries);
  const idle = dashboard.semester.currentWeek == null;
  return (
    <div
      ref={ref}
      className="relative w-full shrink-0"
      style={{ height: (compact ? 422 : 440) * scale }}
      data-testid="hero"
    >
      <div
        className="absolute top-0 left-0 h-[440px] w-[1000px] origin-top-left"
        style={{ transform: scale < 1 ? `scale(${scale})` : undefined }}
      >
        <PalaceStage entries={entries} selectedId={selectedId} onSelect={onSelect}>
          {entries.map((entry) => (
            <Pin
              key={entry.facultyId}
              entry={entry}
              selected={entry.facultyId === selectedId}
              onSelect={() => onSelect(entry.facultyId)}
            />
          ))}
          {selected ? <Leader key={`leader-${selected.facultyId}`} entry={selected} /> : null}
          {selected ? (
            <FacultyNote key={selected.facultyId} entry={selected} onClose={onClose} />
          ) : null}
        </PalaceStage>
        <div
          className={`absolute top-[22px] left-6 flex h-[34px] items-center gap-2 rounded-[17px] px-3.5 ${FLOAT}`}
        >
          <Icon name="landmark" size={14} className="text-c-ink" />
          <span className="text-12 font-medium text-c-ink">{t("title")}</span>
        </div>
        <div
          className={`enter-rise absolute top-[22px] left-[808px] flex w-[168px] flex-col gap-0.5 rounded-[22px] p-4 ${FLOAT}`}
          data-motion="enter"
        >
          <span className="text-11 text-c-text-3">{t("kpi.label")}</span>
          <span className="flex items-end gap-1">
            <span className="font-display text-[44px] leading-none font-medium tracking-[-1px] text-c-ink">
              {published}
            </span>
            <span className="font-display text-20 text-c-text-3">
              {t("kpi.of", { total: entries.length })}
            </span>
          </span>
          <span className="flex gap-1 pt-1.5" aria-hidden="true">
            {entries.map((entry) => (
              <span
                key={entry.facultyId}
                className={`h-1.5 w-2.5 rounded-[3px] ${entry.published ? "bg-c-ink" : entry.stage === "missing" ? "bg-c-err" : "bg-c-warn"}`}
              />
            ))}
          </span>
        </div>
        <div
          className={`absolute top-[146px] left-[690px] flex h-[30px] items-center gap-3 rounded-[15px] px-3 text-11 text-c-text-2 ${FLOAT}`}
        >
          <span className="flex items-center gap-[5px]">
            <span className="h-[11px] w-[7px] rounded-[4px_4px_1px_1px] bg-[linear-gradient(to_bottom,#E4DCF0,#B9A8D3)]" />
            {t("legend.published")}
          </span>
          <span className="flex items-center gap-[5px]">
            <span className="h-[11px] w-[7px] rounded-[4px_4px_1px_1px] bg-[#46423F]" />
            {t("legend.draft")}
          </span>
          <span className="flex items-center gap-[5px]">
            <span className={`size-[7px] rounded-full ${STAGE_DOT.missing}`} />
            {t("legend.blocked")}
          </span>
        </div>
        {idle && !selected ? <NotStartedOverlay dashboard={dashboard} /> : null}
      </div>
    </div>
  );
}
