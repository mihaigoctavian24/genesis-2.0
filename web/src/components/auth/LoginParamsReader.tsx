"use client";

import { useSearchParams } from "next/navigation";
import { useEffect } from "react";
import { setLoginParams } from "@/lib/auth/login-params";
import { safeNext } from "@/lib/auth/paths";

/** Hands the query string of the sign-in page to the screen; renders nothing. */
export function LoginParamsReader({ locale }: { locale: string }) {
  const query = useSearchParams();
  const next = safeNext(query.get("next") ?? undefined, locale);
  const step = query.get("step") === "mfa" ? "mfa" : undefined;
  const invitation = query.get("invitation") === "1";

  useEffect(() => {
    setLoginParams({ next, step, invitation });
  }, [next, step, invitation]);

  return null;
}
