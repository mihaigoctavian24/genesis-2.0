/**
 * Keeps the sign-in window inside the part of the screen the user can see. iOS Safari does not shrink the layout
 * viewport when the software keyboard opens: it lays the keyboard over the page and scrolls the visual viewport to
 * the focused field, so a fixed sheet anchored to the bottom ends up behind the keyboard. The window's layer is
 * therefore moved onto the visual viewport (`--vv-top`, `--vv-height`) while it differs from the layout viewport, and
 * the focused field is scrolled into view inside the window. Chrome on Android resizes the layout viewport instead
 * (`interactive-widget=resizes-content`), so there the visual viewport matches and nothing is corrected.
 */

/** The parts of `VisualViewport` the fit reads. */
export interface VisualViewportLike {
  height: number;
  offsetTop: number;
  scale: number;
}

/** Where the layer goes, in CSS pixels from the top of the layout viewport. */
export interface ViewportFit {
  top: number;
  height: number;
  /** Whether something (the keyboard) covers the bottom of the layout viewport. */
  keyboard: boolean;
}

/**
 * The fit for the current visual viewport, or `null` when it covers the whole layout viewport (a desktop, a phone
 * without the keyboard) or when the user has zoomed in, whose view is left as it is.
 */
export function fitToVisualViewport(
  layoutHeight: number,
  viewport: VisualViewportLike,
): ViewportFit | null {
  if (Math.abs(viewport.scale - 1) > 0.01) {
    return null;
  }
  const top = Math.max(0, viewport.offsetTop);
  const covered = layoutHeight - viewport.height - top;
  if (covered < 1 && top < 1) {
    return null;
  }
  return { top, height: viewport.height, keyboard: covered >= 1 };
}

/** The gap kept between the focused field and the edges of the window when it is scrolled into view. */
const MARGIN = 16;

/**
 * Scrolls `panel` so that the focused element's field (its `[data-field]` block, label included) is inside it,
 * together with its form's submit button when both fit. Only the panel scrolls: `scrollIntoView` would also scroll
 * the page behind, which iOS already moves on its own.
 */
export function revealFocused(panel: HTMLElement): void {
  const focused = document.activeElement;
  if (!(focused instanceof HTMLElement) || focused === panel || !panel.contains(focused)) {
    return;
  }
  const target = focused.closest<HTMLElement>("[data-field]") ?? focused;
  const box = panel.getBoundingClientRect();
  const field = target.getBoundingClientRect();
  let { top, bottom } = field;
  const submit = focused.closest("form")?.querySelector<HTMLElement>('button[type="submit"]');
  if (submit) {
    const button = submit.getBoundingClientRect();
    const withButton = { top: Math.min(top, button.top), bottom: Math.max(bottom, button.bottom) };
    if (withButton.bottom - withButton.top <= box.height - 2 * MARGIN) {
      ({ top, bottom } = withButton);
    }
  }
  if (bottom > box.bottom - MARGIN) {
    panel.scrollTop += Math.min(bottom - box.bottom + MARGIN, top - box.top - MARGIN);
  } else if (top < box.top + MARGIN) {
    panel.scrollTop -= box.top + MARGIN - top;
  }
}

/**
 * Follows the visual viewport while the window is open: sets `data-fit`, `data-keyboard`, `--vv-top` and
 * `--vv-height` on `layer` and keeps the focused field of `panel` visible. Returns the cleanup.
 */
export function followVisualViewport(layer: HTMLElement, panel: HTMLElement): () => void {
  const viewport = window.visualViewport;
  if (!viewport) {
    return () => {};
  }
  let frame = 0;

  const apply = () => {
    frame = 0;
    const fit = fitToVisualViewport(document.documentElement.clientHeight, viewport);
    if (fit) {
      layer.style.setProperty("--vv-top", `${fit.top}px`);
      layer.style.setProperty("--vv-height", `${fit.height}px`);
      layer.setAttribute("data-fit", "");
      layer.toggleAttribute("data-keyboard", fit.keyboard);
    } else {
      layer.style.removeProperty("--vv-top");
      layer.style.removeProperty("--vv-height");
      layer.removeAttribute("data-fit");
      layer.removeAttribute("data-keyboard");
    }
    revealFocused(panel);
  };
  const schedule = () => {
    if (!frame) {
      frame = requestAnimationFrame(apply);
    }
  };

  viewport.addEventListener("resize", schedule);
  viewport.addEventListener("scroll", schedule);
  panel.addEventListener("focusin", schedule);
  apply();

  return () => {
    cancelAnimationFrame(frame);
    viewport.removeEventListener("resize", schedule);
    viewport.removeEventListener("scroll", schedule);
    panel.removeEventListener("focusin", schedule);
  };
}
