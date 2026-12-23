"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, type ReactNode } from "react";
import { ArrowRightIcon, CloseIcon } from "@/components/auth/icons";
import { IMPORT_STEPS, canConfirm, stepIndex, type ImportRowError, type ImportStep } from "./logic";

/*
 * Pencil: A7.1 "Importă planul" dialogs (EF4ck CoSDu, C9uB1f fhtTG, qa9rJ cZqMb) and E9 "Importă din Excel" (AMSWk
 * EkIIv). Dialog: 760 px wide, 24 px radius, c-raised, 1 px c-line outline, shadows 0/1/2, 0/14/24, 0/24/48. Header
 * (Cap): padding 20 22 14 24, gap 14, a 40 px lime disc, the title in Urbanist 20 / 600 over a 12 px c-text-2 line, and
 * the 44 px glass close button. Footer (Subsol): padding 14 24 16 24, top c-line border, an 11 px c-text-3 note, the
 * "Anulează" 38 px pill and the lime 38 px pill with a 24 px dark disc and arrow; disabled it is at 40 % opacity.
 * The wizard is controlled and makes no request: the screen gives it the step, the content of the step and callbacks.
 */
export function ImportWizard({
  step,
  title,
  subtitle,
  errors,
  busy = false,
  note,
  confirmLabel,
  cancelLabel,
  closeLabel,
  onCancel,
  onConfirm,
  progress,
  children,
}: {
  step: ImportStep;
  title: string;
  subtitle: string;
  errors: readonly ImportRowError[];
  busy?: boolean;
  note?: string;
  confirmLabel: string;
  cancelLabel: string;
  closeLabel: string;
  onCancel: () => void;
  onConfirm: () => void;
  /** The progress bar of the reading step (the WebGL bar of A7.1 is mounted here by its screen). */
  progress?: ReactNode;
  /** The content of the current step. */
  children?: ReactNode;
}) {
  const t = useTranslations("Components.import");
  const heading = useRef<HTMLHeadingElement>(null);
  const first = useRef(true);

  useEffect(() => {
    if (first.current) {
      first.current = false;
      return;
    }
    heading.current?.focus();
  }, [step]);

  const enabled = canConfirm(step, errors, busy);
  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-labelledby="import-wizard-title"
      data-motion="enter"
      className="enter-pop flex w-[760px] max-w-full flex-col rounded-[24px] bg-c-raised outline outline-1 -outline-offset-[0.5px] outline-c-line shadow-[0_1px_2px_var(--c-shadow),0_14px_24px_#0000001a,0_24px_48px_#0000001f]"
    >
      <div className="flex w-full items-center gap-3.5 pt-5 pr-[22px] pb-3.5 pl-6">
        <span
          className="lime-button flex size-10 flex-none items-center justify-center !rounded-full !p-0"
          aria-hidden="true"
        >
          <ArrowRightIcon className="size-[18px]" />
        </span>
        <div className="flex min-w-0 flex-1 flex-col gap-[3px]">
          <h2
            id="import-wizard-title"
            ref={heading}
            tabIndex={-1}
            className="font-display text-20 font-semibold text-c-ink outline-none"
          >
            {title}
          </h2>
          <p className="font-ui text-12 text-c-text-2">{subtitle}</p>
        </div>
        <button
          type="button"
          aria-label={closeLabel}
          onClick={onCancel}
          data-motion="press"
          className="glass-button rim size-11 flex-none"
        >
          <CloseIcon className="size-4" />
        </button>
      </div>
      <ol className="sr-only" aria-label={t("steps.label")}>
        {IMPORT_STEPS.map((id) => (
          <li key={id} aria-current={id === step ? "step" : undefined}>
            {t(`steps.${id}`)}
          </li>
        ))}
      </ol>
      <div
        key={step}
        data-motion="enter"
        data-step={stepIndex(step)}
        className="enter-fade flex w-full flex-col"
      >
        {step === "reading" ? progress : null}
        {children}
      </div>
      <div className="flex w-full items-center gap-3 border-t border-c-line pt-3.5 pr-6 pb-4 pl-6">
        <p className="flex-1 font-ui text-11 text-c-text-3">{note}</p>
        <button
          type="button"
          onClick={onCancel}
          data-motion="press"
          className="h-[38px] rounded-[19px] px-4 font-ui text-12 font-semibold text-c-ink transition-colors duration-(--motion-enter) hover:bg-c-inset active:scale-(--motion-press)"
        >
          {cancelLabel}
        </button>
        <button
          type="button"
          disabled={!enabled}
          onClick={onConfirm}
          data-motion="press nudge"
          className="lime-button rim !h-[38px] !rounded-[19px] !pr-[7px] !pl-4 disabled:opacity-40"
        >
          {confirmLabel}
          <span
            data-lime-arrow
            className="flex size-6 items-center justify-center rounded-full bg-c-on-lime text-c-lime"
          >
            <ArrowRightIcon className="size-3" />
          </span>
        </button>
      </div>
    </div>
  );
}
