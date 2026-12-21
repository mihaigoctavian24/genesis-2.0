"use client";

import { useState, type ReactNode, type Ref } from "react";
import { AlertIcon, ArrowRightIcon, EyeIcon, EyeOffIcon } from "./icons";
import {
  fieldBoxClass,
  fieldContourClass,
  fieldContourInvalidClass,
  fieldLabelClass,
  hintClass,
  inputClass,
} from "./styles";

/** The error message of the T1 frames: `err-soft` box, radius 12, alert icon, Inter 12 / 500. */
export function ErrorBanner({ id, children }: { id?: string; children: ReactNode }) {
  return (
    <p
      id={id}
      role="alert"
      className="enter-drop flex w-full items-start gap-2 rounded-12 bg-c-err-soft px-3 py-2.5 font-ui text-12 font-medium text-c-ink"
    >
      <AlertIcon className="mt-px size-3.5 shrink-0 text-c-err" />
      <span className="flex-1">{children}</span>
    </p>
  );
}

/**
 * The dark circle with the lime arrow at the end of a lime button. While the button's request is pending the arrow
 * gives way to a small spinner in the same circle, so the button keeps its size and its label.
 */
export function LimeArrow({ busy = false }: { busy?: boolean }) {
  return (
    <span
      aria-hidden="true"
      data-lime-arrow=""
      className="relative flex size-7.5 shrink-0 items-center justify-center rounded-full bg-c-on-lime text-c-lime"
    >
      <ArrowRightIcon
        className={`size-3.75 transition-opacity duration-(--motion-exit) ${busy ? "opacity-0" : ""}`}
      />
      {busy ? (
        <span className="absolute inset-2 rounded-full border-[1.5px] border-current border-t-transparent spin" />
      ) : null}
    </span>
  );
}

/** The "sau" separator between the two ways of signing in. */
export function OrDivider({ label }: { label: string }) {
  return (
    <div className="flex w-full items-center gap-2.5" aria-hidden="true">
      <span className="h-px flex-1 bg-c-line" />
      <span className="font-ui text-11 text-c-text-3">{label}</span>
      <span className="h-px flex-1 bg-c-line" />
    </div>
  );
}

interface TextFieldProps {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  type?: "text" | "email" | "password";
  autoComplete?: string;
  placeholder?: string;
  error?: string | undefined;
  hint?: string;
  inputRef?: Ref<HTMLInputElement>;
  disabled?: boolean;
  trailing?: ReactNode;
}

/**
 * A labelled field. Its error shows as the error message right under the box (frame „adresă din afara
 * universității”), its hint as text under the box.
 */
export function TextField({
  id,
  label,
  value,
  onChange,
  type = "text",
  autoComplete,
  placeholder,
  error,
  hint,
  inputRef,
  disabled,
  trailing,
}: TextFieldProps) {
  const describedBy = [error ? `${id}-error` : null, hint ? `${id}-hint` : null]
    .filter(Boolean)
    .join(" ");
  return (
    <>
      <div data-field="" className="flex w-full flex-col gap-1.5">
        <label htmlFor={id} className={fieldLabelClass}>
          {label}
        </label>
        <div className={`${fieldBoxClass} ${error ? fieldContourInvalidClass : fieldContourClass}`}>
          <input
            id={id}
            ref={inputRef}
            type={type}
            value={value}
            disabled={disabled}
            autoComplete={autoComplete}
            placeholder={placeholder}
            aria-invalid={error ? true : undefined}
            aria-describedby={describedBy || undefined}
            onChange={(event) => onChange(event.target.value)}
            className={inputClass}
          />
          {trailing}
        </div>
        {hint ? (
          <p id={`${id}-hint`} className={hintClass}>
            {hint}
          </p>
        ) : null}
      </div>
      {error ? <ErrorBanner id={`${id}-error`}>{error}</ErrorBanner> : null}
    </>
  );
}

interface PasswordFieldProps extends Omit<TextFieldProps, "type" | "trailing"> {
  showLabel: string;
}

/**
 * A password field with the eye toggle of the frames. The toggle keeps one label and reports its state with
 * `aria-pressed`, so a screen reader hears "Arată parola, apăsat" rather than a label that contradicts the state.
 */
export function PasswordField({ showLabel, ...props }: PasswordFieldProps) {
  const [shown, setShown] = useState(false);
  return (
    <TextField
      {...props}
      type={shown ? "text" : "password"}
      trailing={
        <button
          type="button"
          aria-label={showLabel}
          aria-pressed={shown}
          aria-controls={props.id}
          onClick={() => setShown((value) => !value)}
          className="-mr-2 flex size-8 shrink-0 items-center justify-center rounded-full text-c-text-2 transition-colors duration-(--motion-enter) hover:text-c-ink focus-visible:outline-2 focus-visible:outline-c-ink"
        >
          {shown ? <EyeOffIcon className="size-4" /> : <EyeIcon className="size-4" />}
        </button>
      }
    />
  );
}

interface CodeFieldProps {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  error?: string | undefined;
  inputRef?: Ref<HTMLInputElement>;
  disabled?: boolean;
  length?: number;
}

/**
 * Six digit boxes backed by one real input, so pasting and the one-time-code autofill of phones and password
 * managers fill the whole code at once (no per-box transcription, WCAG 3.3.8). The input has no `maxLength`: a
 * pasted "123 456" or "123-456" keeps all six digits, because the separators are dropped before the cut.
 */
export function CodeField({
  id,
  label,
  value,
  onChange,
  error,
  inputRef,
  disabled,
  length = 6,
}: CodeFieldProps) {
  const [focused, setFocused] = useState(false);
  const active = Math.min(value.length, length - 1);
  return (
    <>
      <div data-field="" className="flex w-full flex-col gap-1.5">
        <label htmlFor={id} className={fieldLabelClass}>
          {label}
        </label>
        <div className="relative flex w-full gap-2">
          {Array.from({ length }, (_, index) => {
            const current = focused && index === active;
            return (
              <div
                key={index}
                aria-hidden="true"
                className={`flex h-12 flex-1 items-center justify-center rounded-12 bg-c-surface font-mono text-18 font-semibold text-c-ink ${
                  error ? "contour-err" : current ? "contour-ink" : "contour"
                }`}
              >
                {value[index] !== undefined ? (
                  <span key={value[index]} className="enter-digit">
                    {value[index]}
                  </span>
                ) : current && value.length < length ? (
                  <span className="caret-blink h-4.5 w-[1.5px] bg-c-ink" />
                ) : (
                  ""
                )}
              </div>
            );
          })}
          <input
            id={id}
            ref={inputRef}
            value={value}
            disabled={disabled}
            inputMode="numeric"
            autoComplete="one-time-code"
            pattern="[0-9]*"
            aria-invalid={error ? true : undefined}
            aria-describedby={error ? `${id}-error` : undefined}
            onFocus={() => setFocused(true)}
            onBlur={() => setFocused(false)}
            onChange={(event) => onChange(event.target.value.replace(/\D/g, "").slice(0, length))}
            className="absolute inset-0 h-full w-full cursor-text text-[16px] opacity-0"
          />
        </div>
      </div>
      {error ? <ErrorBanner id={`${id}-error`}>{error}</ErrorBanner> : null}
    </>
  );
}
