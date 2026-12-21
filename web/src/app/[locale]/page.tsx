import { useTranslations } from "next-intl";
import { setRequestLocale } from "next-intl/server";
import { Suspense, use } from "react";
import { AccountPanel } from "@/components/auth/AccountPanel";
import { AccountWithQuery } from "@/components/auth/AccountWithQuery";

export default function HomePage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = use(params);
  setRequestLocale(locale);
  const t = useTranslations("Home");

  return (
    <main className="flex min-h-dvh flex-col gap-6 bg-c-canvas px-6 py-12 text-c-ink md:px-20">
      <header>
        <h1 className="font-display text-3xl font-semibold">{t("heading")}</h1>
        <p className="mt-2 text-c-text-2">{t("lead")}</p>
      </header>
      <Suspense fallback={<AccountPanel />}>
        <AccountWithQuery />
      </Suspense>
    </main>
  );
}
