"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { registerVerifier } from "@/lib/auth/mfa-bus";
import { meQuery } from "@/lib/query/resources";
import { AuthDialog } from "./AuthDialog";
import { ShieldCheckIcon } from "./icons";
import { hintClass } from "./styles";

// The step carries the Supabase client, so it loads when the dialog first opens.
const SecondFactorStep = lazy(() =>
  import("./SecondFactorStep").then((module) => ({ default: module.SecondFactorStep })),
);

/*
 * Verification dialog (design status: proposal, pending validation, D-28). An action that needs the second factor
 * and gets `403 auth.mfa_required` opens it through the MFA bus; the API client retries the action once the code
 * is verified.
 */
export function MfaDialog() {
  const t = useTranslations("Auth");
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const resolver = useRef<((verified: boolean) => void) | undefined>(undefined);

  useEffect(() => {
    const unregister = registerVerifier(
      () =>
        new Promise<boolean>((resolve) => {
          resolver.current = resolve;
          setOpen(true);
        }),
    );
    return () => {
      // A dialog that goes away mid-verification answers "not verified", so the waiting request ends.
      resolver.current?.(false);
      resolver.current = undefined;
      unregister();
    };
  }, []);

  function finish(verified: boolean) {
    if (verified) {
      // The session is now at the second assurance level: the cached account must be read again.
      void queryClient.invalidateQueries({ queryKey: meQuery().queryKey });
    }
    resolver.current?.(verified);
    resolver.current = undefined;
    setOpen(false);
  }

  if (!open) {
    return null;
  }
  return (
    <AuthDialog
      title={t("second.dialogTitle")}
      icon={<ShieldCheckIcon className="size-4" />}
      closeLabel={t("dialog.close")}
      dismissOnVeil={false}
      onClose={() => finish(false)}
    >
      <p className={hintClass}>{t("second.dialogHint")}</p>
      <Suspense fallback={null}>
        <SecondFactorStep onDone={() => finish(true)} onCancel={() => finish(false)} />
      </Suspense>
    </AuthDialog>
  );
}
