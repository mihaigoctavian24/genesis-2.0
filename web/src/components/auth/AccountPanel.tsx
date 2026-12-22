"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useRef, type ReactNode } from "react";
import { ApiError, redirectToLogin } from "@/lib/api/client";
import { intendSignOut, isSignOutIntended } from "@/lib/auth/sign-out-intent";
import { institutionQuery, meQuery } from "@/lib/query/resources";
import { loadBrowserSupabase } from "@/lib/supabase/lazy";
import { AccountStateNotice } from "./AccountStateNotice";
import { IdentityMenu } from "./IdentityMenu";
import { pillButtonClass } from "./styles";

const NOT_PROVISIONED = "identity.not_provisioned";

function capitalise(text: string, locale: string): string {
  return text.charAt(0).toLocaleUpperCase(locale) + text.slice(1);
}

/**
 * The home screen of the signed-in person, from `GET /me` (T1 frame „student fără grupă”: the greeting, the role
 * line and the state card, which rises in gently). It only displays and navigates: every rule is enforced by the API, never by this screen.
 */
export function AccountPanel({ invitation = false }: { invitation?: boolean }) {
  const t = useTranslations("Auth");
  const tHome = useTranslations("Home");
  const locale = useLocale();
  const router = useRouter();
  const queryClient = useQueryClient();
  const me = useQuery(meQuery());
  const institution = useQuery(institutionQuery({ enabled: invitation }));
  const signedOut = useRef(false);
  const meId = useRef<string | undefined>(undefined);
  useEffect(() => {
    meId.current = me.data?.id;
  }, [me.data?.id]);

  const notProvisioned =
    me.error instanceof ApiError &&
    me.error.status === 403 &&
    me.error.problem.code === NOT_PROVISIONED;
  const needsSecondFactor = me.data?.mfa.required === true && me.data.mfa.aal === "aal1";

  // A sign-in, sign-out or account change in another tab (or by a refresh) must not leave this tab showing the
  // previous person: everything cached is per user.
  useEffect(() => {
    let unsubscribe: (() => void) | undefined;
    let cancelled = false;
    void loadBrowserSupabase().then((supabase) => {
      if (cancelled) {
        return;
      }
      const { data } = supabase.auth.onAuthStateChange((event, session) => {
        if (event === "SIGNED_OUT") {
          if (!isSignOutIntended()) {
            queryClient.clear();
            redirectToLogin();
          }
        } else if (event === "SIGNED_IN" && meId.current && session?.user.id !== meId.current) {
          void queryClient.resetQueries();
        } else if (event === "USER_UPDATED") {
          void queryClient.invalidateQueries({ queryKey: meQuery().queryKey });
        }
      });
      unsubscribe = () => data.subscription.unsubscribe();
    });
    return () => {
      cancelled = true;
      unsubscribe?.();
    };
  }, [queryClient]);

  useEffect(() => {
    if (notProvisioned && !signedOut.current) {
      signedOut.current = true;
      intendSignOut();
      void loadBrowserSupabase().then((supabase) => supabase.auth.signOut({ scope: "local" }));
    }
  }, [notProvisioned]);

  useEffect(() => {
    if (needsSecondFactor) {
      const home = invitation ? `/${locale}?invitation=1` : `/${locale}`;
      router.replace(`/${locale}/login?step=mfa&next=${encodeURIComponent(home)}`);
    }
  }, [needsSecondFactor, invitation, locale, router]);

  const roleNames = me.data
    ? [
        ...new Set(
          me.data.roles.map((grant) => {
            const key = `role.${grant.role}`;
            return t.has(key) ? t(key as "role.admin") : grant.role;
          }),
        ),
      ]
    : [];
  const roles = new Intl.ListFormat(locale, { style: "long", type: "conjunction" }).format(
    roleNames,
  );
  const firstName = me.data?.displayName.trim().split(/\s+/)[0];

  let body: ReactNode = null;
  if (notProvisioned) {
    body = (
      <AccountStateNotice
        state="notProvisioned"
        action={
          <Link
            href={`/${locale}/login`}
            onClick={() => queryClient.removeQueries({ queryKey: meQuery().queryKey })}
            className={`${pillButtonClass} w-full justify-center`}
          >
            {t("action.signInOther")}
          </Link>
        }
      />
    );
  } else if (me.isError) {
    body = <AccountStateNotice state="loadError" onRetry={() => void me.refetch()} />;
  } else if (me.data && !needsSecondFactor) {
    body = (
      <>
        {invitation && institution.data ? (
          <p className="enter-rise w-full text-center font-ui text-13 text-c-ink md:w-120">
            {t("identity.welcome", { institution: institution.data.name })}
            {roleNames.length > 0 ? ` ${t("identity.welcomeRoles", { roles })}` : ""}
          </p>
        ) : null}
        {me.data.status !== "active" ? <AccountStateNotice state="inactive" /> : null}
        {me.data.state === "student_without_group" ? (
          <AccountStateNotice state="withoutGroup" />
        ) : null}
      </>
    );
  }

  const loading = me.isPending || needsSecondFactor;
  const signedIn = Boolean(me.data) && !needsSecondFactor;

  return (
    <>
      <header className="flex items-center gap-3 px-5 pt-[calc(0.25rem+max(2.875rem,env(safe-area-inset-top)))] pb-3 md:p-0">
        <div className="flex flex-1 flex-col gap-0.5 md:gap-1">
          <h1 className="order-2 font-display text-26 font-semibold tracking-[-0.4px] text-c-ink md:order-1 md:text-34 md:font-medium md:tracking-[-0.5px]">
            {firstName ? tHome("greeting", { name: firstName }) : tHome("greetingNoName")}
          </h1>
          <p
            aria-live="polite"
            className="order-1 font-ui text-12 text-c-text-3 md:order-2 md:text-13"
          >
            {loading ? t("state.loading") : null}
            {me.data && !loading ? (
              <>
                {roleNames.length > 0 ? capitalise(roles, locale) : null}
                <span className="hidden md:inline">
                  {roleNames.length > 0 ? " · " : ""}
                  {me.data.email}
                </span>
              </>
            ) : null}
          </p>
        </div>
        {signedIn ? <IdentityMenu className="hidden md:flex" /> : null}
      </header>
      <div className="flex flex-1 flex-col items-center gap-3 px-4 pt-3 pb-6 md:justify-center md:p-0">
        {body}
        {signedIn ? <IdentityMenu className="w-full md:hidden" /> : null}
      </div>
    </>
  );
}
