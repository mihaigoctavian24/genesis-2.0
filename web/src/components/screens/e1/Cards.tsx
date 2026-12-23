"use client";

import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { Icon, type IconName } from "@/components/shell/icons";
import { StateIcon } from "@/components/states/icons";
import { RAISED } from "./RoomsCard";
import type { Dashboard } from "./model";

/*
 * The escalations card (Pencil `ABK0c` of `ArX8B`, the empty state `Gol` of S1 `r0kta`) and the force-majeure card
 * (`u3Tg6w`, `Gol` of `hfML`). The aggregate's sections are empty until their sources exist, so the cards show the
 * frames' empty states; when a section has items they show the count (the decision flows of E1.1 and E1.2 are not
 * built here).
 */

function EmptyDisc({ icon, dark = false }: { icon: IconName; dark?: boolean }) {
  return (
    <span
      className={`flex size-12 items-center justify-center rounded-full outline outline-1 -outline-offset-[0.5px] ${
        dark
          ? "bg-white/10 text-c-on-contrast outline-white/10"
          : "bg-c-inset text-c-ink outline-c-line"
      }`}
    >
      <Icon name={icon} size={22} />
    </span>
  );
}

export function EscalationsCard({ items }: { items: Dashboard["escalations"] }) {
  const t = useTranslations("E1.escalations");
  const locale = useLocale();
  return (
    <section
      data-motion="enter lift"
      aria-label={t("title")}
      className={`enter-rise flex min-h-[220px] flex-1 flex-col gap-3 rounded-[24px] p-[18px] xl:w-[300px] xl:flex-none ${RAISED}`}
      style={{ "--motion-order": 0 } as React.CSSProperties}
    >
      <div className="flex items-center justify-between">
        <h2 className="text-13 font-medium text-c-text-2">{t("title")}</h2>
        {items.length > 0 ? (
          <Link
            href={`/${locale}/sg/escaladari`}
            aria-label={t("open")}
            data-motion="lift press"
            className="shell-lift flex size-8 items-center justify-center rounded-full bg-c-raised-a text-c-ink shadow-(--shadow-panel)"
          >
            <Icon name="arrow-up-right" size={15} />
          </Link>
        ) : null}
      </div>
      {items.length === 0 ? (
        <div role="status" className="flex flex-1 flex-col items-center justify-center gap-2.5">
          <EmptyDisc icon="siren" />
          <p className="text-15 font-medium text-c-ink">{t("empty")}</p>
        </div>
      ) : (
        <>
          <p className="font-display text-[44px] leading-none font-medium tracking-[-1px] text-c-ink">
            {items.length}
          </p>
          <p className="text-11 text-c-text-3">{t("due", { count: items.length })}</p>
          <ul className="flex flex-col">
            {items.slice(0, 3).map((item) => (
              <li
                key={item.threadId}
                className="border-b border-c-line py-2 text-12 font-medium text-c-ink last:border-b-0"
              >
                {item.title}
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}

export function ForceMajeureCard({
  items,
  offline,
}: {
  items: Dashboard["forceMajeure"];
  offline: boolean;
}) {
  const t = useTranslations("E1.forceMajeure");
  const to = useTranslations("E1.offline");
  return (
    <section
      data-motion="enter lift"
      aria-label={t("title")}
      className="enter-rise flex min-h-[220px] flex-[1.6] flex-col gap-2.5 rounded-[24px] bg-c-contrast p-[18px] shadow-[0_14px_28px_#0000002E]"
      style={{ "--motion-order": 1 } as React.CSSProperties}
    >
      <div className="flex items-center gap-2">
        {items.length > 0 ? (
          <span className="flex h-[22px] items-center rounded-full bg-c-lime px-2 font-mono text-11 font-semibold text-c-on-lime">
            {items.length}
          </span>
        ) : null}
        <h2 className="flex-1 text-13 font-medium text-c-on-contrast">{t("title")}</h2>
        {items.length === 0 ? (
          <span className="text-11 text-c-on-contrast-2">{t("queueEmpty")}</span>
        ) : null}
      </div>
      {items.length === 0 ? (
        <div role="status" className="flex flex-1 flex-col items-center justify-center gap-2.5">
          <EmptyDisc icon="shield-check" dark />
          <p className="text-15 font-medium text-c-on-contrast">{t("empty")}</p>
        </div>
      ) : (
        <p className="text-12 text-c-on-contrast">{t("pending", { count: items.length })}</p>
      )}
      {offline && items.length > 0 ? (
        <p className="flex items-center gap-[5px] text-11 text-c-warn">
          <StateIcon name="triangle-alert" className="size-3 flex-none" />
          {to("approve")}
        </p>
      ) : null}
    </section>
  );
}
