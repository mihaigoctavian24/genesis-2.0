"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { PALACE, STAGE_DOT, VIVID, WINDOW_SLOTS, WINDOW_Y, type Entry } from "./model";

/*
 * The building of the command centre (E1): one window per faculty, lit when its timetable is published, dark while it
 * is in progress, dark with a red halo when its data is missing. Pencil: hero `AxAJf` of `ArX8B` (1000 x 440): the image
 * `Palat HD` at 83, 73.75 (840.68 x 334.83), the glass `Geam XX` 1 px inside the window image (31.8 to 33.3 wide, 100.9
 * high, the arch radius half the width, 3 px below), a 1.5 px #F3EEE6 outer stroke, inner shadow `0 4 6`, the mullion
 * and the transom 1.5 px at y 37, the reflection an ellipse 6 x 28 at 4, 8; the pins 60 x 24 with a 7 px dot. The glass
 * is drawn at the size of the frame and the whole stage is scaled, so a tablet and the phone dock show the same picture.
 */

/** The faculty's pastel, as the lit glass uses it; faculties the building does not know use the colour of their record. */
function pastel(entry: Entry): string {
  const token = entry.code.toLowerCase();
  return entry.code in VIVID ? `var(--f-${token})` : (entry.color ?? "var(--c-text-3)");
}

function vivid(entry: Entry): string {
  return VIVID[entry.code] ?? entry.color ?? "#B3A893";
}

