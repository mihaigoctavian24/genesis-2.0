/* Class sets for the sign-in screens, composed only from the design tokens in globals.css. */

export const inputClass =
  "w-full rounded-lg border border-c-line bg-c-inset px-3 py-2.5 text-c-ink placeholder:text-c-text-3 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink aria-[invalid=true]:border-c-err";

export const limeButtonClass =
  "w-full rounded-lg bg-c-lime px-4 py-2.5 font-medium text-c-on-lime motion-safe:transition hover:brightness-95 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink disabled:opacity-60";

export const secondaryButtonClass =
  "w-full rounded-lg border border-c-line bg-c-raised px-4 py-2.5 font-medium text-c-ink motion-safe:transition hover:bg-c-inset focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink disabled:opacity-60";

export const linkButtonClass =
  "text-sm text-c-text-2 underline-offset-4 hover:text-c-ink hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink disabled:no-underline disabled:opacity-60";

export const errorTextClass = "text-sm text-c-err-ink";
