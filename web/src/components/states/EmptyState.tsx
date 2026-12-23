import { useTranslations } from "next-intl";
import { StateIcon } from "./icons";

/*
 * Pencil: H3A8A1, SC 4a-4d; the block rAT4d of gUySE (4a): vertical, gap 10, centred; a 48 px disc (c-inset, c-line
 * outline, 22 px icon in c-ink), the title in Inter 15 / 500 c-ink, the description in Inter 12 c-text-2, and the action
 * (32 px, 16 px radius, c-line outline, 12 / 500). The four variants differ by their text only.
 */
export type EmptyVariant = "attention" | "bookings" | "audit" | "resources";

export function EmptyState({
  variant,
  values,
  onAction,
}: {
  variant: EmptyVariant;
  /** The numbers and names the sentence of the variant uses: `count`, `range`, `criteria`. */
  values?: Record<string, string | number>;
  onAction?: () => void;
}) {
  const t = useTranslations(`States.empty.${variant}`);
  return (
    <div
      role="status"
      data-motion="enter"
      className="enter-rise flex w-full flex-col items-center gap-2.5 py-6"
    >
      <span className="flex size-12 items-center justify-center rounded-full bg-c-inset text-c-ink outline outline-1 -outline-offset-[0.5px] outline-c-line">
        <StateIcon name="inbox" className="size-[22px]" />
      </span>
      <p className="font-ui text-15 font-medium text-c-ink">{t("title")}</p>
      <p className="max-w-md text-center font-ui text-12 text-c-text-2">
        {t("description", values)}
      </p>
      {onAction === undefined ? null : (
        <button
          type="button"
          onClick={onAction}
          data-motion="lift press"
          className="shell-lift h-8 rounded-2xl px-3 font-ui text-12 font-medium text-c-ink outline outline-1 -outline-offset-[0.5px] outline-c-line"
        >
          {t("action")}
        </button>
      )}
    </div>
  );
}
