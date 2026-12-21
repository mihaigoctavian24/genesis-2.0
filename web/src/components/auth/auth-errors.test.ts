import { describe, expect, it } from "vitest";
import { isPerAddressSendLimit, isUnknownAccount, mapAuthError } from "./auth-errors";

describe("mapAuthError", () => {
  it("maps wrong credentials to the neutral message key", () => {
    expect(mapAuthError({ code: "invalid_credentials", status: 400 }, "signIn")).toEqual({
      key: "invalidCredentials",
    });
  });

  it("maps a hook refusal (400 unknown) on sign-up and code requests to the domain message, ignoring the raw text", () => {
    for (const context of ["signUp", "otp", "recovery"] as const) {
      expect(
        mapAuthError(
          { code: "unknown", status: 400, message: "Sign-ups from this domain are not allowed" },
          context,
        ),
      ).toEqual({ key: "domain" });
    }
  });

  it("does not read an unknown 400 as a domain problem elsewhere", () => {
    expect(mapAuthError({ code: "unknown", status: 400 }, "signIn")).toEqual({ key: "generic" });
  });

  it("maps weak passwords, e-mail rate limits and unconfirmed addresses", () => {
    expect(mapAuthError({ code: "weak_password", status: 422 }, "signUp")).toEqual({
      key: "weakPassword",
    });
    expect(
      mapAuthError(
        {
          code: "over_email_send_rate_limit",
          status: 429,
          message: "For security purposes, you can only request this after 37 seconds.",
        },
        "otp",
      ),
    ).toEqual({ key: "rateLimit", seconds: 37 });
    expect(mapAuthError({ code: "over_email_send_rate_limit", status: 429 }, "otp")).toEqual({
      key: "rateLimit",
      seconds: 60,
    });
    expect(mapAuthError({ code: "email_not_confirmed", status: 400 }, "signIn")).toEqual({
      key: "emailNotConfirmed",
    });
  });

  it("maps wrong or expired codes", () => {
    expect(mapAuthError({ code: "otp_expired", status: 403 }, "verify")).toEqual({
      key: "invalidCode",
    });
    expect(mapAuthError({ code: "mfa_verification_failed", status: 400 }, "mfa")).toEqual({
      key: "invalidCode",
    });
  });

  it("answers anything else with the generic message", () => {
    expect(mapAuthError({ status: 500, message: "boom" }, "signIn")).toEqual({ key: "generic" });
    expect(mapAuthError({}, "signUp")).toEqual({ key: "generic" });
  });
});

describe("isUnknownAccount", () => {
  it("recognises the codes that mean there is no account", () => {
    expect(isUnknownAccount({ code: "otp_disabled" })).toBe(true);
    expect(isUnknownAccount({ code: "signup_disabled" })).toBe(true);
    expect(isUnknownAccount({ code: "invalid_credentials" })).toBe(false);
  });
});

describe("isPerAddressSendLimit (WR-05)", () => {
  it("recognises only the per-address sending interval", () => {
    expect(isPerAddressSendLimit({ code: "over_email_send_rate_limit", status: 429 })).toBe(true);
    expect(isPerAddressSendLimit({ code: "over_request_rate_limit", status: 429 })).toBe(false);
    expect(isPerAddressSendLimit({ status: 429 })).toBe(false);
  });
});
