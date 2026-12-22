import { hasLocale } from "next-intl";
import { setRequestLocale } from "next-intl/server";
import { headers } from "next/headers";
import { notFound } from "next/navigation";
import type { ReactNode } from "react";
import { routing } from "@/i18n/routing";
import "../../globals.css";
import { RootHtml } from "../../root-shell";
import { Providers } from "./providers";

export { generateMetadata, viewport } from "../../root-shell";

/** The signed-in area renders per request so its scripts can carry the nonce the proxy issues. */
export const instant = false;

export function generateStaticParams() {
  return routing.locales.map((locale) => ({ locale }));
}

export default async function AppLocaleLayout({
  children,
  params,
}: {
  children: ReactNode;
  params: Promise<{ locale: string }>;
}) {
  const { locale } = await params;
  if (!hasLocale(routing.locales, locale)) {
    notFound();
  }
  setRequestLocale(locale);
  const nonce = (await headers()).get("x-nonce") ?? undefined;

  return (
    <RootHtml locale={locale} nonce={nonce}>
      <Providers>{children}</Providers>
    </RootHtml>
  );
}
