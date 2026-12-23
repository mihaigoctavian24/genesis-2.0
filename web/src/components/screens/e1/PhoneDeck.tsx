"use client";

import { useFormatter, useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { Icon } from "@/components/shell/icons";
import { roman } from "@/components/shell/roman";
import { academicYearsQuery } from "@/lib/query/reference";
import { PalaceStage, useScale } from "./Palace";
import { RAISED, RoomsAction, RoomsGrid } from "./RoomsCard";
import { PALACE, STAGE_DOT, publishedCount, type Dashboard, type Entry } from "./model";

/*
 * E1 on a phone (Pencil `LsJVy`, S1 `yIu5j`, S2 `MzVFe`): a horizontal pager of cards (the selected faculty with the three
 * figures, force majeure, escalations, rooms) over a dock where the building is the control: touching a window
 * selects the faculty. Pager dots follow the page in view. Cards are 358 wide, radius 24, padding 18 to 20, gap 12.
 */

function Card({
  children,
  dark = false,
  label,
}: {
  children: ReactNode;
  dark?: boolean;
  label: string;
}) {
  return (
    <section
      aria-label={label}
      className={`flex w-[min(358px,calc(100vw-32px))] shrink-0 snap-center flex-col gap-3 rounded-[24px] p-[18px] ${
        dark ? "bg-c-contrast text-c-on-contrast shadow-[0_14px_28px_#0000002E]" : RAISED
      }`}
    >
      {children}
    </section>
  );
}

function Empty({
  icon,
  text,
  hint,
  dark = false,
}: {
  icon: "siren" | "shield-check" | "door-open" | "file-text" | "calendar-cog";
  text: string;
  hint?: string;
  dark?: boolean;
}) {
  return (
    <div role="status" className="flex flex-col items-center gap-2.5 py-1.5 text-center">
      <span
        className={`flex size-12 items-center justify-center rounded-full outline outline-1 -outline-offset-[0.5px] ${
          dark ? "bg-white/10 text-c-lime outline-white/10" : "bg-c-inset text-c-ok outline-c-line"
        }`}
      >
        <Icon name={icon} size={22} />
      </span>
      <p className="text-15 font-medium">{text}</p>
      {hint ? (
        <p className={`w-[260px] text-12 ${dark ? "text-c-on-contrast-2" : "text-c-text-2"}`}>
          {hint}
        </p>
      ) : null}
    </div>
  );
}

function FigureTile({ dot, value, label }: { dot: string; value: string; label: string }) {
  return (
    <div className={`flex flex-1 flex-col gap-0.5 rounded-[18px] px-3.5 py-3 ${RAISED}`}>
      <span className="flex items-center gap-[5px] font-display text-20 font-medium text-c-ink">
        <span className={`size-1.5 rounded-full ${dot}`} />
        {value}
      </span>
      <span className="text-10 text-c-text-3">{label}</span>
    </div>
  );
}

export function PhoneDeck({
  dashboard,
  entries,
  selectedId,
  onSelect,
  idle,
}: {
  dashboard: Dashboard;
  entries: readonly Entry[];
  selectedId: string | null;
  onSelect: (facultyId: string) => void;
  idle: boolean;
}) {
  const t = useTranslations("E1");
  const locale = useLocale();
  const intl = useFormatter();
  const startDate = intl.dateTime(new Date(`${dashboard.semester.startDate}T12:00:00`), {
    day: "numeric",
    month: "long",
  });
  const years = useQuery(academicYearsQuery());
  const yearLabel =
    years.data
      ?.find((year) => year.id === dashboard.semester.academicYearId)
      ?.label.replace("-", "–") ?? "";
  const short = (value: string) =>
    intl.dateTime(new Date(`${value}T12:00:00`), {
      day: "numeric",
      month: "short",
      year: "numeric",
    });
  const startShort = short(dashboard.semester.startDate);
  const endShort = short(dashboard.semester.endDate);
  const pager = useRef<HTMLDivElement | null>(null);
  const [page, setPage] = useState(0);
  const [dockRef, scale] = useScale(PALACE.w);
  const selected = entries.find((entry) => entry.facultyId === selectedId) ?? entries[0] ?? null;
  const total = 4;

  useEffect(() => {
    const element = pager.current;
    if (!element) {
      return;
    }
    const onScroll = () => {
      const width = element.firstElementChild?.getBoundingClientRect().width ?? 1;
      setPage(Math.max(0, Math.min(total - 1, Math.round(element.scrollLeft / (width + 32)))));
    };
    element.addEventListener("scroll", onScroll, { passive: true });
    return () => element.removeEventListener("scroll", onScroll);
  }, []);

  const published = publishedCount(entries);
  const escalations = dashboard.escalations.length;
  return (
    <div
      className="flex min-h-[calc(100dvh-env(safe-area-inset-top)-196px)] flex-1 flex-col gap-3 md:hidden"
      data-testid="phone-deck"
    >
      <div
        ref={pager}
        role="group"
        aria-label={t("phone.pages")}
        className="flex min-h-0 flex-1 snap-x snap-mandatory gap-8 overflow-x-auto px-4 [scrollbar-width:none]"
      >
        <div className="flex shrink-0 flex-col gap-3">
          {idle ? (
            <Card label={t("notStarted.title")}>
              <div className="flex items-center gap-2.5">
                <span className="h-[34px] w-1.5 rounded-[3px] bg-c-inset" />
                <div className="flex flex-1 flex-col gap-0.5">
                  <span className="font-display text-18 font-medium text-c-ink">
                    {t("notStarted.semester", {
                      roman: roman(dashboard.semester.number),
                      year: yearLabel,
                    })}
                  </span>
                  <span className="text-11 text-c-text-3">
                    {t("notStarted.range", {
                      start: startShort,
                      end: endShort,
                      weeks: dashboard.semester.weekCount,
                    })}
                  </span>
                </div>
                <span className="flex h-6 items-center gap-[5px] rounded-xl bg-c-inset px-2.5 text-11 font-semibold text-c-text-2">
                  <Icon name="calendar-cog" size={12} />
                  {t("notStarted.status")}
                </span>
              </div>
              <Empty
                icon="calendar-cog"
                text={t("notStarted.title")}
                hint={t("notStarted.description", { date: startDate })}
              />
              <Link
                href={`/${locale}/sg/semestru/current`}
                data-motion="lift press"
                className="shell-lift flex h-10 items-center justify-center rounded-[20px] bg-c-contrast text-12 font-semibold text-c-on-contrast"
              >
                {t("notStarted.action")}
              </Link>
            </Card>
          ) : selected ? (
            <Card label={t("phone.faculty")}>
              <div
                key={selected.facultyId}
                data-motion="enter"
                className="enter-pop flex flex-col gap-4"
              >
                <div className="flex items-center gap-2.5">
                  <span
                    className="h-[34px] w-1.5 rounded-[3px]"
                    style={{ background: selected.color ?? "var(--c-text-3)" }}
                  />
                  <div className="flex flex-1 flex-col gap-0.5">
                    <span className="font-display text-18 font-medium text-c-ink">
                      {selected.name}
                    </span>
                    <span className="text-11 text-c-text-3">
                      {selected.code} · {selected.done}{" "}
                      {t("cartela.steps", { total: selected.total })}
                    </span>
                  </div>
                  <span className="flex h-6 items-center gap-[5px] rounded-xl bg-c-inset px-2.5 text-11 font-semibold text-c-text-2">
                    <span className={`size-[7px] rounded-full ${STAGE_DOT[selected.stage]}`} />
                    {t(`stage.${selected.stage}`)}
                  </span>
                </div>
                {selected.stage === "missing" ? (
                  <Empty
                    icon="file-text"
                    text={t("cartela.missingState")}
                    hint={t("cartela.missingHint", { code: selected.code })}
                  />
                ) : (
                  <ul className="flex flex-col gap-2.5">
                    {selected.steps.map((step) => (
                      <li key={step.key} className="flex items-center gap-2.5 text-14 text-c-ink">
                        <span
                          className={`size-2.5 rounded-full ${step.status === "done" ? "bg-c-ink" : "border border-c-text-3"}`}
                        />
                        {t(`steps.${step.key as "programs"}`)}
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            </Card>
          ) : null}
          <div className="flex gap-2">
            <FigureTile
              dot="bg-c-ok"
              value={`${published}/${entries.length}`}
              label={t("phone.published")}
            />
            <FigureTile
              dot={escalations > 0 ? "bg-c-err" : "bg-c-text-3"}
              value={String(escalations)}
              label={t("phone.escalations")}
            />
            <FigureTile
              dot="bg-c-ink"
              value={String(dashboard.rooms.activeRooms)}
              label={t("phone.roomsNoOccupancy")}
            />
          </div>
        </div>
        <Card label={t("forceMajeure.title")} dark>
          <div className="flex items-center gap-2">
            <h2 className="flex-1 text-13 font-medium">{t("forceMajeure.title")}</h2>
            <span className="text-11 text-c-on-contrast-2">{t("forceMajeure.queueEmpty")}</span>
          </div>
          <Empty icon="shield-check" text={t("forceMajeure.empty")} dark />
        </Card>
        <Card label={t("escalations.title")}>
          <h2 className="text-12 text-c-text-3">{t("escalations.title")}</h2>
          <Empty icon="siren" text={t("escalations.empty")} />
        </Card>
        <Card label={t("rooms.title")}>
          <div className="flex items-center justify-between">
            <h2 className="text-12 text-c-text-3">{t("rooms.title")}</h2>
            <span className="font-mono text-10 text-c-text-3">
              {t("rooms.count", { count: dashboard.rooms.activeRooms })}
            </span>
          </div>
          {idle ? (
            <Empty icon="door-open" text={t("rooms.notStarted")} />
          ) : (
            <RoomsGrid count={dashboard.rooms.activeRooms} />
          )}
          <RoomsAction />
        </Card>
      </div>
      <div aria-hidden="true" className="flex items-center justify-center gap-1.5">
        {Array.from({ length: total }, (_, index) => (
          <span
            key={index}
            className={`h-1.5 rounded-[3px] transition-[width,background-color] duration-(--motion-enter) ${
              index === page ? "w-[18px] bg-c-ink" : "w-1.5 bg-c-ink/20"
            }`}
          />
        ))}
      </div>
      <div className="px-4">
        <div
          ref={dockRef}
          role="group"
          aria-label={t("phone.dock")}
          className="relative h-[155px] w-full overflow-hidden"
        >
          <div
            className="absolute top-0 left-0 origin-top-left"
            style={{
              width: PALACE.w,
              height: PALACE.h,
              transform: `translate(${-PALACE.x * scale}px, ${-PALACE.y * scale}px) scale(${scale})`,
            }}
          >
            <PalaceStage entries={entries} selectedId={selectedId} onSelect={onSelect} crop />
          </div>
        </div>
      </div>
    </div>
  );
}
