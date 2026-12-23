import type { GenesisProblem } from "@/lib/api/client";

/** The part of a next-intl translator (root scope, so `Errors.*` and `Common.*` both resolve) the catalogue uses. */
export interface Translator {
  (key: string, values?: Record<string, string | number>): string;
  has(key: string): boolean;
}

export interface ProblemMessage {
  /** What happened, naming the object when the problem carries it (`{room}`, `{interval}`...). */
  message: string;
  /** What to do next, or `null` when there is nothing to propose. */
  action: string | null;
  /** The fields the server refused, each with the same localized text (the server's English text is never shown). */
  fieldErrors: Record<string, string>;
  /** `auth.mfa_required` is answered by the second-factor dialog; the screen shows no message of its own. */
  handledByDialog: boolean;
}

/** `bookings.booking.slot_taken` → `bookings_booking_slot_taken`: dots are namespace separators in message keys. */
export function problemKey(code: string): string {
  return code.replaceAll(".", "_");
}

/** The named values a message may use; a missing one is replaced by its neutral wording from `Errors.fallback`. */
export const PROBLEM_PARAMS = ["row", "column", "value", "room", "period", "interval"] as const;

const MFA_REQUIRED = "auth.mfa_required";
const PRECONDITION_FAILED = "concurrency.precondition_failed";
const STALE_STATUS = 412;

/** The codes of `codes` that have no non-empty `message` and `action` in `errors` (the catalogue of one language). */
export function uncoveredCodes(
  codes: readonly string[],
  errors: Record<string, unknown>,
): string[] {
  return codes.filter((code) => {
    const entry = errors[problemKey(code)];
    if (typeof entry !== "object" || entry === null) {
      return true;
    }
    const { message, action } = entry as Record<string, unknown>;
    return [message, action].some((text) => typeof text !== "string" || text.trim() === "");
  });
}

function paramsOf(problem: GenesisProblem, t: Translator): Record<string, string> {
  const values: Record<string, string> = {
    traceId: problem.traceId || t("Errors.fallback.traceId"),
  };
  for (const name of PROBLEM_PARAMS) {
    values[name] = t(`Errors.fallback.${name}`);
  }
  for (const [name, value] of Object.entries(problem.params ?? {})) {
    values[name] = value;
  }
  return values;
}

/**
 * The text for a failed request: the catalogue entry of the problem's code (message with the named object, and the
 * proposed action), never the server's `title` or `detail`. A code the catalogue does not know gets the generic
 * message with the trace id, so the person can quote it.
 */
export function problemMessage(problem: GenesisProblem, t: Translator): ProblemMessage {
  const values = paramsOf(problem, t);
  const fieldErrors = Object.fromEntries(
    Object.keys(problem.errors ?? {}).map((path) => [path, t("Errors.field_invalid")]),
  );
  const handledByDialog = problem.code === MFA_REQUIRED;

  if (problem.status === STALE_STATUS || problem.code === PRECONDITION_FAILED) {
    return {
      message: t("Common.stale.body"),
      action: t("Common.stale.action"),
      fieldErrors,
      handledByDialog,
    };
  }

  const key = problemKey(problem.code);
  if (t.has(`Errors.${key}.message`)) {
    return {
      message: t(`Errors.${key}.message`, values),
      action: t.has(`Errors.${key}.action`) ? t(`Errors.${key}.action`, values) : null,
      fieldErrors,
      handledByDialog,
    };
  }
  return {
    message: t("Errors.unknown.message", values),
    action: t("Errors.unknown.action"),
    fieldErrors,
    handledByDialog,
  };
}
