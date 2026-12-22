import { useTranslations } from "next-intl";
import { setRequestLocale } from "next-intl/server";
import { use } from "react";

export default function OfflinePage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = use(params);
  setRequestLocale(locale);
  const t = useTranslations("Offline");

  return (
    <main className="bg-c-canvas text-c-ink">
      <h1>{t("title")}</h1>
      <p>{t("body")}</p>
    </main>
  );
}
