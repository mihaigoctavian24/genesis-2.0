"use client";

import { useTranslations } from "next-intl";
import type { ReactNode } from "react";
import { LimeArrow } from "./AuthField";
import { AlertIcon, UserXIcon, UsersIcon } from "./icons";
import { limeButtonClass } from "./styles";

export type AccountState = "notProvisioned" | "withoutGroup" | "inactive" | "loadError";

interface AccountStateNoticeProps {
  state: AccountState;
  onRetry?: () => void;
  /** An action under the text (for `notProvisioned`: sign in with another address). */
  action?: ReactNode;
}

/**
 * What an account sees when it is signed in but cannot work yet (ADR-0017 §4-§5, SRS-IAM-08): the card of the T1
 * frame „student fără grupă”. The other states have no frame of their own and reuse that card.
 */
export function AccountStateNotice({ state, onRetry, action }: AccountStateNoticeProps) {
  const t = useTranslations("Auth");
  const content = {
    withoutGroup: {
      icon: <UsersIcon className="size-5.5" />,
      title: t("state.withoutGroupTitle"),
      body: t("state.withoutGroupBody"),
    },
    notProvisioned: {
      icon: <UserXIcon className="size-5.5" />,
      title: t("state.notProvisioned"),
      body: undefined,
    },
    inactive: {
      icon: <UserXIcon className="size-5.5" />,
      title: t("state.inactive"),
      body: undefined,
    },
    loadError: {
      icon: <AlertIcon className="size-5.5" />,
      title: t("state.loadError"),
      body: undefined,
    },
  }[state];
  return (
    <section
      role={state === "loadError" ? "alert" : "status"}
      className="enter-pop flex w-full flex-col gap-6 rounded-24 bg-c-raised bg-[linear-gradient(0deg,var(--c-sheen-0)_45%,var(--c-sheen)_100%)] p-5 shadow-card md:w-120"
    >
      <div className="flex w-full flex-col items-center gap-2.5 py-1.5">
        <span
          aria-hidden="true"
          className="contour flex size-12 items-center justify-center rounded-full bg-c-inset text-c-text-2"
        >
          {content.icon}
        </span>
        <h2 className="w-full text-center font-ui text-15 font-medium text-c-ink">
          {content.title}
        </h2>
        {content.body ? (
          <p className="w-65 max-w-full text-center font-ui text-12 leading-17 text-c-text-2">
            {content.body}
          </p>
        ) : null}
      </div>
      {state === "loadError" && onRetry ? (
        <button type="button" onClick={onRetry} className={limeButtonClass}>
          {t("action.retry")}
          <LimeArrow />
        </button>
      ) : null}
      {action}
    </section>
  );
}
