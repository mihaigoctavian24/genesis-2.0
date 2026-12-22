import type { ReactNode } from "react";

/**
 * The title block of a screen (the screen renders it, so a navigation changes it and nothing else of the header).
 * Desktop and tablet: a 34 px title with the subtitle under it, leaving room for the bell on the right and, on a
 * tablet, for the panel button on the left. Phone: the eyebrow line over a 26 px title, leaving room for the avatar.
 * One heading serves both: only its size and the line around it change with the width.
 */
export function ScreenHeading({
  title,
  subtitle,
  eyebrow,
}: {
  title: ReactNode;
  subtitle?: ReactNode;
  /** The small line over the title on a phone; defaults to the subtitle. */
  eyebrow?: ReactNode;
}) {
  const phoneLine = eyebrow ?? subtitle;
  return (
    <header className="flex flex-col gap-0.5 pt-1 pr-[72px] pb-[18px] pl-5 md:gap-1 md:p-0 md:pr-[54px] md:max-xl:pl-[54px]">
      {phoneLine ? (
        <p className="order-first text-12 text-c-text-3 md:hidden">{phoneLine}</p>
      ) : null}
      <h1 className="font-display text-26 font-semibold tracking-[-0.4px] text-c-ink md:text-34 md:font-medium md:tracking-[-0.5px]">
        {title}
      </h1>
      {subtitle ? <p className="hidden text-13 text-c-text-3 md:block">{subtitle}</p> : null}
    </header>
  );
}
