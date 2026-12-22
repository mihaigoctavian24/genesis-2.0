"use client";

import { useTranslations } from "next-intl";
import { ErrorBanner } from "./AuthField";
import { pillButtonClass } from "./styles";
import { useSignOut } from "./use-sign-out";

/** The two ways out of the account, as two pill buttons (the logic is `useSignOut`). */
export function IdentityMenu({ className = "" }: { className?: string }) {
  const t = useTranslations("Auth");
  const { signOut, busy, error } = useSignOut();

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
