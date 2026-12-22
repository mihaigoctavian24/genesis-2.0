"use client";

import { useQueryClient } from "@tanstack/react-query";
import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { registerVerifier } from "@/lib/auth/mfa-bus";
import { meQuery } from "@/lib/query/resources";

// Every signed-in page mounts this listener, so the window itself loads when the dialog first opens.
const MfaWindow = lazy(() =>
  import("./MfaWindow").then((module) => ({ default: module.MfaWindow })),
);

/*
 * Verification dialog (design status: proposal, pending validation, D-28). An action that needs the second factor
 * and gets `403 auth.mfa_required` opens it through the MFA bus; the API client retries the action once the code
 * is verified.
 */
export function MfaDialog() {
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
    <Suspense fallback={null}>
      <MfaWindow onDone={() => finish(true)} onCancel={() => finish(false)} />
    </Suspense>
  );
}
