"use client";

import { useEffect, useId, useRef, type ReactNode } from "react";

const FOCUSABLE =
  'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

interface AuthDialogProps {
  title: string;
  closeLabel: string;
  onClose: () => void;
  children: ReactNode;
}

/**
 * The sign-in window: a centred dialog over a dimmed veil, a bottom sheet with a handle on a phone. It traps focus,
 * closes with Escape or a click on the veil, and returns focus to whatever opened it.
 */
export function AuthDialog({ title, closeLabel, onClose, children }: AuthDialogProps) {
  const titleId = useId();
  const panel = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);
  useEffect(() => {
    onCloseRef.current = onClose;
  });

  useEffect(() => {
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    const node = panel.current;
    if (node && !node.contains(document.activeElement)) {
      node.querySelector<HTMLElement>(FOCUSABLE)?.focus();
    }
    const overflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    return () => {
      document.body.style.overflow = overflow;
      opener?.focus();
    };
  }, []);

  function onKeyDown(event: React.KeyboardEvent) {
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
      return;
    }
    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault();
      first.focus();
    }
  }

  return (
    <div className="fixed inset-0 z-40 flex items-end justify-center md:items-center">
      <div aria-hidden="true" className="absolute inset-0 bg-c-scrim" onClick={() => onClose()} />
      <div
        ref={panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        onKeyDown={onKeyDown}
        className="relative flex max-h-[92dvh] w-full flex-col overflow-y-auto rounded-t-2xl bg-c-raised pb-[max(1.5rem,env(safe-area-inset-bottom))] shadow-panel md:w-[26rem] md:rounded-2xl md:pb-6"
      >
        <div
          aria-hidden="true"
          className="mx-auto mt-2 h-1 w-10 rounded-full bg-c-text-3 md:hidden"
        />
        <div className="flex items-start justify-between gap-4 px-6 pt-5 md:pt-6">
          <h2 id={titleId} className="font-display text-xl font-semibold text-c-ink">
            {title}
          </h2>
          <button
            type="button"
            onClick={() => onClose()}
            className="-mr-2 rounded-md px-2 py-1 text-sm text-c-text-2 hover:text-c-ink focus-visible:outline-2 focus-visible:outline-c-ink"
          >
            {closeLabel}
          </button>
        </div>
        <div className="flex flex-col gap-4 px-6 pt-3">{children}</div>
      </div>
    </div>
  );
}
