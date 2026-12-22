"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import Image from "next/image";
import { useRouter } from "next/navigation";
import { lazy, Suspense, useEffect, useRef, useState, type ReactNode } from "react";
import { flushSync } from "react-dom";
import { useLoginParams } from "@/lib/auth/login-params";
import { safeNext } from "@/lib/auth/paths";
import { institutionQuery } from "@/lib/query/resources";
import { originOf } from "@/lib/security/csp";
import { AuthDialog } from "./AuthDialog";
import { LimeArrow } from "./AuthField";
import type { Heading, View } from "./AuthViews";
import { Brand } from "./Brand";
import { KeyIcon, ShieldCheckIcon, UserPlusIcon } from "./icons";
import { canMorph, clearMorphed, morph, MORPH_NAME } from "./motion";

const loadViews = () => import("./AuthViews");
const AuthViews = lazy(loadViews);

/** The origins the CSP lets images come from; a logo served from anywhere else is not shown (WR-10). */
function isServedLogo(url: string): boolean {
  try {
    const { origin } = new URL(url, window.location.href);
    return [
      window.location.origin,
      originOf(process.env.NEXT_PUBLIC_API_BASE_URL),
      originOf(process.env.NEXT_PUBLIC_SUPABASE_URL),
    ].includes(origin);
  } catch {
    return false;
  }
}

interface AuthWindowProps {
  locale: string;
}

/**
 * The sign-in screen (T1, 1:1 with the Pencil frames „ecranul principal” and „fereastra deschisă”): the framed
 * scene with the cover illustration, the brand mark, the hero text and the single lime button, which opens the
 * sign-in window over the blurred veil (a sheet on a phone). The window switches between sign-in, e-mail code,
 * student sign-up, password recovery and the second-factor step.
 *
 * Motion (P11 · Mișcare): the brand, the heading, the lead and the button rise in, staggered by 60 ms, over a cover
 * that settles from a 2% zoom (the heading is the LCP element and never starts invisible). On a wide screen the
 * window grows out of the button through a view transition and shrinks back into it on close; elsewhere it enters
 * on its own (AuthDialog). Each step of the window fades in.
 */
