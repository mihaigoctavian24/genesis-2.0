import { setRequestLocale } from "next-intl/server";
import { Suspense } from "react";
import { AuthWindow } from "@/components/auth/AuthWindow";
import { LoginParamsReader } from "@/components/auth/LoginParamsReader";

export default async function LoginPage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = await params;
  setRequestLocale(locale);

  return (
    <>
      <AuthWindow locale={locale} />
      <Suspense fallback={null}>
        <LoginParamsReader locale={locale} />
      </Suspense>
    </>
  );
}
