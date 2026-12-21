"use client";

import { useTranslations } from "next-intl";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { createBrowserSupabase } from "@/lib/supabase/client";
import { mapAuthError } from "./auth-errors";
import { CodeField } from "./AuthField";
import { limeButtonClass, linkButtonClass } from "./styles";
import { useAuthText } from "./use-auth-text";

/*
 * Second factor (TOTP) for accounts that need it. Design status: proposal, pending validation (D-28): the look is
 * composed from the sign-in window and has no dedicated Pencil frame yet.
 */

type Mode =
  | { kind: "loading" }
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
  const [code, setCode] = useState("");
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const input = useRef<HTMLInputElement>(null);
  const started = useRef(false);
  const onDoneRef = useRef(onDone);
  useEffect(() => {
    onDoneRef.current = onDone;
  });

  useEffect(() => {
    if (started.current) {
      return;
    }
    started.current = true;
    void (async () => {
      const mfa = createBrowserSupabase().auth.mfa;
      const level = await mfa.getAuthenticatorAssuranceLevel();
      if (level.data?.currentLevel === "aal2") {
        onDoneRef.current();
        return;
      }
      const factors = await mfa.listFactors();
      // A factor that was started and never confirmed is abandoned: remove it before starting again.
      const abandoned = (factors.data?.all ?? []).filter(
        (factor) => factor.factor_type === "totp" && factor.status === "unverified",
      );
      await Promise.all(abandoned.map((factor) => mfa.unenroll({ factorId: factor.id })));
      const verified = factors.data?.totp?.[0];
      if (verified) {
        setMode({ kind: "challenge", factorId: verified.id });
        return;
      }
      const enrolled = await mfa.enroll({ factorType: "totp", issuer: "GENESIS" });
      if (enrolled.error || !enrolled.data) {
        setError(errorText(mapAuthError(enrolled.error ?? {}, "mfa")));
        return;
      }
      setMode({
        kind: "enrol",
        factorId: enrolled.data.id,
        qr: enrolled.data.totp.qr_code,
        secret: enrolled.data.totp.secret,
      });
    })();
  }, [errorText]);

  useEffect(() => {
    if (mode.kind !== "loading") {
      input.current?.focus();
    }
  }, [mode.kind]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (mode.kind === "loading") {
      return;
    }
    if (code.length !== 6) {
      setError(t("error.codeRequired"));
      input.current?.focus();
      return;
    }
    setBusy(true);
    setError(undefined);
    const mfa = createBrowserSupabase().auth.mfa;
    const challenge = await mfa.challenge({ factorId: mode.factorId });
    const verified = challenge.data
      ? await mfa.verify({ factorId: mode.factorId, challengeId: challenge.data.id, code })
      : { error: challenge.error };
    setBusy(false);
    if (verified.error) {
      setError(errorText(mapAuthError(verified.error, "mfa")));
      setCode("");
      input.current?.focus();
      return;
    }
    onDone();
  }

  return (
    <form onSubmit={(event) => void submit(event)} noValidate className="flex flex-col gap-4">
      <p className="text-sm text-c-text-2">
        {mode.kind === "enrol" ? t("second.enrolHint") : t("second.challengeHint")}
      </p>
      {mode.kind === "enrol" ? (
        <div className="flex flex-col items-center gap-2">
          {/* The QR is an SVG data URI from Supabase, rendered as an image (never as markup). */}
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img
            src={mode.qr}
            alt={t("second.qrAlt")}
            width={176}
            height={176}
            className="rounded-lg bg-c-highlight p-2"
          />
          <p className="text-center text-sm text-c-text-2">{t("second.secret")}</p>
          <code className="break-all text-center font-mono text-sm text-c-ink">{mode.secret}</code>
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
      </button>
      {onCancel ? (
        <div className="flex justify-center">
          <button type="button" onClick={onCancel} className={linkButtonClass}>
            {cancelLabel ?? t("action.cancel")}
          </button>
        </div>
      ) : null}
    </form>
  );
}
