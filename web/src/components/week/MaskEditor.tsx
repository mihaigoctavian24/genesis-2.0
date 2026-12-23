"use client";

import { useTranslations } from "next-intl";
import { useRef, useState, type CSSProperties, type KeyboardEvent } from "react";
import { deriveBadge, ALL_WEEKS } from "@/lib/week-mask";
import {
  PRESET_IDS,
  badgeCode,
  maskFromSeries,
  maskValue,
  nextFocusIndex,
  presetMask,
  toggleWeek,
  type PresetId,
  type SeriesWeeks,
} from "./logic";

/*
 * Pencil: x2vir "Dialog · MaskEditor" inside A7.2 "MaskEditor" (F4INe, desktop light QxO9z). The editor sits on the
 * contrast surface: header mfIhI/GVjDi (Inter 12 / 600 and mono 11 count), week buttons h3x44V (26 px high, 6 px
 * radius, 3 px gap, c-lime when active, #FFFFFF14 otherwise, mono 10), parity row Wq3Fo (14 px, mono 10), presets
 * hfSID (38 px pills, 19 px radius, #FFFFFF33 border, the active one on c-rail-active-fill), result wdXAt (lime 12 / 600).
 */
export interface MaskEditorValue {
  hex: string;
  weeks: number[];
}

export function MaskEditor({
  value,
  weekCount,
  required,
  onChange,
}: {
  value: SeriesWeeks;
  weekCount: number;
  /** The number of sessions the plan asks for, shown in the result line. */
  required?: number;
  onChange?: (value: MaskEditorValue) => void;
}) {
  const t = useTranslations("Components.week");
  const [mask, setMask] = useState(() => maskFromSeries(value));
  const [focused, setFocused] = useState(0);
  const cells = useRef<(HTMLButtonElement | null)[]>([]);
  const period = (1n << BigInt(weekCount)) - 1n;
  const active = Array.from({ length: weekCount }, (_, i) => ((mask >> BigInt(i)) & 1n) === 1n);
  const count = active.filter(Boolean).length;
  const code = badgeCode(deriveBadge(mask & ALL_WEEKS, period, null, 1));

  const update = (next: bigint) => {
    setMask(next);
    onChange?.(maskValue(next));
  };

  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const target = nextFocusIndex(event.key, index, weekCount);
    if (target === null) {
      return;
    }
    event.preventDefault();
    setFocused(target);
    cells.current[target]?.focus();
  };

  return (
    <div
      role="group"
      aria-label={t("editor.group")}
      className="flex w-full flex-col gap-2"
      data-motion="enter"
    >
      <div className="flex w-full items-center">
        <span className="flex-1 font-ui text-12 font-semibold text-c-on-contrast">
          {t("editor.title", { count: weekCount })}
        </span>
        <span className="font-mono text-11 text-c-on-contrast-2">
          {t("editor.count", { active: count, total: weekCount })}
          {code === null ? "" : ` · ${t(`badge.${code}`)}`}
        </span>
      </div>
      <div className="flex w-full gap-[3px]" data-motion="stagger">
        {active.map((on, index) => {
          const week = index + 1;
          return (
            <button
              key={week}
              type="button"
              ref={(node) => {
                cells.current[index] = node;
              }}
              aria-pressed={on}
              aria-label={t("editor.weekLabel", {
                week,
                parity: t(week % 2 === 1 ? "parity.odd" : "parity.even"),
                state: t(on ? "state.active" : "state.inactive"),
              })}
              tabIndex={index === focused ? 0 : -1}
              onFocus={() => setFocused(index)}
              onKeyDown={(event) => onKeyDown(event, index)}
              onClick={() => update(toggleWeek(mask, week))}
              data-motion="press"
              style={{ "--motion-order": index } as CSSProperties}
              className={`enter-fade flex h-[26px] min-w-0 flex-1 items-center justify-center rounded-md font-mono text-10 transition-colors duration-(--motion-enter) active:scale-(--motion-press) ${
                on
                  ? "bg-c-lime font-semibold text-c-on-lime"
                  : "bg-[#ffffff14] text-c-on-contrast-2"
              }`}
            >
              {week}
            </button>
          );
        })}
      </div>
      <div aria-hidden="true" className="flex h-3.5 w-full gap-[3px]">
        {active.map((_, index) => (
          <span
            key={index}
            className="flex h-3.5 flex-1 items-center justify-center font-mono text-10 text-c-on-contrast-2"
          >
            {t(index % 2 === 0 ? "badge.I" : "badge.P")}
          </span>
        ))}
      </div>
      <div role="group" aria-label={t("editor.presets")} className="flex w-full flex-wrap gap-1.5">
        {PRESET_IDS.map((id: PresetId) => {
          const on = presetMask(id, weekCount) === mask;
          return (
            <button
              key={id}
              type="button"
              aria-pressed={on}
              aria-label={t(`editor.presetLabel.${id}`)}
              onClick={() => update(presetMask(id, weekCount))}
              data-motion="press lift"
              className={`flex h-[38px] items-center justify-center rounded-[19px] border px-3 font-ui text-12 font-medium text-c-on-contrast transition-colors duration-(--motion-enter) active:scale-(--motion-press) ${
                on ? "border-c-rail-active-sheen bg-c-rail-active-fill" : "border-[#ffffff33]"
              }`}
            >
              {t(`editor.preset.${id}`)}
            </button>
          );
        })}
      </div>
      <p
        role="status"
        className="flex w-full items-center gap-2 font-ui text-12 font-semibold text-c-lime"
      >
        {required === undefined
          ? t("editor.resultFree", { count })
          : t("editor.result", { count, required })}
      </p>
    </div>
  );
}
