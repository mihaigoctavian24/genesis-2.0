"use client";

import { Popover } from "radix-ui";
import type { ReactNode, RefObject } from "react";
import "./radix-nonce";

/*
 * The menu primitive of the app: a Radix Popover anchored to an element that already sits in the page (the
 * trigger belongs to the shell and renders at once; this code is loaded on the first intent). The native `popover`
 * attribute has no anchor positioning in every engine we support, and no focus return that we can steer, so Radix
 * does the placement, the Escape and outside-click dismissal, and the focus handling. Arrow keys move between the
 * items marked `data-menu-item`; the entrance and exit come from `data-state` (`pop-motion`).
 */

const ITEMS = "[data-menu-item]:not(:disabled)";

export function PopoverMenu({
  open,
  onClose,
  anchorRef,
  title,
  side = "bottom",
  align = "start",
  sideOffset = 0,
  alignOffset = 0,
  className,
  children,
}: {
  open: boolean;
  onClose: () => void;
  /** The element the menu opens from. */
  anchorRef: RefObject<HTMLElement | null>;
  /** The accessible name of the menu. */
  title: string;
  side?: "top" | "bottom" | "left" | "right";
  align?: "start" | "center" | "end";
  sideOffset?: number;
  alignOffset?: number;
  className?: string;
  children: ReactNode;
}) {
  return (
    <Popover.Root
      open={open}
      onOpenChange={(next) => {
        if (!next) {
          onClose();
        }
      }}
    >
      <Popover.Anchor virtualRef={anchorRef} />
      <Popover.Portal>
        <Popover.Content
          aria-label={title}
          side={side}
          align={align}
          sideOffset={sideOffset}
          alignOffset={alignOffset}
          avoidCollisions={false}
          data-motion="enter exit"
          onCloseAutoFocus={(event) => {
            // The anchor is a button of the page, not a Radix trigger: hand the focus back to it by hand.
            event.preventDefault();
            anchorRef.current?.focus();
          }}
          onKeyDown={(event) => {
            if (event.key !== "ArrowDown" && event.key !== "ArrowUp") {
              return;
            }
            const items = [...event.currentTarget.querySelectorAll<HTMLElement>(ITEMS)];
            const at = items.indexOf(document.activeElement as HTMLElement);
            const next = event.key === "ArrowDown" ? at + 1 : at - 1;
            items[(next + items.length) % items.length]?.focus();
            event.preventDefault();
          }}
          className={`pop-motion z-50 outline-none ${className ?? ""}`}
        >
          {children}
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  );
}
