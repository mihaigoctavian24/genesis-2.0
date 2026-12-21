/*
 * The theme (P11 · Modul luminos și modul întunecat). By default the app follows the operating system through CSS
 * alone (`prefers-color-scheme`, globals.css); a choice saved in the `theme` cookie overrides it with a `light` or
 * `dark` class on the root. The class is put there before the first paint by THEME_BOOT_SCRIPT, so the prerendered
 * shell stays static (ADR-0015) and no page reads the cookie on the server.
 */

export const THEME_CHOICES = ["light", "dark", "system"] as const;
export type ThemeChoice = (typeof THEME_CHOICES)[number];

export const THEME_COOKIE = "theme";
/** One year, in seconds. */
export const THEME_COOKIE_MAX_AGE = 60 * 60 * 24 * 365;

/** The browser chrome follows the page canvas (`--c-canvas` of each mode, globals.css). */
export const THEME_COLORS = { light: "#e7e6e2", dark: "#0f0f11" } as const;

/** Marks the theme-color tag that pins the browser chrome to a saved choice; it comes first, so it wins. */
const OVERRIDE_ATTRIBUTE = "data-theme-override";

/** Reads a cookie value; anything but `light` or `dark` (absent, `system`, tampered) means the system theme. */
export function parseThemeChoice(value: string | null | undefined): ThemeChoice {
  return value === "light" || value === "dark" || value === "system" ? value : "system";
}

/** The class the root carries for a choice: none for the system theme, which the CSS resolves by itself. */
export function rootClassFor(choice: ThemeChoice): "light" | "dark" | undefined {
  return choice === "system" ? undefined : choice;
}

/** The `theme` cookie for a choice: one year, the whole site, SameSite=Lax, Secure over HTTPS. */
export function themeCookie(choice: ThemeChoice, secure: boolean): string {
  const parts = [
    `${THEME_COOKIE}=${choice}`,
    "Path=/",
    `Max-Age=${THEME_COOKIE_MAX_AGE}`,
    "SameSite=Lax",
  ];
  if (secure) {
    parts.push("Secure");
  }
  return parts.join("; ");
}

/** Puts the class of `choice` on the root and pins the browser chrome to it (or lets it follow the system again). */
export function applyTheme(doc: Document, choice: ThemeChoice): void {
  const root = doc.documentElement;
  const cls = rootClassFor(choice);
  root.classList.remove("light", "dark");
  let pinned = doc.head.querySelector<HTMLMetaElement>(`meta[${OVERRIDE_ATTRIBUTE}]`);
  if (!cls) {
    pinned?.remove();
    return;
  }
  root.classList.add(cls);
  if (!pinned) {
    pinned = doc.createElement("meta");
    pinned.name = "theme-color";
    pinned.setAttribute(OVERRIDE_ATTRIBUTE, "");
    doc.head.prepend(pinned);
  }
  pinned.content = THEME_COLORS[cls];
}

/**
 * Saves a theme choice and applies it at once, without a reload. Where the browser has view transitions the page
 * cross-fades in `--motion-enter` (240 ms; 120 ms under reduced motion, still opacity only: P11 · Mișcare);
 * otherwise it switches instantly.
 */
export function setTheme(choice: ThemeChoice): void {
  document.cookie = themeCookie(choice, window.location.protocol === "https:");
  const root = document.documentElement;
  const update = () => applyTheme(document, choice);
  if (typeof document.startViewTransition !== "function") {
    update();
    return;
  }
  root.dataset.themeSwitch = "";
  const transition = document.startViewTransition(update);
  void transition.finished.finally(() => {
    delete root.dataset.themeSwitch;
  });
}

/**
 * Runs in <head> before the body is parsed: applies a saved `light` or `dark` choice so the first paint already has
 * it. Without one it does nothing and the CSS follows the system. It mirrors parseThemeChoice and applyTheme
 * (theme.test.ts runs it against them); it stays a literal so its hash can join a strict CSP (ADR-0016).
 */
export const THEME_BOOT_SCRIPT =
  `(function(){try{var m=document.cookie.match(/(?:^|;\\s*)${THEME_COOKIE}=(light|dark)(?:;|$)/);if(!m)return;` +
  `var c=m[1],d=document,t=d.createElement("meta");d.documentElement.classList.add(c);` +
  `t.name="theme-color";t.setAttribute("${OVERRIDE_ATTRIBUTE}","");` +
  `t.content=c==="dark"?"${THEME_COLORS.dark}":"${THEME_COLORS.light}";d.head.prepend(t)}catch(e){}})()`;
