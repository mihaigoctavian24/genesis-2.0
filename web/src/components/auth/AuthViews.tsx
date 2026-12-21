"use client";

import { useTranslations } from "next-intl";
import type { ReactNode } from "react";
import { EmailCodeForm } from "./EmailCodeForm";
import { RecoveryForm } from "./RecoveryForm";
import { SecondFactorStep } from "./SecondFactorStep";
import { SignInForm } from "./SignInForm";
import { SignUpForm } from "./SignUpForm";

export type View = "signIn" | "code" | "signUp" | "recovery" | "secondFactor";

/** The window heading of a sub-step (the sign-up confirmation, the new password); undefined for the view's own. */
export type Heading = { title: string; icon?: ReactNode } | undefined;

interface AuthViewsProps {
  view: View;
  email: string;
  onShow: (view: View, email?: string) => void;
  onHeading: (heading: Heading) => void;
  onSignedIn: () => void;
}

/**
 * The forms of the sign-in window. They live in one module that the screen loads when the window opens (or on
 * intent), because they carry the Supabase client, which the scene itself does not need.
 */
export default function AuthViews({ view, email, onShow, onHeading, onSignedIn }: AuthViewsProps) {
  const t = useTranslations("Auth");
  switch (view) {
    case "signIn":
      return (
        <SignInForm
          email={email}
          onSignedIn={onSignedIn}
          onCode={(address) => onShow("code", address)}
          onForgot={(address) => onShow("recovery", address)}
          onSignUp={(address) => onShow("signUp", address)}
        />
      );
    case "code":
      return (
        <EmailCodeForm
          email={email}
          type="email"
          submitLabel={t("action.signIn")}
          backLabel={t("action.backToPassword")}
          onBack={() => onShow("signIn")}
          onVerified={onSignedIn}
        />
      );
    case "signUp":
      return (
        <SignUpForm
          email={email}
          onSignedIn={onSignedIn}
          onBack={() => onShow("signIn")}
          onHeading={onHeading}
        />
      );
    case "recovery":
      return (
        <RecoveryForm
          email={email}
          onDone={onSignedIn}
          onBack={() => onShow("signIn")}
          onHeading={onHeading}
        />
      );
    case "secondFactor":
      return <SecondFactorStep onDone={onSignedIn} />;
  }
}
