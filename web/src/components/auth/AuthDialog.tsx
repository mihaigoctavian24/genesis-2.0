"use client";

import { useEffect, useId, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { CloseIcon, LogInIcon } from "./icons";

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
  children: ReactNode;
}

/** Makes every other child of `body` inert while the dialog is open; returns the undo. */
function isolate(host: HTMLElement): () => void {
  const changed: Element[] = [];
  for (const element of document.body.children) {
    if (element !== host && !element.hasAttribute("inert") && element.tagName !== "SCRIPT") {
      element.setAttribute("inert", "");
      changed.push(element);
    }
  }
  return () => {
    for (const element of changed) {
      element.removeAttribute("inert");
    }
  };
}

/**
 * The sign-in window (T1 frames „fereastra deschisă”): a 400 px window centred over the blurred veil of the scene;
 * on a phone, a sheet 8 px from the edges with a handle. It is rendered in a layer of its own, makes the rest of the
 * page inert, keeps Tab and Escape working even when focus has fallen out of it (a button that became disabled),
 * and returns focus to whatever opened it.
 */
export function AuthDialog({
  title,
  closeLabel,
  onClose,
  icon,
  dismissOnVeil = true,
  children,
}: AuthDialogProps) {
  const titleId = useId();
  const panel = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);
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
    const overflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    return () => {
      restore();
      host.remove();
      document.body.style.overflow = overflow;
      opener?.focus();
    };
  }, [host, opener]);

  useEffect(() => {
    const node = panel.current;
    if (node && !node.contains(document.activeElement)) {
      node.querySelector<HTMLElement>(FOCUSABLE)?.focus();
    }

    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        event.stopPropagation();
        onCloseRef.current();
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

  if (!host) {
    return null;
  }

  return createPortal(
    <div className="fixed inset-0 z-40 flex items-end justify-center px-2 pb-[max(0.5rem,env(safe-area-inset-bottom))] md:items-center md:p-0">
      <div
        aria-hidden="true"
        className="absolute inset-0 bg-c-scrim backdrop-blur-[2px] md:inset-4 md:rounded-28"
        onClick={() => {
          if (dismissOnVeil) {
            onClose();
          }
        }}
      />
      <div
        ref={panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        className="relative flex max-h-[calc(100dvh-1rem)] w-full flex-col gap-3.5 overflow-y-auto rounded-28 bg-c-raised px-5 pb-6 shadow-dialog md:max-h-[calc(100dvh-2rem)] md:w-100 md:p-6"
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
          <h2 id={titleId} className="flex-1 font-display text-20 font-medium text-c-ink">
            {title}
          </h2>
          <button
            type="button"
            aria-label={closeLabel}
            onClick={() => onClose()}
            className="glass-button rim size-11 shrink-0 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink"
          >
            <CloseIcon className="size-4" />
          </button>
        </div>
        {children}
      </div>
    </div>,
    host,
  );
}
