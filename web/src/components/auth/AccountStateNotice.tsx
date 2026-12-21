"use client";

import { useTranslations } from "next-intl";

export type AccountState = "notProvisioned" | "withoutGroup" | "inactive" | "loadError";

interface AccountStateNoticeProps {
  state: AccountState;
  onRetry?: () => void;
}

/** What an account sees when it is signed in but cannot work yet (ADR-0017 §4-§5, SRS-IAM-08). */
export function AccountStateNotice({ state, onRetry }: AccountStateNoticeProps) {
  const t = useTranslations("Auth");
  if (state === "withoutGroup") {
    return (
      <section
        aria-label={t("state.withoutGroup")}
        className="flex max-w-md flex-col gap-2 rounded-2xl border border-c-line bg-c-raised p-6 shadow-panel"
      >
        <h2 className="font-display text-xl font-semibold text-c-ink">
          {t("state.withoutGroupTitle")}
        </h2>
        <p className="text-c-text-2">{t("state.withoutGroupBody")}</p>
      </section>
    );
  }
  const text = {
    notProvisioned: t("state.notProvisioned"),
    inactive: t("state.inactive"),
    loadError: t("state.loadError"),
  }[state];
  return (
    <section
      role={state === "loadError" ? "alert" : "status"}
      className="flex max-w-md flex-col gap-3 rounded-2xl border border-c-line bg-c-raised p-6 shadow-panel"
    >
      <p className="text-c-ink">{text}</p>
      {state === "loadError" && onRetry ? (
        <button
          type="button"
          onClick={onRetry}
          className="w-fit rounded-lg border border-c-line bg-c-raised px-4 py-2 font-medium text-c-ink hover:bg-c-inset"
        >
          {t("action.back")}
        </button>
      ) : null}
    </section>
  );
}
