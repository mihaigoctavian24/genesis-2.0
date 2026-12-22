"use client";

import {
  useEffect,
  useEffectEvent,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { createPortal } from "react-dom";
import { CloseIcon, LogInIcon } from "./icons";
import { KEYBOARD_PROXY_ATTRIBUTE } from "./keyboard-proxy";
import { afterAnimations, canMorph } from "./motion";
import { followVisualViewport } from "./visual-viewport";

const FOCUSABLE =
  'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

interface AuthDialogProps {
  title: string;
  closeLabel: string;
  onClose: () => void;
  /** The icon in the chip before the title; the sign-in arrow by default. */
  icon?: ReactNode;
  /**
   * Whether a click on the veil closes the window. Off while a step is under way (a code sent, a factor being
   * enrolled, a new password being chosen), so a stray click does not throw away what the user has done.
   */
  dismissOnVeil?: boolean;
  /**
   * Whether the caller grows the window out of its opener and shrinks it back through a view transition (on a wide
   * screen with motion allowed, `canMorph`); the window then carries the shared name and skips its own exit.
   */
  morph?: boolean;
  /**
   * Whether the window opens over the sign-in cover: on a phone the veil then carries the colour of the veiled
   * cover's top edge, which iOS Safari reads for the status bar band (`cover-edge-veiled`).
   */
  coverEdge?: boolean;
  children: ReactNode;
}

/**
 * Makes every other child of `body` inert while the dialog is open; returns the undo, which runs once. The stand-in
 * field that holds the iOS keyboard while the window opens (`holdKeyboard`) stays live: an inert field loses focus,
 * and the keyboard would close before the window's first field takes it.
 */
function isolate(host: HTMLElement): () => void {
  const changed: Element[] = [];
  for (const element of document.body.children) {
    if (
      element !== host &&
      !element.hasAttribute("inert") &&
      !element.hasAttribute(KEYBOARD_PROXY_ATTRIBUTE) &&
      element.tagName !== "SCRIPT"
    ) {
      element.setAttribute("inert", "");
      changed.push(element);
    }
  }
  return () => {
    for (const element of changed.splice(0)) {
      element.removeAttribute("inert");
    }
  };
}

/**
 * The sign-in window (T1 frames „fereastra deschisă”): a 400 px window centred over the blurred veil of the scene;
 * on a phone, a sheet 8 px from the edges with a handle. It is rendered in a layer of its own, makes the rest of the
 * page inert, keeps Tab and Escape working even when focus has fallen out of it (a button that became disabled),
 * and returns focus to whatever opened it. While the software keyboard is open, the layer sits on the visible part of
 * the screen (iOS lays the keyboard over the page instead of resizing it) and the window scrolls inside itself to
 * keep the focused field, with its form's button when both fit, in view (`followVisualViewport`).
 *
 * Motion (P11 · Mișcare): the veil fades in while the window enters (scale 0.98 -> 1, 8 px rise; the sheet slides up
 * on a phone); a close plays the reverse in 160 ms before `onClose`, with the page already live again and focus back
 * on the opener, so the animation never holds focus. When the window grows out of its button through a view
 * transition (`morph`), the caller animates the close and `onClose` runs at once. The body follows the height of
 * its content, so switching between steps never jumps.
 */
export function AuthDialog({
  title,
  closeLabel,
  onClose,
  icon,
  dismissOnVeil = true,
  morph = false,
  coverEdge = false,
  children,
}: AuthDialogProps) {
  const titleId = useId();
  const layer = useRef<HTMLDivElement>(null);
  const panel = useRef<HTMLDivElement>(null);
  const body = useRef<HTMLDivElement>(null);
  const content = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);
  const restoreRef = useRef<() => void>(undefined);
  const closing = useRef(false);
  // Read during the first render, before the forms inside move focus to their first field.
  const [opener] = useState(() =>
    typeof document !== "undefined" && document.activeElement instanceof HTMLElement
      ? document.activeElement
      : null,
  );
  const [host] = useState(() => {
    if (typeof document === "undefined") {
      return null;
    }
    const element = document.createElement("div");
    element.dataset.authDialog = "";
    return element;
  });

  useEffect(() => {
    onCloseRef.current = onClose;
  });

  // A layout effect, so the layer is in the document before the forms' effects focus their first field.
  useLayoutEffect(() => {
    if (!host) {
      return;
    }
    document.body.append(host);
    const restore = isolate(host);
    restoreRef.current = restore;
    const overflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    return () => {
      restore();
      host.remove();
      document.body.style.overflow = overflow;
      opener?.focus();
    };
  }, [host, opener]);

  // The body keeps its height while the content changes, then moves to the new one (CSS transition, 240 ms). At rest
  // the height is automatic and nothing is clipped, so the shadows and focus rings of the forms stay whole.
  useLayoutEffect(() => {
    const outer = body.current;
    const inner = content.current;
    if (!outer || !inner || typeof ResizeObserver === "undefined") {
      return;
    }
    let last = inner.offsetHeight;
    let timer: number | undefined;
    const release = () => {
      outer.style.height = "";
      outer.style.overflow = "";
    };
    const observer = new ResizeObserver(() => {
      const next = inner.offsetHeight;
      const from = outer.style.height ? outer.getBoundingClientRect().height : last;
      last = next;
      if (Math.abs(next - from) < 1 || getComputedStyle(outer).transitionDuration === "0s") {
        release();
        return;
      }
      outer.style.overflow = "hidden";
      outer.style.height = `${from}px`;
      void outer.offsetHeight;
      outer.style.height = `${next}px`;
      window.clearTimeout(timer);
      timer = window.setTimeout(release, 320);
    });
    observer.observe(inner);
    return () => {
      observer.disconnect();
      window.clearTimeout(timer);
    };
  }, []);

  // iOS lays the keyboard over the page instead of resizing it: the layer follows the visible part of the screen.
  useLayoutEffect(() => {
    if (!layer.current || !panel.current) {
      return;
    }
    return followVisualViewport(layer.current, panel.current);
  }, []);

  const onEscape = useEffectEvent(() => requestClose());

  useEffect(() => {
    const node = panel.current;
    if (node && !node.contains(document.activeElement)) {
      node.querySelector<HTMLElement>(FOCUSABLE)?.focus();
    }

    function onKeyDown(event: KeyboardEvent) {
      if (closing.current) {
        return;
      }
      if (event.key === "Escape") {
        event.stopPropagation();
        onEscape();
        return;
      }
      if (event.key !== "Tab" || !panel.current) {
        return;
      }
      const items = [...panel.current.querySelectorAll<HTMLElement>(FOCUSABLE)];
      const first = items[0];
      const last = items[items.length - 1];
      if (!first || !last) {
        event.preventDefault();
        return;
      }
      const inside = panel.current.contains(document.activeElement);
      if (!inside) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
      } else if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    }

    document.addEventListener("keydown", onKeyDown, true);
    return () => document.removeEventListener("keydown", onKeyDown, true);
  }, []);

  /** Plays the exit (unless the caller morphs the window back into its button), then closes. */
  function requestClose() {
    if (closing.current) {
      return;
    }
    if (morph && canMorph()) {
      onCloseRef.current();
      return;
    }
    closing.current = true;
    restoreRef.current?.();
    opener?.focus();
    layer.current?.setAttribute("data-closing", "");
    afterAnimations(layer.current, () => onCloseRef.current());
  }

  if (!host) {
    return null;
  }

  return createPortal(
    <div
      ref={layer}
      className="fixed inset-0 z-40 flex items-end justify-center px-2 pb-[max(0.5rem,env(safe-area-inset-bottom))] data-fit:bottom-auto data-fit:top-(--vv-top) data-fit:h-(--vv-height) data-keyboard:pb-2 md:items-center md:p-0"
    >
      {/*
        The veil is fixed to the layout viewport, not to the layer: while the keyboard is up the layer shrinks to the
        visual viewport, but iOS draws its URL pill, the form bar and the keyboard translucent over the page below
        it, so a veil confined to the layer would leave the cover showing through there. It also runs a screen
        further down, for the band below the layout viewport that the keyboard covers.
      */}
      <div
        aria-hidden="true"
        data-auth-veil=""
        className="auth-veil fixed inset-x-0 top-0 bottom-[-100lvh] bg-c-scrim backdrop-blur-[2px] md:inset-4 md:rounded-28"
        onClick={() => {
          if (dismissOnVeil) {
            requestClose();
          }
        }}
      />
      {coverEdge ? (
        <div
          aria-hidden="true"
          className="auth-veil pointer-events-none fixed inset-x-0 top-0 h-4 cover-edge-veiled md:hidden"
        />
      ) : null}
      <div
        ref={panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        className={`auth-panel relative flex max-h-[calc(var(--vv-height,100dvh)-1rem)] w-full flex-col gap-3.5 overflow-y-auto overscroll-contain rounded-28 bg-c-raised px-5 pb-6 shadow-dialog md:max-h-[calc(100dvh-2rem)] md:w-100 md:p-6 ${morph ? "md:[view-transition-name:auth-window]" : ""}`}
      >
        <div aria-hidden="true" className="flex h-2.5 shrink-0 items-end justify-center md:hidden">
          <span className="h-1 w-9 rounded-2 bg-c-text-3" />
        </div>
        <div className="flex w-full items-center gap-3">
          <span
            aria-hidden="true"
            className="flex size-9 shrink-0 items-center justify-center rounded-full bg-c-inset text-c-ink"
          >
            {icon ?? <LogInIcon className="size-4" />}
          </span>
          <h2
            key={title}
            id={titleId}
            className="enter-fade flex-1 font-display text-20 font-medium text-c-ink"
          >
            {title}
          </h2>
          <button
            type="button"
            aria-label={closeLabel}
            onClick={requestClose}
            className="glass-button rim size-11 shrink-0 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink"
          >
            <CloseIcon className="size-4" />
          </button>
        </div>
        <div ref={body} className="auth-body shrink-0">
          <div ref={content}>{children}</div>
        </div>
      </div>
    </div>,
    host,
  );
}
