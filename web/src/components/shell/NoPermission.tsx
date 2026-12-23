import Image from "next/image";
import { useTranslations } from "next-intl";
import Link from "next/link";
import { Icon } from "./icons";
import { ScreenHeading } from "./ScreenHeading";

/**
 * The "no permissions" state of an area (D-09): shown inside the shell of the person's own role, with HTTP 200 and no
 * redirect, for an area of a role they do not hold, a faculty they have no role on and a faculty that does not exist
 * alike (T-06-31: the page must not tell the three apart). Pencil: T9 · 1 `nrhq5`, the body `pyGWy` (desktop) and
 * `R9m6Tb` (phone): the clay hourglass lying down (300 × 210, phone 200 × 140; the image is the frame's portrait
 * asset, turned a quarter and zoomed 1.2 about its centre, as the frame's fill transform does), the title in Urbanist 34/500 (phone 26), the text in Inter 13.5/1.45 centred (420 wide,
 * phone 300), gap 14 (phone 12), and the lime pill (32 high, phone 44) that leads back home. The wording is its own.
 */
export function NoPermission({ homeHref, homeLabel }: { homeHref: string; homeLabel: string }) {
  const t = useTranslations("Shell.noPermission");
  return (
    <>
      <ScreenHeading title={t("label")} subtitle={t("subtitle")} />
      <section
        data-motion="enter"
        className="enter-rise-soft flex flex-1 flex-col items-center justify-center gap-3 px-5 max-md:min-h-[calc(100dvh-210px)] md:gap-3.5 md:px-0"
      >
        <div aria-hidden="true" className="relative h-[140px] w-[200px] md:h-[210px] md:w-[300px]">
          <div className="absolute top-full left-0 h-[200px] w-[140px] origin-top-left -rotate-90 overflow-hidden md:h-[300px] md:w-[210px]">
            <Image
              src="/images/clepsidra.webp"
              alt=""
              fill
              sizes="(min-width: 768px) 420px, 280px"
              quality={85}
              className="scale-[1.2] object-cover"
            />
          </div>
        </div>
        <h2 className="text-center font-display text-26 font-medium text-c-ink md:text-34">
          {t("title")}
        </h2>
        <p className="w-[300px] max-w-full text-center text-[13.5px] leading-[1.45] text-c-text-2 md:w-[420px]">
          {t("body")}
        </p>
        <Link
          href={homeHref}
          data-motion="lift press nudge"
          className="lime-button rim shell-lift !h-11 !gap-2 !rounded-2xl !pr-[7px] !pl-3 !text-12 md:!h-8"
        >
          {homeLabel}
          <span
            data-lime-arrow
            className="flex size-[18px] items-center justify-center rounded-full bg-c-on-lime text-c-lime"
          >
            <Icon name="check" size={9} />
          </span>
        </Link>
      </section>
    </>
  );
}
