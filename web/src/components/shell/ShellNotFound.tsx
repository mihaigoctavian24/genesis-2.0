import { getTranslations } from "next-intl/server";
import { AreaHomeLink } from "./AreaHomeLink";
import { ScreenHeading } from "./ScreenHeading";

/**
 * An address inside an area that leads nowhere, shown inside the shell of the area. The way back is the home of the
 * area: the first `depth` segments of the address after the locale (`sg`, `f/IM`, `admin`), plus `suffix`.
 */
export async function ShellNotFound({ depth, suffix = "" }: { depth: number; suffix?: string }) {
  const t = await getTranslations("Shell");
  return (
    <>
      <ScreenHeading title={t("notFound.title")} subtitle={t("notFound.body")} />
      <AreaHomeLink depth={depth} suffix={suffix}>
        {t("notFound.home")}
      </AreaHomeLink>
    </>
  );
}
