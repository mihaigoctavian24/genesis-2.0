import { setRequestLocale } from "next-intl/server";
import { Suspense, use } from "react";
import { AccountPanel } from "@/components/auth/AccountPanel";
import { AccountWithQuery } from "@/components/auth/AccountWithQuery";

/** The home screen: the framed main area of the approved set (on a phone, the screen itself). */
export default function HomePage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = use(params);
  setRequestLocale(locale);

  return (
    <div className="min-h-dvh bg-c-canvas md:h-dvh md:min-h-0 md:p-4">
      <main className="flex min-h-dvh flex-col md:frame md:h-full md:min-h-0 md:gap-4 md:bg-c-surface md:p-6">
        <Suspense fallback={<AccountPanel />}>
          <AccountWithQuery />
        </Suspense>
      </main>
    </div>
  );
}
