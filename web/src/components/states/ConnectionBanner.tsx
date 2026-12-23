"use client";

import { useTranslations } from "next-intl";
import { StateIcon } from "./icons";
import { useConnectionState, type ConnectionState } from "./connection";

/*
 * Pencil: E1 "Reconectare" (iVHku, node f4qOo) and "Deconectat" (j1Pa2, node mwgEX), plus the offline explanation gX2EB of
 * N3 (wc0Xt): one line, gap 5, a 12 px icon in c-warn and the text in Inter 11 / 500 c-warn; the disconnected state adds
 * "Reîncearcă" in Inter 11 / 600 c-ink. It appears only when the connection is not fine.
 */
export function ConnectionBanner({
  forced,
  since,
  onRetry,
}: {
  forced?: ConnectionState;
  /** When the data on screen was last fresh ("10:12"). */
  since?: string;
  onRetry?: () => void;
}) {
  const t = useTranslations("States.connection");
  const state = useConnectionState(forced);
  if (state === "online") {
    return null;
  }
  const text =
    state === "reconnecting"
      ? t("reconnecting")
      : since === undefined
        ? t("offlineNoTime")
        : t("offline", { time: since });
  return (
    <div
      role="status"
      data-motion="sheet"
      className="enter-drop flex items-center gap-[5px] font-ui text-11 font-medium text-c-warn"
    >
      <StateIcon name="triangle-alert" className="size-3 flex-none" />
      <span>{text}</span>
      {state === "offline" && onRetry !== undefined ? (
        <button
          type="button"
          onClick={onRetry}
          data-motion="press"
          className="link-grow font-semibold text-c-ink"
        >
          {t("retry")}
        </button>
      ) : null}
    </div>
  );
}
