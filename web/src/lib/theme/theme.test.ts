// @vitest-environment jsdom
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { runInNewContext } from "node:vm";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  applyTheme,
  parseThemeChoice,
  rootClassFor,
  setTheme,
  THEME_BOOT_SCRIPT,
  THEME_COLORS,
  themeCookie,
} from "./theme";

function clearCookie() {
  document.cookie = "theme=; Path=/; Max-Age=0";
}

function pinnedColor(): string | undefined {
  return document.head.querySelector<HTMLMetaElement>("meta[data-theme-override]")?.content;
}

beforeEach(() => {
  document.documentElement.className = "font-vars";
  document.head.innerHTML = "";
  clearCookie();
});

afterEach(() => {
  vi.unstubAllGlobals();
  delete (document as unknown as { startViewTransition?: unknown }).startViewTransition;
});

describe("parseThemeChoice", () => {
  it("keeps the three choices", () => {
    expect(parseThemeChoice("light")).toBe("light");
    expect(parseThemeChoice("dark")).toBe("dark");
    expect(parseThemeChoice("system")).toBe("system");
  });

  it("follows the system for a missing or unknown value", () => {
    expect(parseThemeChoice(undefined)).toBe("system");
    expect(parseThemeChoice(null)).toBe("system");
    expect(parseThemeChoice("")).toBe("system");
    expect(parseThemeChoice("Dark")).toBe("system");
    expect(parseThemeChoice("dark;evil")).toBe("system");
  });

  it("puts a class on the root only for an explicit choice", () => {
    expect(rootClassFor("light")).toBe("light");
    expect(rootClassFor("dark")).toBe("dark");
    expect(rootClassFor("system")).toBeUndefined();
  });
});

describe("themeCookie", () => {
  it("lasts a year on the whole site, SameSite=Lax", () => {
    expect(themeCookie("dark", false)).toBe("theme=dark; Path=/; Max-Age=31536000; SameSite=Lax");
  });

  it("is Secure over HTTPS", () => {
    expect(themeCookie("system", true)).toBe(
      "theme=system; Path=/; Max-Age=31536000; SameSite=Lax; Secure",
    );
  });
});

describe("applyTheme", () => {
  it("swaps the class and keeps the root's other classes", () => {
    applyTheme(document, "dark");
    expect(document.documentElement.className).toBe("font-vars dark");
    applyTheme(document, "light");
    expect(document.documentElement.className).toBe("font-vars light");
    applyTheme(document, "system");
    expect(document.documentElement.className).toBe("font-vars");
  });

  it("pins the browser chrome to the choice, first in <head>, and unpins it for the system", () => {
    document.head.innerHTML =
      '<meta name="theme-color" media="(prefers-color-scheme: light)" content="#e7e6e2">';
    applyTheme(document, "dark");
    expect(document.head.firstElementChild?.getAttribute("content")).toBe(THEME_COLORS.dark);
    applyTheme(document, "light");
    expect(document.head.querySelectorAll("meta[data-theme-override]")).toHaveLength(1);
    expect(pinnedColor()).toBe(THEME_COLORS.light);
    applyTheme(document, "system");
    expect(pinnedColor()).toBeUndefined();
    expect(document.head.querySelectorAll("meta[name=theme-color]")).toHaveLength(1);
  });
});

describe("setTheme", () => {
  it("writes the cookie and applies the choice without a reload", () => {
    setTheme("dark");
    expect(document.cookie).toContain("theme=dark");
    expect(document.documentElement.classList.contains("dark")).toBe(true);
    setTheme("system");
    expect(document.cookie).toContain("theme=system");
    expect(document.documentElement.classList.contains("dark")).toBe(false);
  });

  it("cross-fades through a view transition when the browser has one", async () => {
    let finish: () => void = () => {};
    const finished = new Promise<void>((resolve) => (finish = resolve));
    const start = vi.fn((update: () => void) => {
      expect(document.documentElement.dataset.themeSwitch).toBe("");
      update();
      return { finished };
    });
    (document as unknown as { startViewTransition: unknown }).startViewTransition = start;

    setTheme("light");
    expect(start).toHaveBeenCalledTimes(1);
    expect(document.documentElement.classList.contains("light")).toBe(true);
    finish();
    await finished;
    await Promise.resolve();
    expect(document.documentElement.dataset.themeSwitch).toBeUndefined();
  });
});

describe("THEME_BOOT_SCRIPT", () => {
  // Runs the script as the page would, with only `document` in scope.
  const boot = () => {
    runInNewContext(THEME_BOOT_SCRIPT, { document });
  };

  it("does nothing without a saved choice, so the CSS follows the system", () => {
    boot();
    expect(document.documentElement.className).toBe("font-vars");
    expect(pinnedColor()).toBeUndefined();
  });

  it("does nothing for a saved `system` or a tampered value", () => {
    document.cookie = "theme=system; Path=/";
    boot();
    document.cookie = "theme=darkish; Path=/";
    boot();
    expect(document.documentElement.className).toBe("font-vars");
  });

  it.each(["light", "dark"] as const)("applies a saved %s choice like applyTheme", (choice) => {
    document.cookie = `other=1; Path=/`;
    document.cookie = `theme=${choice}; Path=/`;
    boot();
    const booted = { cls: document.documentElement.className, head: document.head.innerHTML };
    document.documentElement.className = "font-vars";
    document.head.innerHTML = "";
    applyTheme(document, choice);
    expect(booted).toEqual({
      cls: document.documentElement.className,
      head: document.head.innerHTML,
    });
    document.cookie = "other=; Path=/; Max-Age=0";
  });
});

describe("THEME_COLORS", () => {
  it("are the canvas of each mode in globals.css", () => {
    const css = readFileSync(join(process.cwd(), "src/app/globals.css"), "utf8");
    const light = /^:root \{\n([\s\S]*?)\n\}/m.exec(css)?.[1] ?? "";
    const dark = /@variant dark \{\n([\s\S]*?)\n {2}\}/m.exec(css)?.[1] ?? "";
    expect(light).toContain(`--c-canvas: ${THEME_COLORS.light};`);
    expect(dark).toContain(`--c-canvas: ${THEME_COLORS.dark};`);
  });
});
