"use client";

import { useTranslations } from "next-intl";
import { useProblemMessage } from "@/lib/errors/use-problem-message";
import { StateIcon } from "./icons";

/*
 * Pencil: H3A8A1 "Stări comune · SG", SC 1a-1d; the region Vh6Wa of NtWHv (1a): padding 8 8 8 12, gap 8, 14 px radius,
 * c-err-soft, a 15 px c-err icon, the text in Inter 12 / 500 c-ink, the "neactualizate · hh:mm" chip Sef4u (20 px high,
 * 10 px radius, c-warn-soft, Inter 10 / 600, 11 px icon) and the retry pill rT1jO (an instance of C/Pill Light: 32 px
 * high, padding 0 12, gap 8, 15 px icon, label 12 / 500). The text names what did not load (`what`); without it the
 * message of the error catalogue (what happened and what to do) is shown.
 */
export function LoadError({
  error,
  what,
  staleAt,
  onRetry,
}: {
  error: unknown;
  /** The thing that did not load, as it reads in the sentence ("tabelul „Urmărire”"). */
  what?: string;
  /** When the data still shown was last fresh (for example "09:58"). */
  staleAt?: string;
  onRetry: () => void;
}) {
  const t = useTranslations("States.loadError");
  const message = useProblemMessage()(error);
  const text =
    what === undefined
      ? [message.message, message.action].filter(Boolean).join(" ")
      : t("text", { what });
  return (
    <div
      role="alert"
      data-motion="enter"
      className="enter-drop flex w-full items-center gap-2 rounded-[14px] bg-c-err-soft py-2 pr-2 pl-3"
    >
      <StateIcon name="triangle-alert" className="size-[15px] flex-none text-c-err" />
      <p className="flex-1 font-ui text-12 font-medium text-c-ink" title={message.message}>
        {text}
      </p>
      {staleAt === undefined ? null : (
        <span className="flex h-5 flex-none items-center gap-1 rounded-[10px] bg-c-warn-soft px-2 font-ui text-10 font-semibold text-c-ink">
          <StateIcon name="clock" className="size-[11px]" />
          {t("stale", { time: staleAt })}
        </span>
      )}
      <button
        type="button"
        onClick={onRetry}
        data-motion="lift press"
        className="shell-lift flex h-8 flex-none items-center gap-2 rounded-full bg-c-raised px-3 font-ui text-12 font-medium text-c-ink shadow-(--shadow-panel) outline outline-1 -outline-offset-[0.5px] outline-c-highlight"
      >
        <StateIcon name="refresh-cw" className="size-[15px] text-c-text-2" />
        {t("retry")}
      </button>
    </div>
  );
}
