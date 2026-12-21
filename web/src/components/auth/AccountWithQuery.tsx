"use client";

import { useSearchParams } from "next/navigation";
import { AccountPanel } from "./AccountPanel";

/** The account panel with the invitation flag from the query string (`?invitation=1`). */
export function AccountWithQuery() {
  return <AccountPanel invitation={useSearchParams().get("invitation") === "1"} />;
}
