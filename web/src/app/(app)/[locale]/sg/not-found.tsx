import { getLocale, getTranslations } from "next-intl/server";
import Link from "next/link";
import { ScreenHeading } from "@/components/shell/ScreenHeading";

/** An address of the general secretariat's area that leads nowhere, shown inside its shell. */
export default async function SgNotFound() {
  const t = await getTranslations("Shell");
  const locale = await getLocale();
  return (
    <>
      <ScreenHeading title={t("notFound.title")} subtitle={t("notFound.body")} />
      <Link
        href={`/${locale}/sg`}
        data-motion="lift press"
        className="lime-button rim shell-lift w-fit self-start max-md:mx-5"
      >
        {t("notFound.home")}
      </Link>
    </>
  );
}
