"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { useEffect, useRef } from "react";
import { ApiError } from "@/lib/api/client";
import { institutionQuery, meQuery } from "@/lib/query/resources";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { AccountStateNotice } from "./AccountStateNotice";
import { IdentityMenu } from "./IdentityMenu";

const NOT_PROVISIONED = "identity.not_provisioned";

/**
 * The account of the signed-in person, from `GET /me`. It only displays and navigates: every rule is enforced by
 * the API, never by this screen.
 */
export function AccountPanel({ invitation = false }: { invitation?: boolean }) {
  const t = useTranslations("Auth");
  const locale = useLocale();
  const router = useRouter();
  const me = useQuery(meQuery());
  const institution = useQuery(institutionQuery({ enabled: invitation }));
  const signedOut = useRef(false);

  const notProvisioned =
    me.error instanceof ApiError &&
    me.error.status === 403 &&
    me.error.problem.code === NOT_PROVISIONED;
  const needsSecondFactor = me.data?.mfa.required === true && me.data.mfa.aal === "aal1";

  useEffect(() => {
    if (notProvisioned && !signedOut.current) {
      signedOut.current = true;
      void createBrowserSupabase().auth.signOut({ scope: "local" });
    }
  }, [notProvisioned]);

  useEffect(() => {
    if (needsSecondFactor) {
      router.replace(`/${locale}/login?step=mfa&next=${encodeURIComponent(`/${locale}`)}`);
    }
  }, [needsSecondFactor, locale, router]);

  if (me.isPending) {
    return <p className="text-c-text-2">{t("state.loading")}</p>;
  }
  if (notProvisioned) {
    return <AccountStateNotice state="notProvisioned" />;
  }
  if (me.isError) {
    return <AccountStateNotice state="loadError" onRetry={() => void me.refetch()} />;
  }
  if (needsSecondFactor) {
    return <p className="text-c-text-2">{t("state.loading")}</p>;
  }

  const roles = [...new Set(me.data.roles.map((grant) => t(`role.${grant.role}` as "role.admin")))];
  return (
    <div className="flex flex-col gap-6">
      {invitation && institution.data ? (
        <p className="text-lg text-c-ink">
          {t("identity.welcome", { institution: institution.data.name })}
          {roles.length > 0 ? ` ${t("identity.welcomeRoles", { roles: roles.join(", ") })}` : ""}
        </p>
      ) : null}
      {me.data.status !== "active" ? <AccountStateNotice state="inactive" /> : null}
      {me.data.state === "student_without_group" ? (
        <AccountStateNotice state="withoutGroup" />
      ) : null}
      <IdentityMenu displayName={me.data.displayName} roles={roles} />
    </div>
  );
}
