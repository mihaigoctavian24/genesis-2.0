"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { isPerAddressSendLimit, mapAuthError } from "./auth-errors";
import { PasswordField, TextField } from "./AuthField";
import { EmailCodeForm } from "./EmailCodeForm";
import { errorTextClass, limeButtonClass, linkButtonClass } from "./styles";
import { useAuthText } from "./use-auth-text";

interface SignUpFormProps {
  email: string;
  onSignedIn: () => void;
  onBack: () => void;
}

/** Student self sign-up: address and password, then the confirmation code that was e-mailed. */
export function SignUpForm({ email: initialEmail, onSignedIn, onBack }: SignUpFormProps) {
  const t = useTranslations("Auth");
  const { placeholder, errorText, addressError } = useAuthText();
  const [email, setEmail] = useState(initialEmail);
  const [password, setPassword] = useState("");
  const [emailError, setEmailError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const emailInput = useRef<HTMLInputElement>(null);
  const passwordInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    emailInput.current?.focus();
  }, []);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setFormError(undefined);
    const problem = addressError(email);
    setEmailError(problem);
    if (problem) {
      emailInput.current?.focus();
      return;
    }
    if (password === "") {
      setFormError(t("error.passwordRequired"));
      passwordInput.current?.focus();
      return;
    }
    setBusy(true);
    // A refusal by the sign-up hook arrives as a 400 "unknown"; mapAuthError turns it into the domain message.
    const { error } = await createBrowserSupabase().auth.signUp({ email: email.trim(), password });
    setBusy(false);
    // A recent sign-up of this address is answered like a new one: the confirmation code sent then is still valid.
    if (error && !isPerAddressSendLimit(error)) {
      const mapped = mapAuthError(error, "signUp");
      if (mapped.key === "domain") {
        setEmailError(errorText(mapped));
        emailInput.current?.focus();
      } else {
        setFormError(errorText(mapped));
        passwordInput.current?.focus();
      }
      return;
    }
    setConfirming(true);
  }

  if (confirming) {
    return (
      <EmailCodeForm
        email={email.trim()}
        type="signup"
        submitLabel={t("action.confirm")}
        backLabel={t("action.back")}
        onBack={() => setConfirming(false)}
        onVerified={onSignedIn}
      />
    );
  }

  return (
    <form onSubmit={(event) => void submit(event)} noValidate className="flex flex-col gap-4">
      <p className="text-sm text-c-text-2">{t("view.signUpHint")}</p>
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
        id="auth-new-password"
        label={t("field.password")}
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
        {t("action.createAccount")}
      </button>
      <div className="flex justify-center">
        <button type="button" onClick={onBack} className={linkButtonClass}>
          {t("action.haveAccount")}
        </button>
      </div>
    </form>
  );
}