export function AuthWindow({ locale }: AuthWindowProps) {
  const { next: nextPath, step, invitation } = useLoginParams();
  const t = useTranslations("Auth");
  const tMeta = useTranslations("Meta");
  const router = useRouter();
  const queryClient = useQueryClient();
  const opener = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const [view, setView] = useState<View>("signIn");
  const [heading, setHeading] = useState<Heading>();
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
      setHeading(undefined);
    }
  }

  function finish() {
    // Everything cached belongs to the previous session, its person or its assurance level.
    queryClient.clear();
    setOpen(false);
    setView("signIn");
    setHeading(undefined);
    setEmail("");
    router.replace(safeNext(nextPath, locale));
    router.refresh();
  }

  function show(target: View, address?: string) {
    if (address !== undefined) {
      setEmail(address);
    }
    setHeading(undefined);
    setView(target);
  }

  function openWindow() {
    const button = opener.current;
    if (!button || !canMorph()) {
      clearMorphed();
      setOpen(true);
      return;
    }
    // The button holds the shared name in the old picture and hands it to the window in the new one.
    button.style.viewTransitionName = MORPH_NAME;
    morph("open", () => {
      button.style.viewTransitionName = "";
      flushSync(() => setOpen(true));
    });
  }

  function reset() {
    setOpen(false);
    setView("signIn");
    setHeading(undefined);
  }

  function close() {
    const button = opener.current;
    if (!button || !canMorph()) {
      clearMorphed();
      reset();
      return;
    }
    morph(
      "close",
      () => {
        flushSync(reset);
        button.style.viewTransitionName = MORPH_NAME;
      },
      () => {
        button.style.viewTransitionName = "";
      },
    );
  }

  const titles: Record<View, string> = {
    signIn: t("dialog.title"),
    code: t("dialog.title"),
    signUp: t("view.signUpTitle"),
    recovery: t("view.recoveryTitle"),
    secondFactor: t("second.title"),
  };
  const icons: Partial<Record<View, ReactNode>> = {
    signUp: <UserPlusIcon className="size-4" />,
    recovery: <KeyIcon className="size-4" />,
    secondFactor: <ShieldCheckIcon className="size-4" />,
  };
  const logo = invitation && institution?.logoUrl ? institution.logoUrl : undefined;

  return (
    <>
      <div className="relative min-h-dvh bg-c-canvas md:h-dvh md:min-h-0 md:p-4">
        <main className="relative h-dvh overflow-hidden md:frame md:h-full">
          <div className="enter-settle absolute inset-x-0 bottom-0 h-[125%] md:inset-0 md:h-auto">
            <Image
              src="/images/login-cover.jpg"
              alt=""
              fill
              preload
              quality={72}
              sizes="(min-width: 768px) 100vw, 500vw"
              className="object-cover object-[87.6%_50%] md:object-center"
            />
          </div>
          <div aria-hidden="true" className="absolute inset-0 hidden cover-veil md:dark:block" />
          <div
            aria-hidden="true"
            className="absolute inset-0 hidden cover-veil-phone dark:block md:dark:hidden"
          />
          <div
            aria-hidden="true"
            className="absolute inset-x-0 bottom-0 h-[38.4%] bg-[linear-gradient(180deg,transparent,var(--c-canvas))] md:hidden"
          />
          <div className="absolute inset-x-0 bottom-0 flex flex-col px-4 pb-[calc(2.125rem+env(safe-area-inset-bottom))] md:inset-6 md:justify-center md:p-0 md:pl-14">
            <div className="flex flex-col gap-2 px-1 md:px-0">
              {logo && isServedLogo(logo) ? (
                // eslint-disable-next-line @next/next/no-img-element
                <img src={logo} alt="" className="enter-fade mb-2 h-12 w-auto self-start" />
              ) : null}
              <h1 className="enter-rise-soft font-display text-26 font-semibold tracking-[-0.4px] whitespace-nowrap text-c-ink md:text-44 md:font-medium md:tracking-[-1px]">
                {t.rich("scene.title", { br: () => <br /> })}
              </h1>
              <p className="enter-rise max-w-[min(100%,36rem)] [--motion-order:1] font-ui text-13 text-c-text-2 md:text-14">
                {invitation && institution
                  ? t("scene.invited", { institution: institution.name })
                  : t("scene.lead")}
              </p>
            </div>
            <button
              ref={opener}
              type="button"
              onClick={openWindow}
              onPointerEnter={() => void loadViews()}
              onFocus={() => void loadViews()}
              className="enter-rise lime-button rim mt-7 [--motion-order:2] w-full justify-between focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-c-ink md:mt-8 md:w-fit md:justify-start"
            >
              {t("scene.open")}
              <LimeArrow />
            </button>
          </div>
        </main>
        <header className="enter-fade absolute top-[calc(0.75rem+max(2.875rem,env(safe-area-inset-top)))] left-5 md:top-8 md:left-10 md:z-50">
          <Brand label={tMeta("title")} />
        </header>
      </div>
      {open ? (
        <AuthDialog
          title={heading?.title ?? titles[view]}
          icon={heading?.icon ?? icons[view]}
          closeLabel={t("dialog.close")}
          dismissOnVeil={view === "signIn" && heading === undefined}
          morph
          onClose={close}
        >
          <Suspense fallback={null}>
            <div key={view} className="enter-fade">
              <AuthViews
                view={view}
                email={email}
                onShow={show}
                onHeading={setHeading}
                onSignedIn={finish}
              />
            </div>
          </Suspense>
        </AuthDialog>
      ) : null}
    </>
  );
}
