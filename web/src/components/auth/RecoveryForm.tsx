"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { mapAuthError } from "./auth-errors";
import { ErrorBanner, LimeArrow, PasswordField, TextField } from "./AuthField";
import type { Heading } from "./AuthViews";
import { sendCode } from "./code-delivery";
import { EmailCodeForm } from "./EmailCodeForm";
import { KeyIcon, ShieldCheckIcon } from "./icons";
import { SecondFactorStep } from "./SecondFactorStep";
import { formClass, hintClass, limeButtonClass, linkButtonClass } from "./styles";
import { useAuthText } from "./use-auth-text";

type Step = "email" | "code" | "checking" | "second-factor" | "password";

interface RecoveryFormProps {
  email: string;
  onDone: () => void;
  onBack: () => void;
  onHeading?: (heading: Heading) => void;
}

/**
 * Password recovery by e-mailed code. An account with a confirmed second factor must pass it before the new password
 * is asked for. The check fails closed: when the assurance level cannot be read, the step stops with an error and a
 * retry, never on the password form. This step is guidance, not the control: refusing a password change from an aal1
 * session of an account with a verified factor is Auth's job (ruling B-SA-02 (2), covered on the server side).
 * No Pencil frame of its own: it is built from the parts of the sign-in window.
 */
export function RecoveryForm({
  email: initialEmail,
  onDone,
  onBack,
  onHeading,
}: RecoveryFormProps) {
  const t = useTranslations("Auth");
  const { placeholder, errorText, addressError } = useAuthText();
  const [step, setStep] = useState<Step>("email");
  const [email, setEmail] = useState(initialEmail);
  const [password, setPassword] = useState("");
  const [emailError, setEmailError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const emailInput = useRef<HTMLInputElement>(null);
  const passwordInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (step === "email") {
      emailInput.current?.focus();
    } else if (step === "password") {
      passwordInput.current?.focus();
    }
  }, [step]);

  function go(next: Step) {
    setStep(next);
    if (next === "second-factor") {
      onHeading?.({ title: t("second.title"), icon: <ShieldCheckIcon className="size-4" /> });
    } else if (next === "password") {
      onHeading?.({ title: t("view.newPasswordTitle"), icon: <KeyIcon className="size-4" /> });
    } else if (next === "email") {
      onHeading?.(undefined);
    }
  }

  async function sendRecovery(event: FormEvent) {
    event.preventDefault();
    setFormError(undefined);
    const problem = addressError(email);
    setEmailError(problem);
    if (problem) {
      emailInput.current?.focus();
      return;
    }
    setBusy(true);
    const failure = await sendCode("recovery", email.trim());
    setBusy(false);
    if (failure) {
      if (failure.key === "domain") {
        setEmailError(errorText(failure));
      } else {
        setFormError(errorText(failure));
      }
      return;
    }
    go("code");
  }

  /** After the e-mailed code: the second factor when the account has one, the new password otherwise. */
  async function afterCode() {
    setStep("checking");
    setFormError(undefined);
    setBusy(true);
    try {
      const { data, error } =
        await createBrowserSupabase().auth.mfa.getAuthenticatorAssuranceLevel();
      if (error || !data) {
        throw error ?? new Error("no assurance level");
      }
      go(data.nextLevel === "aal2" && data.currentLevel !== "aal2" ? "second-factor" : "password");
    } catch {
      setFormError(t("error.generic"));
    } finally {
      setBusy(false);
    }
  }

  async function savePassword(event: FormEvent) {
    event.preventDefault();
    setFormError(undefined);
    if (password === "") {
      setFormError(t("error.passwordRequired"));
      passwordInput.current?.focus();
      return;
    }
    setBusy(true);
    const { error } = await createBrowserSupabase().auth.updateUser({ password });
    setBusy(false);
    if (error) {
      setFormError(errorText(mapAuthError(error, "password")));
      passwordInput.current?.focus();
      return;
    }
    onDone();
  }

  if (step === "code") {
    return (
      <EmailCodeForm
        email={email.trim()}
        type="recovery"
        submitLabel={t("action.confirm")}
        backLabel={t("action.back")}
        onBack={() => go("email")}
        onVerified={() => void afterCode()}
      />
    );
  }

  if (step === "checking") {
    return (
      <div className={formClass}>
        <p className={hintClass} aria-live="polite">
          {busy ? t("state.checking") : t("view.recoveryHint")}
        </p>
        {formError ? <ErrorBanner>{formError}</ErrorBanner> : null}
        <button
          type="button"
          disabled={busy}
          onClick={() => void afterCode()}
          className={limeButtonClass}
        >
          {t("action.retry")}
          <LimeArrow busy={busy} />
        </button>
      </div>
    );
  }

  if (step === "second-factor") {
    return <SecondFactorStep onDone={() => go("password")} />;
  }

  if (step === "password") {
    return (
      <form onSubmit={(event) => void savePassword(event)} noValidate className={formClass}>
        {formError ? <ErrorBanner>{formError}</ErrorBanner> : null}
        <PasswordField
          id="auth-recovery-password"
          label={t("field.newPassword")}
          autoComplete="new-password"
          hint={t("field.passwordRules")}
          value={password}
          onChange={setPassword}
          inputRef={passwordInput}
          showLabel={t("field.showPassword")}
        />
        <button type="submit" disabled={busy} className={limeButtonClass}>
          {t("action.savePassword")}
          <LimeArrow busy={busy} />
        </button>
      </form>
    );
  }

  return (
    <form onSubmit={(event) => void sendRecovery(event)} noValidate className={formClass}>
      <p className={hintClass}>{t("view.recoveryHint")}</p>
      {formError ? <ErrorBanner>{formError}</ErrorBanner> : null}
      <TextField
        id="auth-recovery-email"
        label={t("field.email")}
        type="email"
        autoComplete="username"
        placeholder={placeholder}
        value={email}
        onChange={(value) => {
          setEmail(value);
          setEmailError(undefined);
        }}
        error={emailError}
        inputRef={emailInput}
      />
      <button type="submit" disabled={busy} className={limeButtonClass}>
        {t("action.sendCode")}
        <LimeArrow busy={busy} />
      </button>
      <div className="flex w-full justify-center">
        <button type="button" onClick={onBack} className={linkButtonClass}>
          {t("action.backToPassword")}
        </button>
      </div>
    </form>
  );
}
