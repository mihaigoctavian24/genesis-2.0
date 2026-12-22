"use client";

import { Dialog } from "radix-ui";
import type { ReactNode } from "react";

/*
 * Radix locks the page's scroll with a `<style>` element that it creates itself. The page's policy allows styles only
 * with the per-request nonce, and Radix reads that nonce from the global `__webpack_nonce__`, which nothing sets
 * here: take it from a script of the page (the browser keeps `.nonce` readable on the element) before any drawer renders.
 */
if (typeof document !== "undefined") {
  const nonce = document.querySelector<HTMLScriptElement>("script[nonce]")?.nonce;
  if (nonce) {
    (globalThis as { __webpack_nonce__?: string }).__webpack_nonce__ = nonce;
  }
}

/*
 * The one drawer primitive of the app (Radix Dialog: focus trap, Escape, scroll lock, `aria-modal`), loaded on
 * intent by its users. It owns no look beyond the veil; each drawer passes the layout of its frame. `motion` picks
 * the entrance: `sheet` slides in from the bottom edge, `pop` rises and scales (the drawers that open as cards).
 */
export function Sheet({
  open,
  onClose,
  title,
  className,
  motion = "sheet",
  veil = "bg-[#1C1C1E40] backdrop-blur-[3px]",
  children,
}: {
  open: boolean;
  onClose: () => void;
  /** The accessible name of the drawer (read by screen readers, not shown). */
  title: string;
  /** The position, size and surface of the drawer. */
  className: string;
  motion?: "sheet" | "pop";
  /** The look of the veil behind the drawer (a frame draws it differently per screen); `hidden` classes drop it. */
  veil?: string;
  children: ReactNode;
}) {
  return (
    <Dialog.Root
      open={open}
      onOpenChange={(next) => {
        if (!next) {
          onClose();
        }
      }}
    >
      <Dialog.Portal>
        <Dialog.Overlay
          data-motion="enter exit"
          className={`veil-motion fixed inset-0 z-40 ${veil}`}
        />
        <Dialog.Content
          aria-describedby={undefined}
          // The tab bar of a phone stays above the drawer; a tap on it is a choice of its own, not a dismissal.
          onInteractOutside={(event) => {
            if ((event.target as Element | null)?.closest('[data-shell-region="tabs"]')) {
              event.preventDefault();
            }
          }}
          data-motion={motion === "sheet" ? "sheet exit" : "enter exit"}
          className={`${motion === "sheet" ? "sheet-motion" : "pop-motion"} fixed z-50 outline-none ${className}`}
        >
          <Dialog.Title className="sr-only">{title}</Dialog.Title>
          {children}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

/** The close button's semantics for a drawer: Radix closes on it. */
export const SheetClose = Dialog.Close;
