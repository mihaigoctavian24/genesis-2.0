"use client";

import { useTranslations } from "next-intl";
import { lazy, Suspense } from "react";
import { AuthDialog } from "./AuthDialog";
import { ShieldCheckIcon } from "./icons";
import { hintClass } from "./styles";

// The step carries the Supabase client, so it loads when the dialog first opens.
const SecondFactorStep = lazy(() =>
  import("./SecondFactorStep").then((module) => ({ default: module.SecondFactorStep })),
);

/** The verification window: the dialog frame with the second-factor step inside. */
export function MfaWindow({ onDone, onCancel }: { onDone: () => void; onCancel: () => void }) {
  const t = useTranslations("Auth");
  return (
    <AuthDialog
      title={t("second.dialogTitle")}
      icon={<ShieldCheckIcon className="size-4" />}
      closeLabel={t("dialog.close")}
      dismissOnVeil={false}
      onClose={onCancel}
    >
      <p className={hintClass}>{t("second.dialogHint")}</p>
      <Suspense fallback={null}>
        <SecondFactorStep onDone={onDone} onCancel={onCancel} />
      </Suspense>
    </AuthDialog>
  );
}
