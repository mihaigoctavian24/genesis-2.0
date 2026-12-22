"use client";

import { useTranslations } from "next-intl";
import { Sheet } from "@/components/ui/sheet";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { PanelBody } from "./ProjectPanel";

/** The project panel on a tablet (768–1279 px): a drawer beside the rail, opened from the header (KlvhI). */
export function PanelSheet({
  open,
  onClose,
  role,
  faculty,
}: {
  open: boolean;
  onClose: () => void;
  role: ActiveRoleName;
  faculty: string | null;
}) {
  const t = useTranslations("Shell");
  return (
    <Sheet
      open={open}
      onClose={onClose}
      title={t("nav.panel")}
      motion="pop"
      veil="bg-[#0B0B0C66]"
      className="top-4 bottom-4 left-[92px] flex w-[272px] flex-col rounded-[28px] bg-c-surface px-4 py-[18px] shadow-[12px_0_40px_#00000040] outline outline-1 -outline-offset-[0.5px] outline-c-highlight"
    >
      <PanelBody role={role} faculty={faculty} onNavigate={onClose} onCollapse={onClose} />
    </Sheet>
  );
}
