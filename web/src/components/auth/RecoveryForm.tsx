"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { mapAuthError } from "./auth-errors";
import { PasswordField, TextField } from "./AuthField";
import { sendCode } from "./code-delivery";
import { EmailCodeForm } from "./EmailCodeForm";
import { SecondFactorStep } from "./SecondFactorStep";
import { errorTextClass, limeButtonClass, linkButtonClass } from "./styles";
import { useAuthText } from "./use-auth-text";

type Step = "email" | "code" | "second-factor" | "password";

interface RecoveryFormProps {
  email: string;
  onDone: () => void;
  onBack: () => void;
}

/**
 * Password recovery by e-mailed code. An account with a confirmed second factor must pass it before the new password
 * is accepted: the e-mail alone never resets an administrator's password.
 */
export function RecoveryForm({ email: initialEmail, onDone, onBack }: RecoveryFormProps) {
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
    setStep("code");
  }

  async function afterCode() {
    const { data } = await createBrowserSupabase().auth.mfa.listFactors();
    setStep(
      data?.totp?.some((factor) => factor.status === "verified") ? "second-factor" : "password",
    );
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
        onBack={() => setStep("email")}
        onVerified={() => void afterCode()}
      />
    );
  }

  if (step === "second-factor") {
    return <SecondFactorStep onDone={() => setStep("password")} />;
  }

  if (step === "password") {
    return (
      <form
        onSubmit={(event) => void savePassword(event)}
        noValidate
        className="flex flex-col gap-4"
      >
        <PasswordField
          id="auth-recovery-password"
          label={t("field.newPassword")}
          autoComplete="new-password"
          hint={t("field.passwordRules")}
          value={password}
          onChange={setPassword}
          inputRef={passwordInput}
          showLabel={t("field.showPassword")}
          hideLabel={t("field.hidePassword")}
        />
        {formError ? (
          <p role="alert" className={errorTextClass}>
            {formError}
          </p>
        ) : null}
        <button type="submit" disabled={busy} className={limeButtonClass}>
          {t("action.savePassword")}
        </button>
      </form>
    );
  }

  return (
    <form onSubmit={(event) => void sendRecovery(event)} noValidate className="flex flex-col gap-4">
      <p className="text-sm text-c-text-2">{t("view.recoveryHint")}</p>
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
      {formError ? (
        <p role="alert" className={errorTextClass}>
          {formError}
        </p>
      ) : null}
      <button type="submit" disabled={busy} className={limeButtonClass}>
        {t("action.sendCode")}
      </button>
      <div className="flex justify-center">
        <button type="button" onClick={onBack} className={linkButtonClass}>
          {t("action.backToPassword")}
        </button>
      </div>
    </form>
  );
}
