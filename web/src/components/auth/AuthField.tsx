"use client";

import { useState, type ReactNode, type Ref } from "react";
import { errorTextClass, inputClass } from "./styles";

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
    <div className="flex flex-col gap-1.5">
      <label htmlFor={id} className="text-sm font-medium text-c-ink">
        {label}
      </label>
      <div className="relative">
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
          className={`${inputClass} ${trailing ? "pr-20" : ""}`}
        />
        {trailing ? (
          <div className="absolute inset-y-0 right-2 flex items-center">{trailing}</div>
        ) : null}
      </div>
      {hint ? (
        <p id={`${id}-hint`} className="text-sm text-c-text-2">
          {hint}
        </p>
      ) : null}
      {error ? (
        <p id={`${id}-error`} role="alert" className={errorTextClass}>
          {error}
        </p>
      ) : null}
    </div>
  );
}

interface PasswordFieldProps extends Omit<TextFieldProps, "type" | "trailing"> {
  showLabel: string;
  hideLabel: string;
}

/** A password field with a show/hide toggle. */
export function PasswordField({ showLabel, hideLabel, ...props }: PasswordFieldProps) {
  const [shown, setShown] = useState(false);
  return (
    <TextField
      {...props}
      type={shown ? "text" : "password"}
      trailing={
        <button
          type="button"
          aria-pressed={shown}
          onClick={() => setShown((value) => !value)}
          className="rounded-md px-2 py-1 text-sm text-c-text-2 hover:text-c-ink focus-visible:outline-2 focus-visible:outline-c-ink"
        >
          {shown ? hideLabel : showLabel}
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
 * managers fill the whole code at once (no per-box transcription, WCAG 3.3.8).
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
    <div className="flex flex-col gap-1.5">
      <label htmlFor={id} className="text-sm font-medium text-c-ink">
        {label}
      </label>
      <div className="relative flex gap-2">
        {Array.from({ length }, (_, index) => (
          <div
            key={index}
            aria-hidden="true"
            className={`flex h-12 flex-1 items-center justify-center rounded-lg border bg-c-inset font-display text-xl text-c-ink ${
              focused && index === active ? "border-c-ink" : "border-c-line"
            } ${error ? "border-c-err" : ""}`}
          >
            {value[index] ?? ""}
          </div>
        ))}
        <input
          id={id}
          ref={inputRef}
          value={value}
          disabled={disabled}
          inputMode="numeric"
          autoComplete="one-time-code"
          pattern="[0-9]*"
          maxLength={length}
          aria-invalid={error ? true : undefined}
          aria-describedby={error ? `${id}-error` : undefined}
          onFocus={() => setFocused(true)}
          onBlur={() => setFocused(false)}
          onChange={(event) => onChange(event.target.value.replace(/\D/g, "").slice(0, length))}
          className="absolute inset-0 h-full w-full cursor-text opacity-0"
        />
      </div>
      {error ? (
        <p id={`${id}-error`} role="alert" className={errorTextClass}>
          {error}
        </p>
      ) : null}
    </div>
  );
}
