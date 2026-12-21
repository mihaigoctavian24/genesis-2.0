"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { secondaryButtonClass } from "./styles";

interface IdentityMenuProps {
  displayName: string;
  roles: readonly string[];
}

/** The signed-in identity with the two ways out: this device only, or every device (`scope: 'global'`). */
export function IdentityMenu({ displayName, roles }: IdentityMenuProps) {
  const t = useTranslations("Auth");
  const locale = useLocale();
  const router = useRouter();
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);

  async function signOut(options: { scope: "local" | "global" }) {
    setBusy(true);
    await createBrowserSupabase().auth.signOut(options);
    queryClient.clear();
    router.replace(`/${locale}/login`);
    router.refresh();
  }

  return (
    <div className="flex flex-col gap-3">
      <p className="text-c-ink">
        <span className="font-medium">{t("identity.signedInAs", { name: displayName })}</span>
        {roles.length > 0 ? <span className="text-c-text-2"> · {roles.join(", ")}</span> : null}
      </p>
      <div className="flex flex-wrap gap-3">
        <button
          type="button"
          disabled={busy}
          onClick={() => void signOut({ scope: "local" })}
          className={`${secondaryButtonClass} sm:w-auto`}
        >
          {t("identity.signOut")}
        </button>
        <button
          type="button"
          disabled={busy}
          onClick={() => void signOut({ scope: "global" })}
          className={`${secondaryButtonClass} sm:w-auto`}
        >
          {t("identity.signOutEverywhere")}
        </button>
      </div>
    </div>
  );
}
