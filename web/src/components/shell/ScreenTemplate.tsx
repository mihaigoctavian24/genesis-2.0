import type { ReactNode } from "react";

/**
 * The body of the `template.tsx` of every shell area. A template is remounted by every navigation inside its
 * segment, while the layout above it is not: wrapping the page here makes the screen (and only the screen) enter
 * with the entrance of P11 · Mișcare, and leaves the rail, the panel and the header untouched. The entrance never
 * starts from zero opacity (the title is the LCP element).
 */
export function ScreenTemplate({ children }: { children: ReactNode }) {
  return (
    <div
      data-motion="enter"
      className="enter-rise-soft flex min-h-0 flex-1 flex-col gap-4 max-md:contents"
    >
      {children}
    </div>
  );
}
