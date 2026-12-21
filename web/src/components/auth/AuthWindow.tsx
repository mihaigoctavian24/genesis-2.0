"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { useLoginParams } from "@/lib/auth/login-params";
import { institutionQuery, meQuery } from "@/lib/query/resources";
import { AuthDialog } from "./AuthDialog";
import type { View } from "./AuthViews";
import { limeButtonClass } from "./styles";

const loadViews = () => import("./AuthViews");
const AuthViews = lazy(loadViews);

interface AuthWindowProps {
  locale: string;
}

/**
 * The sign-in screen (T1): the scene with a single "Sign in" button, which opens the sign-in window over a dimmed
 * veil (a bottom sheet on a phone). The window switches between sign-in, e-mail code, student sign-up, password
 * recovery and the second-factor step.
 */
export function AuthWindow({ locale }: AuthWindowProps) {
  const { next: nextPath, step, invitation } = useLoginParams();
  const t = useTranslations("Auth");
  const router = useRouter();
  const queryClient = useQueryClient();
  const opener = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const [view, setView] = useState<View>("signIn");
  const [email, setEmail] = useState("");
  const { data: institution } = useQuery(institutionQuery({ enabled: invitation }));

  // Focus goes back to the button that opened the window once it closes.
  const wasOpen = useRef(open);
  useEffect(() => {
    if (wasOpen.current && !open) {
      opener.current?.focus();
    }
    wasOpen.current = open;
  }, [open]);

  // The route stays mounted while the user visits other pages, so a new `step` arrives as a prop change.
  const [seenStep, setSeenStep] = useState(step);
  if (seenStep !== step) {
    setSeenStep(step);
    if (step === "mfa") {
      setOpen(true);
      setView("secondFactor");
    }
  }

  function finish() {
    // The account the cache holds belongs to the previous session or assurance level.
    queryClient.removeQueries({ queryKey: meQuery().queryKey });
    setOpen(false);
    setView("signIn");
    setEmail("");
    router.replace(nextPath ?? `/${locale}`);
    router.refresh();
  }

  function show(target: View, address?: string) {
    if (address !== undefined) {
      setEmail(address);
    }
    setView(target);
  }

  const titles: Record<View, string> = {
    signIn: t("dialog.title"),
    code: t("dialog.title"),
    signUp: t("view.signUpTitle"),
    recovery: t("view.recoveryTitle"),
    secondFactor: t("second.title"),
  };

  return (
    <>
      <main
        inert={open}
        className="flex min-h-dvh flex-col bg-c-canvas px-6 pt-16 text-c-ink md:justify-center md:px-20 md:pt-0"
      >
        <div className="flex flex-1 flex-col md:max-w-xl md:flex-none">
          {invitation && institution?.logoUrl ? (
            // eslint-disable-next-line @next/next/no-img-element
            <img src={institution.logoUrl} alt="" className="mb-6 h-12 w-auto self-start" />
          ) : null}
          <h1 className="font-display text-5xl font-semibold tracking-tight md:text-6xl">
            {t("scene.title")}
          </h1>
          <p className="mt-4 max-w-md text-lg text-c-text-2">
            {invitation && institution
              ? t("scene.invited", { institution: institution.name })
              : t("scene.lead")}
          </p>
          <div className="mt-auto pb-[max(1.5rem,env(safe-area-inset-bottom))] md:mt-8 md:pb-0">
            <button
              ref={opener}
              type="button"
              onClick={() => setOpen(true)}
              onPointerEnter={() => void loadViews()}
              onFocus={() => void loadViews()}
              className={`${limeButtonClass} md:w-auto md:px-8`}
            >
              {t("scene.open")}
            </button>
          </div>
        </div>
      </main>
      {open ? (
        <AuthDialog
          title={titles[view]}
          closeLabel={t("dialog.close")}
          onClose={() => {
            setOpen(false);
            setView("signIn");
          }}
        >
          <Suspense fallback={null}>
            <AuthViews view={view} email={email} onShow={show} onSignedIn={finish} />
          </Suspense>
        </AuthDialog>
      ) : null}
    </>
  );
}
