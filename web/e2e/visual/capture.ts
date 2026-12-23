import type { Page } from "@playwright/test";
import { mkdirSync, readdirSync } from "node:fs";
import { join } from "node:path";

export type CaptureVariant = "desktop" | "tableta" | "telefon";
export type CaptureTheme = "light" | "dark";

export interface CaptureOptions {
  /** The screen, for the log only (the directory already belongs to one screen). */
  screen: string;
  /** The state shown: `principal`, `fereastra`, `gol`, `eroare`... */
  state: string;
  variant: CaptureVariant;
  theme: CaptureTheme;
  /** Waits for this selector before the shot (the content that should be there). */
  ready?: string;
}

/** The size of the frame the page is compared with in Pencil. */
export const FRAME_SIZE = {
  desktop: { width: 1440, height: 900 },
  tableta: { width: 1180, height: 820 },
  telefon: { width: 390, height: 844 },
} as const;

/** Where the shots go: the folder of one screen's pairs, outside the public repository. */
export function captureDir(): string {
  const dir = process.env.GENESIS_1LA1_DIR;
  if (!dir) {
    throw new Error(
      "set GENESIS_1LA1_DIR to the folder of the screen's pairs (the private planning folder)",
    );
  }
  mkdirSync(dir, { recursive: true });
  return dir;
}

/**
 * The number a shot gets in its folder: the one it already has (a new shot of the same state replaces the old one),
 * otherwise the next free one.
 */
export function numberFor(dir: string, suffix: string): string {
  const files = readdirSync(dir);
  const existing = files.find((name) => name.endsWith(`-${suffix}-pagina.png`));
  if (existing) {
    return existing.slice(0, existing.indexOf("-"));
  }
  const used = files.map((name) => Number(/^(\d+)-/.exec(name)?.[1])).filter(Number.isFinite);
  return String(Math.max(0, ...used) + 1).padStart(2, "0");
}

/**
 * Saves the page, at the size of its Pencil frame and in the theme asked for, as
 * `<GENESIS_1LA1_DIR>/<NN>-<state>-<variant>-<theme>-pagina.png`; the Pencil export goes beside it as `...-pencil.png`.
 * Call it once the page shows the state; it sets the `theme` cookie for the next loads and puts the theme on the page now.
 */
export async function capture(page: Page, options: CaptureOptions): Promise<string> {
  const { state, variant, theme, ready } = options;
  const dir = captureDir();
  await page.setViewportSize(FRAME_SIZE[variant]);
  await page.emulateMedia({ colorScheme: theme });
  const origin = new URL(page.url()).origin;
  await page.context().addCookies([{ name: "theme", value: theme, url: origin, sameSite: "Lax" }]);
  await page.evaluate((chosen) => {
    document.documentElement.classList.remove("light", "dark");
    document.documentElement.classList.add(chosen);
  }, theme);
  if (ready) {
    await page.locator(ready).first().waitFor();
  }
  await page.evaluate(() => document.fonts.ready);
  // Entrances finish before the shot, so the frame is compared at rest.
  await page.waitForTimeout(900);
  const file = join(
    dir,
    `${numberFor(dir, `${state}-${variant}-${theme}`)}-${state}-${variant}-${theme}-pagina.png`,
  );
  await page.screenshot({ path: file, fullPage: false });
  return file;
}

export async function statusBar(page: Page) {
  // After hydration, which would otherwise reset the node.
  await page.waitForLoadState("networkidle");
  // A browser on a phone starts the page under the status bar; the frames draw it, so its 46 px come back here, for
  // the page and for the drawers that sit at the top of the screen (a constructed sheet, which the CSP allows).
  await page.evaluate(() => {
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(
      "[data-shell]{padding-top:46px !important}[role=dialog].sheet-motion{top:65px !important}[role=dialog].pop-motion{top:46px !important}",
    );
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
  });
}
