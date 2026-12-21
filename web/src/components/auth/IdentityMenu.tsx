"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { intendSignOut } from "@/lib/auth/sign-out-intent";
import { loadBrowserSupabase } from "@/lib/supabase/lazy";
import { ErrorBanner } from "./AuthField";
import { pillButtonClass } from "./styles";

/**
 * The two ways out: this device only, or every device (`scope: 'global'`). A sign-out that failed says so and keeps
 * the user here: with `global`, a failed call leaves every session valid, and the person who wanted a lost device
 * signed out must not believe it was.
 */
export function IdentityMenu({ className = "" }: { className?: string }) {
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

  return (
    <nav aria-label={t("identity.menu")} className={`flex flex-col gap-2 ${className}`}>
      <div className="flex flex-wrap gap-2 md:justify-end">
        <button
          type="button"
          disabled={busy}
          onClick={() => void signOut({ scope: "local" })}
          className={pillButtonClass}
        >
          {t("identity.signOut")}
        </button>
        <button
          type="button"
          disabled={busy}
          onClick={() => void signOut({ scope: "global" })}
          className={pillButtonClass}
        >
          {t("identity.signOutEverywhere")}
        </button>
      </div>
      {error ? <ErrorBanner>{error}</ErrorBanner> : null}
    </nav>
  );
}
