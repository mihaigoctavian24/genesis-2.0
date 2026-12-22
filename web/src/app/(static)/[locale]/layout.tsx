import { hasLocale } from "next-intl";
import { getMessages, setRequestLocale } from "next-intl/server";
import { notFound } from "next/navigation";
import type { ReactNode } from "react";
import { pickNamespaces } from "@/i18n/load-messages";
import { routing } from "@/i18n/routing";
import "../../globals.css";
import { RootHtml } from "../../root-shell";
import { Providers } from "./providers";

export { generateMetadata, viewport } from "../../root-shell";

/** The namespaces this route group's client components read. */
const CLIENT_NAMESPACES = ["Auth", "Common", "Errors", "Meta", "Offline"];

export function generateStaticParams() {
  return routing.locales.map((locale) => ({ locale }));
}

/** The prerendered root: sign-in and the offline page. It never reads request data, so it stays static. */
export default async function StaticLocaleLayout({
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
  const messages = pickNamespaces(await getMessages(), CLIENT_NAMESPACES);

  return (
    <RootHtml locale={locale} messages={messages}>
      <Providers>{children}</Providers>
    </RootHtml>
  );
}
