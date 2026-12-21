/*
 * Helpers for the motion of the sign-in window (P11 · Mișcare). The motion itself is CSS (globals.css, the
 * `--motion-*` tokens); these only decide when the browser can play it and wait for it to end.
 */

/** The name the window and the button that opens it share while one grows out of the other. */
export const MORPH_NAME = "auth-window";

/**
 * Whether the window can grow out of its button through a view transition: a browser with the View Transitions
 * API, a screen wide enough for the centred window (a phone gets the sheet), and motion allowed.
 */
export function canMorph(): boolean {
  return (
    typeof document !== "undefined" &&
    typeof document.startViewTransition === "function" &&
    typeof window.matchMedia === "function" &&
    window.matchMedia("(min-width: 48rem) and (prefers-reduced-motion: no-preference)").matches
  );
}

/**
 * Runs `update` inside a view transition, with `data-auth-morph="<phase>"` on the root while it plays so the CSS can
 * time the opening and the closing differently; `cleanup` runs once the transition has ended or was skipped.
 */
export function morph(phase: "open" | "close", update: () => void, cleanup?: () => void): void {
  const root = document.documentElement;
  if (phase === "close") {
    delete root.dataset.authMorphed;
  }
  root.dataset.authMorph = phase;
  const transition = document.startViewTransition(update);
  void transition.finished.finally(() => {
    if (root.dataset.authMorph === phase) {
      delete root.dataset.authMorph;
      // A window that grew out of its button must not replay its own entrance once the transition is over.
      if (phase === "open") {
        root.dataset.authMorphed = "";
      }
    }
    cleanup?.();
  });
}

/**
 * Calls `done` once the finite animations under `element` have ended; at once when there are none or the browser
 * has no Web Animations API (tests), and at the latest after `limit` ms, so a stalled animation never traps the
 * window open.
 */
export function afterAnimations(element: Element | null, done: () => void, limit = 400): void {
  const animations = (element?.getAnimations?.({ subtree: true }) ?? []).filter(
    (animation) => animation.effect?.getComputedTiming().endTime !== Infinity,
  );
  if (animations.length === 0) {
    done();
    return;
  }
  let called = false;
  const finish = () => {
    if (!called) {
      called = true;
      done();
    }
  };
  void Promise.allSettled(animations.map((animation) => animation.finished)).then(finish);
  window.setTimeout(finish, limit);
}

/** Forgets that the window grew out of its button, so a window closed without a transition plays its own exit. */
export function clearMorphed(): void {
  delete document.documentElement.dataset.authMorphed;
}
