"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { intendSignOut } from "@/lib/auth/sign-out-intent";
import { loadBrowserSupabase } from "@/lib/supabase/lazy";

/**
 * The two ways out: this device only, or every device (`scope: 'global'`). A sign-out that failed says so and keeps
 * the user here: with `global`, a failed call leaves every session valid, and the person who wanted a lost device
 * signed out must not believe it was. Shared by the identity menu and the "More" drawer of the phone shell.
 */
export function useSignOut() {
  const t = useTranslations("Auth");
  const locale = useLocale();
  const router = useRouter();
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();

  async function signOut(options: { scope: "local" | "global" }) {
    setBusy(true);
    setError(undefined);
    intendSignOut();
    try {
      const { error: failure } = await (await loadBrowserSupabase()).auth.signOut(options);
      if (failure) {
        intendSignOut(false);
        setError(t("error.signOutFailed"));
        return;
      }
      queryClient.clear();
      router.replace(`/${locale}/login`);
      router.refresh();
    } catch {
      intendSignOut(false);
      setError(t("error.signOutFailed"));
    } finally {
      setBusy(false);
    }
  }

  return { signOut, busy, error };
}
