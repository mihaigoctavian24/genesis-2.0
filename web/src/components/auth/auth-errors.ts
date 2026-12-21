export type AuthContext = "signIn" | "signUp" | "otp" | "verify" | "recovery" | "mfa" | "password";

export type AuthErrorKey =
  | "invalidCredentials"
  | "domain"
  | "weakPassword"
  | "rateLimit"
  | "emailNotConfirmed"
  | "invalidCode"
  | "generic";

export interface MappedAuthError {
  key: AuthErrorKey;
  /** Seconds to wait, for `rateLimit`. */
  seconds?: number;
}

/** The part of a Supabase `AuthError` the mapping reads. */
export interface AuthErrorLike {
  code?: string | undefined;
  status?: number | undefined;
  message?: string | undefined;
}

const DEFAULT_WAIT_SECONDS = 60;

function waitSeconds(message: string | undefined): number {
  const match = /(\d+)\s*second/i.exec(message ?? "");
  return match?.[1] ? Number(match[1]) : DEFAULT_WAIT_SECONDS;
}

/**
 * Maps a Supabase `AuthError` to a message key. The raw `message` is never shown: a sign-up or code request
 * refused by the before-user-created hook arrives as a 400 with `error_code: "unknown"` and the hook's own text,
 * which becomes the neutral domain message. Nothing here says whether an account or an invitation exists.
 */
export function mapAuthError(error: AuthErrorLike, context: AuthContext): MappedAuthError {
  const { code, status } = error;
  if (code === "invalid_credentials") {
    return { key: "invalidCredentials" };
  }
  if (code === "weak_password") {
    return { key: "weakPassword" };
  }
  if (
    code === "over_email_send_rate_limit" ||
    code === "over_request_rate_limit" ||
    status === 429
  ) {
    return { key: "rateLimit", seconds: waitSeconds(error.message) };
  }
  if (code === "email_not_confirmed") {
    return { key: "emailNotConfirmed" };
  }
  if (code === "unknown" && status === 400 && ["signUp", "otp", "recovery"].includes(context)) {
    return { key: "domain" };
  }
  if (
    code === "otp_expired" ||
    code === "mfa_verification_failed" ||
    code === "mfa_challenge_expired" ||
    (context === "verify" && (status === 400 || status === 403 || status === 422)) ||
    (context === "mfa" && (status === 400 || status === 422))
  ) {
    return { key: "invalidCode" };
  }
  return { key: "generic" };
}

/**
 * The per-address sending interval of Auth. It is stored on the account, so it applies only to addresses that have
 * one: shown as an error, it would tell anyone which addresses exist. A request refused by it is answered like a sent
 * code (the code e-mailed earlier is still valid), and the visible countdown stops repeated requests. Limits per
 * client (`over_request_rate_limit`) say nothing about the address and keep their message.
 */
export function isPerAddressSendLimit(error: AuthErrorLike): boolean {
  return error.code === "over_email_send_rate_limit";
}

/** Codes that mean "no account for this address" on a sign-in code request; answered as if the code was sent. */
export function isUnknownAccount(error: AuthErrorLike): boolean {
  return (
    error.code === "otp_disabled" ||
    error.code === "signup_disabled" ||
    error.code === "user_not_found"
  );
}