/** The width of an element, as a scale of the 1000 px design (never above 1). */
export function useScale(base: number): [React.RefObject<HTMLDivElement | null>, number] {
  const ref = useRef<HTMLDivElement | null>(null);
  const [scale, setScale] = useState(1);
  useEffect(() => {
    const element = ref.current;
    if (!element) {
      return;
    }
    const measure = () => setScale(Math.min(1, element.clientWidth / base));
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, [base]);
  return [ref, scale];
}

export function WindowGlass({
  entry,
  selected,
  onSelect,
  stateLabel,
  label,
  crop = false,
}: {
  entry: Entry;
  selected: boolean;
  onSelect: () => void;
  stateLabel: string;
  label: string;
  /** The phone dock: placed in percentages of the building, so its first paint is already at its final size. */
  crop?: boolean;
}) {
  if (entry.slot === null) {
    return null;
  }
  const slot = WINDOW_SLOTS[entry.slot]!;
  const lit = entry.published;
  const base = pastel(entry);
  const tint = vivid(entry);
  const width = slot.w;
  const background = lit
    ? `radial-gradient(ellipse 110% 70% at 50% 72%, #FFFFFF59, #FFFFFF00), linear-gradient(to bottom, #FFF8E8 0%, ${base} 42%, ${base} 100%)`
    : `linear-gradient(to bottom, ${tint}00 35%, ${tint}4D 100%), linear-gradient(to bottom, #625F6E, #4E4B59)`;
  const lines = lit ? "#FFFFFF8C" : "#FFFFFF24";
  const place: CSSProperties = crop
    ? {
        left: `${((slot.x + 1 - PALACE.x) / PALACE.w) * 100}%`,
        top: `${((WINDOW_Y + 1 - PALACE.y) / PALACE.h) * 100}%`,
        width: `${(width / PALACE.w) * 100}%`,
        height: `${(100.9 / PALACE.h) * 100}%`,
        borderRadius: "50% 50% 2px 2px / 16% 16% 2px 2px",
      }
    : {
        left: slot.x + 1,
        top: WINDOW_Y + 1,
        width,
        height: 100.9,
        borderRadius: `${width / 2}px ${width / 2}px 3px 3px`,
      };
  const style: CSSProperties = {
    ...place,
    background,
    boxShadow: `0 0 0 1.5px #F3EEE6, inset 0 4px 6px ${lit ? "#00000033" : "#00000066"}${selected ? `, 0 0 22px ${tint}B3` : ""}`,
  };
  return (
    <button
      type="button"
      aria-label={label}
      aria-pressed={selected}
      title={stateLabel}
      data-window={entry.code}
      data-lit={lit}
      data-motion="lift press"
      onClick={onSelect}
      style={style}
      className="shell-lift absolute cursor-pointer overflow-hidden outline-offset-4 focus-visible:outline-2 focus-visible:outline-c-ink"
    >
      <span
        aria-hidden="true"
        className="absolute top-0 h-full w-[1.5px]"
        style={{ left: `${((width - 1.5) / 2 / width) * 100}%`, background: lines }}
      />
      <span
        aria-hidden="true"
        className="absolute left-0 h-[1.5px]"
        style={{ top: `${(37 / 100.9) * 100}%`, width: "100%", background: lines }}
      />
      <span
        aria-hidden="true"
        className="absolute top-[8%] left-[12%] h-[28%] w-[19%] rounded-full"
        style={{ background: lit ? "#FFFFFF4D" : "#FFFFFF14" }}
      />
    </button>
  );
}

/** The building with its windows (and, on the desktop, the halos and the selection ring), in 1000 x 440 coordinates. */
export function PalaceStage({
  entries,
  selectedId,
  onSelect,
  children,
  crop = false,
}: {
  entries: readonly Entry[];
  selectedId: string | null;
  onSelect: (facultyId: string) => void;
  children?: ReactNode;
  /** The phone dock shows only the building, without the 1000 x 440 stage around it. */
  crop?: boolean;
}) {
  const t = useTranslations("E1");
  const stage = (entry: Entry) => t(`stage.${entry.stage}`);
  const selected = entries.find((entry) => entry.facultyId === selectedId);
  const selectedSlot = selected?.slot == null ? null : WINDOW_SLOTS[selected.slot]!;
  return (
    <>
      {/* eslint-disable-next-line @next/next/no-img-element -- a fixed-size picture of the design, placed by the stage */}
      <img
        src="/images/e1/palat.webp"
        srcSet="/images/e1/palat-640.webp 640w, /images/e1/palat.webp 1682w"
        sizes="(max-width: 767px) 358px, 841px"
        alt={t("palace")}
        width={PALACE.w}
        height={PALACE.h}
        fetchPriority={crop ? "high" : "auto"}
        loading={crop ? "eager" : "lazy"}
        decoding="async"
        draggable={false}
        className="absolute max-w-none select-none"
        style={
          crop
            ? { left: 0, top: 0, width: "100%", height: "100%" }
            : { left: PALACE.x, top: PALACE.y, width: PALACE.w, height: PALACE.h }
        }
      />
      {entries.map((entry) =>
        entry.stage === "missing" && entry.slot !== null && !crop ? (
          <span
            key={`halo-${entry.facultyId}`}
            aria-hidden="true"
            className="pointer-events-none absolute h-[120px] w-[70px] rounded-full"
            style={{
              left: WINDOW_SLOTS[entry.slot]!.x - 17.3,
              top: 238,
              background: "radial-gradient(closest-side, #D9534C55, #D9534C00)",
            }}
          />
        ) : null,
      )}
      {entries.map((entry) => (
        <WindowGlass
          key={entry.facultyId}
          entry={entry}
          selected={entry.facultyId === selectedId}
          onSelect={() => onSelect(entry.facultyId)}
          stateLabel={stage(entry)}
          crop={crop}
          label={t("windowLabel", { code: entry.code, state: stage(entry) })}
        />
      ))}
      {selectedSlot ? (
        <span
          aria-hidden="true"
          data-motion="settle"
          className="pointer-events-none absolute rounded-[20.4px_20.4px_7.5px_7.5px] border-2 border-c-ink"
          style={
            crop
              ? {
                  left: `${((selectedSlot.x - 2.8 - PALACE.x) / PALACE.w) * 100}%`,
                  top: `${((WINDOW_Y - 2 - PALACE.y) / PALACE.h) * 100}%`,
                  width: `${((selectedSlot.w + 5) / PALACE.w) * 100}%`,
                  height: `${(107 / PALACE.h) * 100}%`,
                }
              : {
                  left: selectedSlot.x - 2.8,
                  top: WINDOW_Y - 2,
                  width: selectedSlot.w + 5,
                  height: 107,
                }
          }
        />
      ) : null}
      {children}
    </>
  );
}

/** A pin under the building: the code and the stage dot of a faculty; it selects the faculty like its window. */
export function Pin({
  entry,
  selected,
  onSelect,
}: {
  entry: Entry;
  selected: boolean;
  onSelect: () => void;
}) {
  const t = useTranslations("E1");
  if (entry.slot === null) {
    return null;
  }
  const [x, y] = WINDOW_SLOTS[entry.slot]!.pin;
  return (
    <button
      type="button"
      aria-pressed={selected}
      aria-label={t("windowLabel", { code: entry.code, state: t(`stage.${entry.stage}`) })}
      data-motion="lift press"
      onClick={onSelect}
      style={{ left: x, top: y }}
      className={`shell-lift absolute flex h-6 w-[60px] items-center justify-center gap-[5px] rounded-xl font-mono text-10 font-semibold outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-ink ${
        selected
          ? "bg-c-contrast text-white shadow-[0_2px_0_#000,0_6px_10px_#00000022]"
          : "bg-c-raised-a text-c-ink shadow-[0_2px_0_var(--c-ledge-pin),0_6px_10px_#00000022]"
      }`}
    >
      <span className={`size-[7px] rounded-full ${STAGE_DOT[entry.stage]}`} />
      {entry.code}
    </button>
  );
}
