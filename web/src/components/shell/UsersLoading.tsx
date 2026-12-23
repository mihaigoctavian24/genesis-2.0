"use client";

import { useTranslations } from "next-intl";
import { LoadingCard } from "./HomeLoading";
import { ScreenHeading } from "./ScreenHeading";

/**
 * The loading state of the administrator's users screen (B2 `RVVDb`, the main frame of `ODAzE`/`BNJeA`; phone
 * `V0JMd`): the title of the frame over a card that holds the place of the registry. Plan 06-17 builds the screen
 * in its place and keeps this as its `loading.tsx`.
 */
export function UsersLoading() {
  const t = useTranslations("Shell");
  return (
    <>
      <ScreenHeading title={t("loading.usersTitle")} />
      <div role="status" aria-label={t("loading.users")} className="contents">
        <LoadingCard className="mx-4 h-[420px] md:mx-0 md:min-h-0 md:flex-1" />
      </div>
    </>
  );
}
