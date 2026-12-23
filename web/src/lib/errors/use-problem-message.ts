"use client";

import { useTranslations } from "next-intl";
import { ApiError } from "@/lib/api/client";
import { problemMessage, type ProblemMessage, type Translator } from "./catalogue";

/**
 * The localized text for an API failure, from the catalogue (`messages/<locale>/Errors.json`). Anything that is not
 * an `ApiError` (a network failure) is answered like an unknown code, so the screen always has a sentence.
 */
export function useProblemMessage(): (error: unknown) => ProblemMessage {
  const t = useTranslations() as unknown as Translator;
  return (error) =>
    problemMessage(
      error instanceof ApiError
        ? { ...error.problem, status: error.status }
        : { code: "client.unexpected", traceId: "" },
      t,
    );
}
