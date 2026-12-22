/** The steps of an import, in order. The wizard is controlled from outside: it never calls the API itself. */
export const IMPORT_STEPS = ["upload", "reading", "preview", "confirm"] as const;
export type ImportStep = (typeof IMPORT_STEPS)[number];

/** A row/column error of a preview, as the API reports it (`errors[]` of `/imports/{kind}`). */
export interface ImportRowError {
  row: number;
  column?: string;
  code: string;
  /** Blocking errors stop the commit; warnings do not. */
  blocking?: boolean;
}

export function stepIndex(step: ImportStep): number {
  return IMPORT_STEPS.indexOf(step);
}

export function blockingErrors(errors: readonly ImportRowError[]): ImportRowError[] {
  return errors.filter((e) => e.blocking !== false);
}

/** "Confirm the import" is enabled only on the confirm-ready preview with no blocking error. */
export function canConfirm(step: ImportStep, errors: readonly ImportRowError[], busy: boolean): boolean {
  return step === "preview" && !busy && blockingErrors(errors).length === 0;
}

/** Errors grouped by row, in row order, so the preview marks each row once. */
export function errorsByRow(errors: readonly ImportRowError[]): Map<number, ImportRowError[]> {
  const rows = new Map<number, ImportRowError[]>();
  for (const e of [...errors].sort((a, b) => a.row - b.row)) {
    rows.set(e.row, [...(rows.get(e.row) ?? []), e]);
  }
  return rows;
}
