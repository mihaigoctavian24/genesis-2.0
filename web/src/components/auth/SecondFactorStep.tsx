"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { mapAuthError } from "./auth-errors";
import { CodeField, ErrorBanner, LimeArrow } from "./AuthField";
import { formClass, hintClass, limeButtonClass, linkButtonClass } from "./styles";
import { useAuthText } from "./use-auth-text";

/*
 * Second factor (TOTP) for accounts that need it. Design status: proposal, pending validation (D-28): no Pencil
 * frame of its own, it is composed from the parts of the sign-in window.
 */

type Mode =
  | { kind: "loading" }
  | { kind: "failed" }
  | { kind: "enrol"; factorId: string; qr: string; secret: string }
  | { kind: "challenge"; factorId: string };

interface SecondFactorStepProps {
  onDone: () => void;
  onCancel?: () => void;
  cancelLabel?: string;
}

export function SecondFactorStep({ onDone, onCancel, cancelLabel }: SecondFactorStepProps) {
  const t = useTranslations("Auth");
  const { errorText } = useAuthText();
  const [mode, setMode] = useState<Mode>({ kind: "loading" });
  const [attempt, setAttempt] = useState(0);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const input = useRef<HTMLInputElement>(null);
  const started = useRef(-1);
  const onDoneRef = useRef(onDone);
  const errorTextRef = useRef(errorText);
  useEffect(() => {
    onDoneRef.current = onDone;
    errorTextRef.current = errorText;
  });

  // Reads the factors once per attempt (the ref keeps a double effect run from enrolling twice). Any failure stops
  // on an error with a retry; a failed factor list never leads to enrolling a new factor.
  useEffect(() => {
    if (started.current === attempt) {
      return;
    }
    started.current = attempt;
    const fail = (message?: string) => {
      setError(message ?? t("error.generic"));
      setMode({ kind: "failed" });
    };
    void (async () => {
      try {
        const mfa = createBrowserSupabase().auth.mfa;
        const level = await mfa.getAuthenticatorAssuranceLevel();
        if (level.error || !level.data) {
          fail();
          return;
        }
        if (level.data.currentLevel === "aal2") {
          onDoneRef.current();
          return;
        }
        const factors = await mfa.listFactors();
        if (factors.error || !factors.data) {
          fail();
          return;
        }
        // A factor that was started and never confirmed is abandoned: remove it before starting again.
        const abandoned = factors.data.all.filter(
          (factor) => factor.factor_type === "totp" && factor.status === "unverified",
        );
        await Promise.all(abandoned.map((factor) => mfa.unenroll({ factorId: factor.id })));
        const verified = factors.data.totp[0];
        if (verified) {
          setMode({ kind: "challenge", factorId: verified.id });
          return;
        }
        const enrolled = await mfa.enroll({ factorType: "totp", issuer: "GENESIS" });
        if (enrolled.error || !enrolled.data) {
          fail(errorTextRef.current(mapAuthError(enrolled.error ?? {}, "mfa")));
          return;
        }
        setMode({
          kind: "enrol",
          factorId: enrolled.data.id,
          qr: enrolled.data.totp.qr_code,
          secret: enrolled.data.totp.secret,
        });
      } catch {
        fail();
      }
    })();
  }, [attempt, t]);

  useEffect(() => {
    if (mode.kind === "enrol" || mode.kind === "challenge") {
      input.current?.focus();
    }
  }, [mode.kind]);

  function retry() {
    setError(undefined);
    setMode({ kind: "loading" });
    setAttempt((value) => value + 1);
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (mode.kind !== "enrol" && mode.kind !== "challenge") {
      return;
    }
    if (code.length !== 6) {
      setError(t("error.codeRequired"));
      input.current?.focus();
      return;
    }
    setBusy(true);
    setError(undefined);
    try {
      const mfa = createBrowserSupabase().auth.mfa;
      const challenge = await mfa.challenge({ factorId: mode.factorId });
      const verified = challenge.data
        ? await mfa.verify({ factorId: mode.factorId, challengeId: challenge.data.id, code })
        : { error: challenge.error };
      if (verified.error) {
        setError(errorText(mapAuthError(verified.error, "mfa")));
        setCode("");
        input.current?.focus();
        return;
      }
    } catch {
      setError(t("error.generic"));
      return;
    } finally {
      setBusy(false);
    }
    onDone();
  }

  const cancel = onCancel ? (
    <div className="flex w-full justify-center">
      <button type="button" onClick={onCancel} className={linkButtonClass}>
        {cancelLabel ?? t("action.cancel")}
      </button>
    </div>
  ) : null;

  if (mode.kind === "failed") {
    return (
      <div className={formClass}>
        <ErrorBanner>{error}</ErrorBanner>
        <button type="button" onClick={retry} className={limeButtonClass}>
          {t("action.retry")}
          <LimeArrow />
        </button>
        {cancel}
      </div>
    );
  }

  return (
    <form onSubmit={(event) => void submit(event)} noValidate className={formClass}>
      <p className={hintClass}>
        {mode.kind === "enrol" ? t("second.enrolHint") : t("second.challengeHint")}
      </p>
      {mode.kind === "enrol" ? (
        <div className="flex w-full flex-col items-center gap-2">
          {/* The QR is an SVG data URI from Supabase, rendered as an image (never as markup), on white in both
              themes so every authenticator app can read it. */}
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img
            src={mode.qr}
            alt={t("second.qrAlt")}
            width={176}
            height={176}
            className="contour rounded-12 bg-white p-2"
          />
          <p className={`${hintClass} text-center`}>{t("second.secret")}</p>
          <code className="rounded-12 bg-c-surface px-3 py-2 text-center font-mono text-13 break-all text-c-ink">
            {mode.secret}
          </code>
        </div>
      ) : null}
      <CodeField
        id="auth-second-factor"
        label={t("second.code")}
        value={code}
        onChange={setCode}
        error={error}
        inputRef={input}
        disabled={busy || mode.kind === "loading"}
      />
      <button type="submit" disabled={busy || mode.kind === "loading"} className={limeButtonClass}>
        {t("action.verify")}
        <LimeArrow busy={busy} />
      </button>
      {cancel}
    </form>
  );
}
