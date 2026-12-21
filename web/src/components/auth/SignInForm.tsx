"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { mapAuthError } from "./auth-errors";
import { PasswordField, TextField } from "./AuthField";
import { sendCode } from "./code-delivery";
import { errorTextClass, limeButtonClass, linkButtonClass, secondaryButtonClass } from "./styles";
import { useAuthText } from "./use-auth-text";

interface SignInFormProps {
  email: string;
  onSignedIn: () => void;
  onCode: (email: string) => void;
  onForgot: (email: string) => void;
  onSignUp: (email: string) => void;
}

export function SignInForm({
  email: initialEmail,
  onSignedIn,
  onCode,
  onForgot,
  onSignUp,
}: SignInFormProps) {
  const t = useTranslations("Auth");
  const { placeholder, errorText, addressError } = useAuthText();
  const [email, setEmail] = useState(initialEmail);
  const [password, setPassword] = useState("");
  const [emailError, setEmailError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const emailInput = useRef<HTMLInputElement>(null);
  const passwordInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    emailInput.current?.focus();
  }, []);

  /** Checks the address in the browser first: an outside address never reaches Supabase. */
  function checkAddress(): string | undefined {
    const problem = addressError(email);
    setEmailError(problem);
    if (problem) {
      emailInput.current?.focus();
    }
    return problem;
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    setFormError(undefined);
    if (checkAddress()) {
      return;
    }
    if (password === "") {
      setFormError(t("error.passwordRequired"));
      passwordInput.current?.focus();
      return;
    }
    setBusy(true);
    const { error } = await createBrowserSupabase().auth.signInWithPassword({
      email: email.trim(),
      password,
    });
    setBusy(false);
    if (error) {
      setFormError(errorText(mapAuthError(error, "signIn")));
      setPassword("");
      passwordInput.current?.focus();
      return;
    }
    onSignedIn();
  }

  async function requestCode() {
    setFormError(undefined);
    if (checkAddress()) {
      return;
    }
    setBusy(true);
    const failure = await sendCode("email", email.trim());
    setBusy(false);
    if (failure) {
      setFormError(errorText(failure));
      return;
    }
    onCode(email.trim());
  }

  return (
    <form onSubmit={(event) => void submit(event)} noValidate className="flex flex-col gap-4">
      <p className="text-sm text-c-text-2">{t("dialog.hint")}</p>
      <TextField
        id="auth-email"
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
      <PasswordField
        id="auth-password"
        label={t("field.password")}
        autoComplete="current-password"
        value={password}
        onChange={setPassword}
        inputRef={passwordInput}
        showLabel={t("field.showPassword")}
        hideLabel={t("field.hidePassword")}
      />
      <div className="-mt-2 flex justify-end">
        <button type="button" onClick={() => onForgot(email)} className={linkButtonClass}>
          {t("action.forgot")}
        </button>
      </div>
      {formError ? (
        <p role="alert" className={errorTextClass}>
          {formError}
        </p>
      ) : null}
      <button type="submit" disabled={busy} className={limeButtonClass}>
        {t("action.signIn")}
      </button>
      <div className="flex items-center gap-3 text-sm text-c-text-3" aria-hidden="true">
        <span className="h-px flex-1 bg-c-line" />
        <span>{t("action.or")}</span>
        <span className="h-px flex-1 bg-c-line" />
      </div>
      <button
        type="button"
        disabled={busy}
        onClick={() => void requestCode()}
        className={secondaryButtonClass}
      >
        {t("action.emailCode")}
      </button>
      <div className="flex justify-center">
        <button type="button" onClick={() => onSignUp(email)} className={linkButtonClass}>
          {t("action.signUpLink")}
        </button>
      </div>
    </form>
  );
}
