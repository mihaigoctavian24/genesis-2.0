/*
 * Class sets of the sign-in screens (T1), composed from the design tokens and parts in globals.css. Every value
 * comes from the T1 export of the approved frames (docs/design/export/T1).
 */

const focusRing =
  "focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink";

/** Text above a field: Inter 11 / 600, `text-2`. */
export const fieldLabelClass = "font-ui text-11 font-semibold text-c-text-2";

/** The field box: 40 high, radius 12, `surface`; 1 px `line` contour, 1.5 px `ink` when focused, `err` when invalid. */
export const fieldBoxClass = "flex h-10 w-full items-center gap-2 rounded-12 bg-c-surface px-3";

export const fieldContourClass = "contour focus-within:contour-ink";

export const fieldContourInvalidClass = "contour-err";

/**
 * The text of a field: Inter 13 as in the frames, except on a touch screen, where it is 16 px. iOS Safari zooms the
 * page into any field under 16 px when it is focused, which pushed the sheet off the screen; 16 px is the smallest
 * size that keeps the page still without forbidding the user's own zoom (a necessary deviation from the frames).
 */
export const inputClass =
  "h-full min-w-0 flex-1 bg-transparent font-ui text-13 text-c-ink outline-none placeholder:text-c-text-3 pointer-coarse:text-[16px] placeholder:text-13";

/** The lime decision button, full width: label on the left, arrow circle on the right. */
export const limeButtonClass = `lime-button rim w-full justify-between disabled:opacity-60 ${focusRing}`;

/** The secondary pill ("Primește un cod pe email"): 42 high, `raised`, panel shadow, light rim. */
export const pillButtonClass = `contour-hi flex h-10.5 items-center gap-2 rounded-full bg-c-raised px-4.5 font-ui text-13 font-medium text-c-ink shadow-panel transition-[background-color,box-shadow,scale,outline-offset,opacity] duration-(--motion-enter) ease-(--motion-ease-out) hover:bg-c-surface active:scale-(--motion-press) disabled:opacity-60 disabled:active:scale-100 ${focusRing}`;

/** A text action ("Ai uitat parola?", "Înapoi la parolă"): Inter 12 / 500, `ink`; its underline grows on hover. */
export const linkButtonClass = `link-grow rounded-sm font-ui text-12 font-medium text-c-ink disabled:text-c-text-3 disabled:font-normal ${focusRing}`;

/** Explanatory text under the window title: Inter 12, `text-2`. */
export const hintClass = "font-ui text-12 text-c-text-2";

/** The column of a form inside the window: 14 between blocks. */
export const formClass = "flex flex-col gap-3.5";
