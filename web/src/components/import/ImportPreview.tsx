"use client";

import { useTranslations } from "next-intl";
import type { CSSProperties, ReactNode } from "react";
import { AlertIcon } from "@/components/auth/icons";
import { errorsByRow, type ImportRowError } from "./logic";

/*
 * Pencil: A7.1 "Previzualizarea cu erori" (qa9rJ, desktop light CJoCT, dialog cZqMb) and E9 I2 "Fila Erori" (AMSWk).
 * Summary strip ytgjM: 14 px radius, c-inset, padding 10 16, counts in Urbanist 20 / 500 over Inter 10 labels.
 * Tab bar Gv13R: 42 px high, 21 px radius, c-inset, padding 4, tabs 34 px high with 17 px radius, Inter 13 (the active
 * one 600 on the glass pill). Error list RkAtI: padding 6 24 10 24 and a top c-line border; each error JhM1a is a 12 px
 * gap row with padding 12 0 and a bottom c-line border: a 28 px c-err-soft disc, the text (Inter 12 / 600 over 11
 * c-text-2) and the actions "Corectează" (12 / 600) and "Exclude" (12 / 500 c-err-ink).
 */
export type PreviewTab = "valid" | "warnings" | "errors";

export interface PreviewError extends ImportRowError {
  /** The localized sentence, already naming the row and column (from the error catalogue). */
  message: string;
  /** The second line (the object the error is about), when there is one. */
  detail?: string;
}

export interface PreviewSummary {
  rows: number;
  valid: number;
  warnings: number;
  errors: number;
}

const TABS: readonly PreviewTab[] = ["valid", "warnings", "errors"];

export function ImportPreview({
  summary,
  tab,
  onTabChange,
  errors,
  tabLabels,
  countLabels,
  fixLabel,
  excludeLabel,
  onFix,
  onExclude,
  children,
}: {
  summary: PreviewSummary;
  tab: PreviewTab;
  onTabChange: (tab: PreviewTab) => void;
  errors: readonly PreviewError[];
  /** The translated tab names (the screen owns the wording of its import). */
  tabLabels: Record<PreviewTab, string>;
  /** The captions under the four counts: rows, valid, warnings, errors. */
  countLabels: Record<keyof PreviewSummary, string>;
  fixLabel: string;
  excludeLabel: string;
  onFix?: (row: number) => void;
  onExclude?: (row: number) => void;
  /** The rows of the valid and warning tabs, laid out by the screen. */
  children?: ReactNode;
}) {
  const t = useTranslations("Components.import.errors");
  const counts: Record<PreviewTab, number> = {
    valid: summary.valid,
    warnings: summary.warnings,
    errors: summary.errors,
  };
  const grouped = [...errorsByRow(errors).entries()];
  return (
    <div className="flex w-full flex-col" data-motion="enter">
      <div className="flex w-full flex-col gap-3.5 px-6 pb-4">
        <dl className="flex w-full items-center rounded-[14px] bg-c-inset px-4 py-2.5">
          {(Object.keys(countLabels) as (keyof PreviewSummary)[]).map((key, index) => (
            <div
              key={key}
              data-motion="stagger"
              style={{ "--motion-order": index } as CSSProperties}
              className="enter-fade flex flex-1 items-end gap-[5px]"
            >
              <dd className="font-display text-20 font-medium text-c-ink">{summary[key]}</dd>
              <dt className="font-ui text-10 text-c-text-3">{countLabels[key]}</dt>
            </div>
          ))}
        </dl>
        <div
          role="tablist"
          className="flex h-[42px] w-full items-center gap-0.5 rounded-[21px] bg-c-inset p-1"
        >
          {TABS.map((id) => (
            <button
              key={id}
              type="button"
              role="tab"
              aria-selected={tab === id}
              data-motion="press"
              onClick={() => onTabChange(id)}
              className={`flex h-[34px] flex-1 items-center justify-center gap-1.5 rounded-[17px] px-3.5 font-ui text-13 transition-colors duration-(--motion-enter) active:scale-(--motion-press) ${
                tab === id ? "glass-pill rim font-semibold text-c-ink" : "font-medium text-c-text-2"
              }`}
            >
              {tabLabels[id]} · {counts[id]}
            </button>
          ))}
        </div>
      </div>
      {tab === "errors" ? (
        <ul
          role="tabpanel"
          aria-label={t("title")}
          className="flex w-full flex-col border-t border-c-line px-6 pt-1.5 pb-2.5"
        >
          {grouped.length === 0 ? (
            <li className="py-3 font-ui text-12 text-c-text-3">{t("none")}</li>
          ) : (
            grouped.map(([row, rowErrors], index) => (
              <li
                key={row}
                data-motion="stagger lift"
                style={{ "--motion-order": index } as CSSProperties}
                className="enter-fade flex w-full items-center gap-3 border-b border-c-line py-3"
              >
                <span className="flex size-7 flex-none items-center justify-center rounded-full bg-c-err-soft text-c-err-ink">
                  <AlertIcon className="size-3.5" />
                </span>
                <div className="flex min-w-0 flex-1 flex-col">
                  {rowErrors.map((error) => (
                    <div
                      key={`${error.row}-${error.column ?? ""}-${error.code}`}
                      className="flex flex-col"
                    >
                      <span className="font-ui text-12 font-semibold text-c-ink">
                        {error.message}
                      </span>
                      {error.detail === undefined ? null : (
                        <span className="font-ui text-11 text-c-text-2">{error.detail}</span>
                      )}
                    </div>
                  ))}
                </div>
                <div className="flex items-center gap-4">
                  <button
                    type="button"
                    data-motion="press"
                    onClick={() => onFix?.(row)}
                    className="link-grow font-ui text-12 font-semibold text-c-ink"
                  >
                    {fixLabel}
                  </button>
                  <button
                    type="button"
                    data-motion="press"
                    onClick={() => onExclude?.(row)}
                    className="link-grow font-ui text-12 font-medium text-c-err-ink"
                  >
                    {excludeLabel}
                  </button>
                </div>
              </li>
            ))
          )}
        </ul>
      ) : (
        <div role="tabpanel" className="w-full border-t border-c-line px-6 pt-1.5 pb-2.5">
          {children}
        </div>
      )}
    </div>
  );
}
