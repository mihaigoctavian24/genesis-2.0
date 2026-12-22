"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { CodeField, LimeArrow } from "./AuthField";
import { confirmCode, sendCode, type CodeType } from "./code-delivery";
import { formClass, limeButtonClass, linkButtonClass } from "./styles";
import { useAuthText } from "./use-auth-text";

/** Seconds before a new code can be requested; equals the server's per-address sending interval. */
export const RESEND_SECONDS = 60;

function clock(seconds: number): string {
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
}

interface EmailCodeFormProps {
  email: string;
  type: CodeType;
  submitLabel: string;
  backLabel: string;
  onBack: () => void;
  onVerified: () => void;
}

/**
 * Entry of the 6-digit code that was e-mailed (T1 frame „cod pe email”): sign-in by code, sign-up confirmation and
 * password recovery.
 */
export function EmailCodeForm({
  email,
  type,
  submitLabel,
  backLabel,
  onBack,
  onVerified,
}: EmailCodeFormProps) {
  const t = useTranslations("Auth");
  const { errorText } = useAuthText();
  const [code, setCode] = useState("");
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const [resent, setResent] = useState(false);
  const [remaining, setRemaining] = useState(RESEND_SECONDS);
  const input = useRef<HTMLInputElement>(null);
  // Guards against a double click that lands before the disabled state renders.
  const sending = useRef(false);

  useEffect(() => {
    input.current?.focus();
  }, []);

  useEffect(() => {
    if (remaining <= 0) {
      return;
    }
    const timer = setTimeout(() => setRemaining((value) => value - 1), 1000);
    return () => clearTimeout(timer);
  }, [remaining]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (busy) {
      return;
    }
    if (code.length !== 6) {
      setError(t("error.codeRequired"));
      input.current?.focus();
      return;
    }
    setBusy(true);
    setError(undefined);
    const failure = await confirmCode(type, email, code);
    setBusy(false);
    if (failure) {
      setError(errorText(failure));
      setCode("");
      input.current?.focus();
      return;
    }
    onVerified();
  }

  async function resend() {
    if (sending.current) {
      return;
    }
    sending.current = true;
    setError(undefined);
    setBusy(true);
    const failure = await sendCode(type, email);
    sending.current = false;
    setBusy(false);
    if (failure) {
      setError(errorText(failure));
      return;
    }
    setResent(true);
    setRemaining(RESEND_SECONDS);
    setCode("");
    input.current?.focus();
  }

  return (
    <form onSubmit={(event) => void submit(event)} noValidate className={formClass}>
      <p aria-live="polite" className="w-full font-ui text-12 leading-17 text-c-text-2">
        {resent ? t("view.codeResent", { email }) : t("view.codeSent", { email })}
      </p>
      <CodeField
        id="auth-code"
        label={t("field.code")}
        value={code}
        onChange={setCode}
        error={error}
        inputRef={input}
        disabled={busy}
      />
      <button type="submit" disabled={busy} className={limeButtonClass}>
        {submitLabel}
        <LimeArrow busy={busy} />
      </button>
      <div className="flex w-full items-center justify-between gap-3">
        <button
          type="button"
          disabled={remaining > 0 || busy}
          onClick={() => void resend()}
          className={linkButtonClass}
        >
          {remaining > 0 ? t("action.resendIn", { time: clock(remaining) }) : t("action.resend")}
        </button>
        <button type="button" onClick={onBack} className={linkButtonClass}>
          {backLabel}
        </button>
      </div>
    </form>
  );
}
