"use client";

import { usePathname } from "next/navigation";
import { PANEL_COOKIE } from "./shell-state";
import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from "react";

/*
 * The state the persistent shell keeps while the person moves between screens. The shell lives in the layout of the
 * route group, so this provider is never remounted by a navigation: the panel stays folded or open, and an open
 * drawer stays open until it is closed.
 */

export type Overlay = "notifications" | "more" | "panel";

interface ShellState {
  collapsed: boolean;
  setCollapsed: (collapsed: boolean) => void;
  overlay: Overlay | null;
  openOverlay: (overlay: Overlay) => void;
  closeOverlay: () => void;
  /** The overlays opened at least once: their code is loaded from then on and they animate out when closed. */
  seen: ReadonlySet<Overlay>;
}

const ShellContext = createContext<ShellState | null>(null);

export function useShell(): ShellState {
  const context = useContext(ShellContext);
  if (context === null) {
    throw new Error("useShell needs a ShellProvider");
  }
  return context;
}

/** The folded state of the panel is a preference of the person: a one-year cookie the server layout reads back. */
function savePanel(collapsed: boolean): void {
  const secure = window.location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `${PANEL_COOKIE}=${collapsed ? "collapsed" : "open"}; Path=/; Max-Age=31536000; SameSite=Lax${secure}`;
}

export function ShellProvider({
  initialCollapsed,
  children,
}: {
  initialCollapsed: boolean;
  children: ReactNode;
}) {
  const [collapsed, setCollapsedState] = useState(initialCollapsed);
  const [overlay, setOverlay] = useState<Overlay | null>(null);
  const [seen, setSeen] = useState<ReadonlySet<Overlay>>(() => new Set());

  const setCollapsed = useCallback((value: boolean) => {
    setCollapsedState(value);
    savePanel(value);
  }, []);
  const openOverlay = useCallback((next: Overlay) => {
    setOverlay(next);
    setSeen((current) => (current.has(next) ? current : new Set(current).add(next)));
  }, []);
  const closeOverlay = useCallback(() => setOverlay(null), []);

  // A drawer closes when the person lands on another screen; the shell itself stays. (State is adjusted while
  // rendering, the pattern React documents for "reset state when a value changes".)
  const pathname = usePathname();
  const [lastPath, setLastPath] = useState(pathname);
  if (lastPath !== pathname) {
    setLastPath(pathname);
    setOverlay(null);
  }

  const value = useMemo(
    () => ({ collapsed, setCollapsed, overlay, openOverlay, closeOverlay, seen }),
    [collapsed, setCollapsed, overlay, openOverlay, closeOverlay, seen],
  );
  return <ShellContext.Provider value={value}>{children}</ShellContext.Provider>;
}
