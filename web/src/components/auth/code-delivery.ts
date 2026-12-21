import { createBrowserSupabase } from "@/lib/supabase/client";
import { isUnknownAccount, mapAuthError, type MappedAuthError } from "./auth-errors";

export type CodeType = "email" | "signup" | "recovery";

/**
 * Asks Supabase to e-mail a fresh 6-digit code. Returns null on success; an address without an account looks like a
 * success too, so the answer never says whether the account exists.
 */
export async function sendCode(type: CodeType, email: string): Promise<MappedAuthError | null> {
  const auth = createBrowserSupabase().auth;
  if (type === "email") {
    const { error } = await auth.signInWithOtp({ email, options: { shouldCreateUser: false } });
    if (error && !isUnknownAccount(error)) {
      return mapAuthError(error, "otp");
    }
    return null;
  }
  if (type === "signup") {
    const { error } = await auth.resend({ type: "signup", email });
    return error ? mapAuthError(error, "signUp") : null;
  }
  const { error } = await auth.resetPasswordForEmail(email);
  return error ? mapAuthError(error, "recovery") : null;
}

export async function confirmCode(
  type: CodeType,
  email: string,
  token: string,
): Promise<MappedAuthError | null> {
  const { error } = await createBrowserSupabase().auth.verifyOtp({ email, token, type });
  return error ? mapAuthError(error, "verify") : null;
}
