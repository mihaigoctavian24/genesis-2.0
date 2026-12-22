"use client";

import type { ActiveRoleName } from "@/lib/roles/active-role";
import { MoreSheet, NotificationsPanel, PanelSheet } from "./lazy";
import { useShell } from "./ShellProvider";

/** Renders the drawers that were opened at least once; each one animates in and out through its own `open`. */
export function ShellOverlays({ role, faculty }: { role: ActiveRoleName; faculty: string | null }) {
  const { overlay, seen, closeOverlay } = useShell();
  return (
    <>
      {seen.has("notifications") ? (
        <NotificationsPanel open={overlay === "notifications"} onClose={closeOverlay} />
      ) : null}
      {seen.has("more") ? (
        <MoreSheet open={overlay === "more"} onClose={closeOverlay} role={role} faculty={faculty} />
      ) : null}
      {seen.has("panel") ? (
        <PanelSheet
          open={overlay === "panel"}
          onClose={closeOverlay}
          role={role}
          faculty={faculty}
        />
      ) : null}
    </>
  );
}
