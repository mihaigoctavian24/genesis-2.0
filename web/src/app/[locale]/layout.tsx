import { SerwistProvider } from "@serwist/turbopack/react";
import type { Metadata, Viewport } from "next";
import { hasLocale, NextIntlClientProvider } from "next-intl";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { notFound } from "next/navigation";
import type { ReactNode } from "react";
import { geistMono, inter, urbanist } from "@/app/fonts";
import { routing } from "@/i18n/routing";
import { THEME_BOOT_SCRIPT, THEME_COLORS } from "@/lib/theme/theme";
import "../globals.css";
import { Providers } from "./providers";

export function generateStaticParams() {
  return routing.locales.map((locale) => ({ locale }));
}

/**
 * Form controls, scrollbars and the browser chrome follow the theme the system asks for (a saved choice pins them).
 * `viewport-fit=cover` lets the page run under the status bar and the home indicator where the browser gives it the
 * whole screen (the installed PWA, landscape) and gives `env(safe-area-inset-*)` its values there; the layouts already
 * pad by them. `resizes-content` makes Chrome on Android shrink the layout viewport for the keyboard, so `dvh` and
 * fixed layers stay above it; iOS Safari ignores it and the sign-in window handles it (AuthDialog, `visualViewport`).
 * Zoom stays allowed.
 */
export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
  viewportFit: "cover",
  interactiveWidget: "resizes-content",
  colorScheme: "light dark",
  themeColor: [
    { media: "(prefers-color-scheme: light)", color: THEME_COLORS.light },
    { media: "(prefers-color-scheme: dark)", color: THEME_COLORS.dark },
  ],
};

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({ locale, namespace: "Meta" });
  return { title: t("title"), description: t("description") };
}

export default async function LocaleLayout({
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

  return (
    // The boot script may add the saved theme's class before hydration.
    <html
      lang={locale}
      className={`${urbanist.variable} ${inter.variable} ${geistMono.variable}`}
      suppressHydrationWarning
    >
      <head>
        {/* A constant from src/lib/theme, never user input: it applies a saved theme before the first paint. */}
        {/* eslint-disable-next-line react/no-danger */}
        <script dangerouslySetInnerHTML={{ __html: THEME_BOOT_SCRIPT }} />
      </head>
      <body className="font-ui">
        <SerwistProvider swUrl="/serwist/sw.js">
          <NextIntlClientProvider>
            <Providers>{children}</Providers>
          </NextIntlClientProvider>
        </SerwistProvider>
      </body>
    </html>
  );
}
