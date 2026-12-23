"use client";

import { useTranslations } from "next-intl";
import type { CSSProperties, ReactNode } from "react";
import type { FetchQueryOptions, QueryKey } from "@tanstack/react-query";
import { usePrefetchOnIntent } from "@/lib/query/prefetch";

/*
 * Pencil: the table of A7.2 "Lista ofertelor" (H1ZQWl, container d92HKe) and of the register tables in B2 (RVVDb,
 * container aXHkf). Container: 24 px radius, padding 8 14 10 14, c-raised with the c-sheen gradient. Header 52 px
 * high, padding 0 8 10 8, labels at the bottom in Inter 8 / 600 c-text-3. Row padding 8 (list) or 29 px high with
 * padding 0 8 (compact, B2), gap 4; a 1 px c-line separator at 55 % opacity with 18 px side padding between rows;
 * group titles Inter 12 / 600 with padding 10 8 6 8.
 */
export type ColumnWidth = number | "fill";

export interface Column<T> {
  key: string;
  /** The translated header text (the screen owns its messages). */
  header: string;
  width: ColumnWidth;
  cell: (row: T) => ReactNode;
  sortable?: boolean;
}

export type Prefetch<T> = (
  row: T,
) => FetchQueryOptions<unknown, Error, unknown, QueryKey> | undefined;

export interface Section<T> {
  /** A group title (for example the programme and year); sections without one render rows only. */
  label?: string;
  rows: readonly T[];
}

export interface Sort {
  key: string;
  direction: "asc" | "desc";
}

const DENSITY = {
  list: "p-2",
  compact: "h-[29px] px-2",
} as const;

function widthStyle(width: ColumnWidth): CSSProperties {
  return width === "fill" ? { flex: "1 1 0", minWidth: 0 } : { width, flex: "none" };
}

function DataRow<T>({
  row,
  columns,
  density,
  order,
  rowPrefetch,
  onRowOpen,
  index,
}: {
  row: T;
  columns: readonly Column<T>[];
  density: keyof typeof DENSITY;
  order: number;
  rowPrefetch: Prefetch<T> | undefined;
  onRowOpen: ((row: T) => void) | undefined;
  index: number;
}) {
  const intent = usePrefetchOnIntent(rowPrefetch?.(row));
  const interactive = onRowOpen !== undefined || rowPrefetch !== undefined;
  return (
    <div
      role="row"
      aria-rowindex={index}
      tabIndex={interactive ? 0 : undefined}
      data-motion="lift"
      style={{ "--motion-order": order } as CSSProperties}
      onClick={onRowOpen === undefined ? undefined : () => onRowOpen(row)}
      onKeyDown={
        onRowOpen === undefined
          ? undefined
          : (event) => {
              if (event.key === "Enter") {
                onRowOpen(row);
              }
            }
      }
      className={`enter-fade flex w-full items-center gap-1 rounded-[14px] transition-colors duration-(--motion-enter) focus-visible:outline-2 focus-visible:outline-c-ink ${DENSITY[density]} ${interactive ? "cursor-pointer hover:bg-c-inset/50" : ""}`}
      {...intent}
    >
      {columns.map((column) => (
        <div role="cell" key={column.key} style={widthStyle(column.width)}>
          {column.cell(row)}
        </div>
      ))}
    </div>
  );
}

function Separator() {
  return (
    <div role="presentation" className="h-px w-full px-[18px]">
      <div className="h-px w-full bg-c-line opacity-55" />
    </div>
  );
}

export function DataTable<T>({
  columns,
  sections,
  rowKey,
  density = "list",
  loading = false,
  empty,
  sort,
  onSortChange,
  rowPrefetch,
  onRowOpen,
  label,
}: {
  columns: readonly Column<T>[];
  sections: readonly Section<T>[];
  rowKey: (row: T) => string;
  density?: keyof typeof DENSITY;
  loading?: boolean;
  /** What to show when there is no row (an `EmptyState`). */
  empty?: ReactNode;
  sort?: Sort;
  onSortChange?: (sort: Sort) => void;
  rowPrefetch?: Prefetch<T>;
  onRowOpen?: (row: T) => void;
  label: string;
}) {
  const t = useTranslations("Components.table");
  const total = sections.reduce((sum, section) => sum + section.rows.length, 0);
  let index = 1;
  return (
    <div
      role="table"
      aria-label={label}
      aria-busy={loading}
      aria-rowcount={total + 1}
      className="flex w-full flex-col rounded-[24px] bg-c-raised bg-linear-to-b from-c-sheen-0 from-45% to-c-sheen px-3.5 pt-2 pb-2.5"
    >
      <div
        role="row"
        aria-rowindex={1}
        className="flex h-[52px] w-full items-end gap-1 px-2 pb-2.5"
      >
        {columns.map((column) => {
          const sorted = sort?.key === column.key ? sort.direction : undefined;
          return (
            <div
              role="columnheader"
              key={column.key}
              aria-sort={
                column.sortable
                  ? sorted === "asc"
                    ? "ascending"
                    : sorted === "desc"
                      ? "descending"
                      : "none"
                  : undefined
              }
              style={widthStyle(column.width)}
              className="font-ui text-[8px] font-semibold text-c-text-3"
            >
              {column.sortable && onSortChange !== undefined ? (
                <button
                  type="button"
                  data-motion="press"
                  aria-label={t("sortBy", { column: column.header })}
                  onClick={() =>
                    onSortChange({
                      key: column.key,
                      direction: sorted === "asc" ? "desc" : "asc",
                    })
                  }
                  className="[font:inherit] transition-opacity duration-(--motion-enter) hover:opacity-70 active:scale-(--motion-press)"
                >
                  {column.header}
                </button>
              ) : (
                column.header
              )}
            </div>
          );
        })}
      </div>
      {loading ? (
        <div role="status" aria-label={t("loading")} className="flex flex-col">
          {Array.from({ length: 6 }, (_, row) => (
            <div key={row} className={`flex w-full items-center gap-1 ${DENSITY[density]}`}>
              {columns.map((column) => (
                <div key={column.key} style={widthStyle(column.width)}>
                  <div className="skeleton h-3 w-3/4 rounded-[3px] bg-c-inset" />
                </div>
              ))}
            </div>
          ))}
        </div>
      ) : total === 0 ? (
        (empty ?? <p className="p-4 font-ui text-12 text-c-text-3">{t("empty")}</p>)
      ) : (
        sections.map((section, sectionIndex) => (
          <div role="rowgroup" key={section.label ?? sectionIndex} className="flex flex-col">
            {section.label === undefined ? null : (
              <div role="row" className="w-full px-2 pt-2.5 pb-1.5">
                <div role="cell" className="font-ui text-12 font-semibold text-c-ink">
                  {section.label}
                </div>
              </div>
            )}
            {section.rows.map((row, rowIndex) => {
              index += 1;
              return (
                <div key={rowKey(row)} className="contents">
                  {rowIndex > 0 ? <Separator /> : null}
                  <DataRow
                    row={row}
                    columns={columns}
                    density={density}
                    order={Math.min(rowIndex, 8)}
                    rowPrefetch={rowPrefetch}
                    onRowOpen={onRowOpen}
                    index={index}
                  />
                </div>
              );
            })}
          </div>
        ))
      )}
    </div>
  );
}
