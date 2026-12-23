// @vitest-environment jsdom
import { createElement } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { auth, mfa, resetSupabase } from "@/test/supabase-mock";
import { byButton, byLabel, render, settle, submit, typeInto } from "@/test/render";
import { RecoveryForm } from "./RecoveryForm";

vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

beforeEach(() => {
  resetSupabase();
  document.body.replaceChildren();
  auth.resetPasswordForEmail.mockResolvedValue({ data: {}, error: null });
  auth.verifyOtp.mockResolvedValue({ data: {}, error: null });
  auth.updateUser.mockResolvedValue({ data: {}, error: null });
});

async function reachCodeStep(container: HTMLElement) {
  await typeInto(byLabel(container, "Email"), "ana@stud.ura.example");
  await submit(container.querySelector("form")!);
  await typeInto(byLabel(container, "Codul din email"), "123456");
  await submit(container.querySelector("form")!);
}

describe("RecoveryForm", () => {
  it("sends a recovery code and verifies it with type 'recovery'", async () => {
    mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({
      data: { currentLevel: "aal1", nextLevel: "aal1" },
      error: null,
    });
    const { container } = await render(
      createElement(RecoveryForm, { email: "", onDone: vi.fn(), onBack: vi.fn() }),
    );
    await reachCodeStep(container);
    expect(auth.resetPasswordForEmail).toHaveBeenCalledWith("ana@stud.ura.example");
    expect(auth.verifyOtp).toHaveBeenCalledWith({
      email: "ana@stud.ura.example",
      token: "123456",
      type: "recovery",
    });
  });

  it("without a second factor, saves the new password straight after the code", async () => {
    mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({
      data: { currentLevel: "aal1", nextLevel: "aal1" },
      error: null,
    });
    const onDone = vi.fn();
    const { container } = await render(
      createElement(RecoveryForm, { email: "", onDone, onBack: vi.fn() }),
    );
    await reachCodeStep(container);
    await settle();
    await typeInto(byLabel(container, "Parolă nouă"), "Alta-parola-2028B");
    await submit(container.querySelector("form")!);
    expect(auth.updateUser).toHaveBeenCalledWith({ password: "Alta-parola-2028B" });
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("with a confirmed second factor, asks for the code first and does not change the password until it passes", async () => {
    mfa.listFactors.mockResolvedValue({
      data: {
        all: [{ id: "f9", factor_type: "totp", status: "verified" }],
        totp: [{ id: "f9", status: "verified" }],
      },
      error: null,
    });
    mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({
      data: { currentLevel: "aal1", nextLevel: "aal2" },
      error: null,
    });
    mfa.challenge.mockResolvedValue({ data: { id: "c9" }, error: null });
    mfa.verify.mockResolvedValue({ data: {}, error: null });
    const { container } = await render(
      createElement(RecoveryForm, { email: "", onDone: vi.fn(), onBack: vi.fn() }),
    );
    await reachCodeStep(container);
    await settle();

    expect(container.textContent).toContain("Introdu codul din aplicația de autentificare.");
    expect(container.querySelector("#auth-recovery-password")).toBeNull();
    expect(auth.updateUser).not.toHaveBeenCalled();

    await typeInto(byLabel(container, "Codul din aplicația de autentificare"), "654321");
    await submit(container.querySelector("form")!);
    expect(mfa.verify).toHaveBeenCalledTimes(1);
    expect(auth.updateUser).not.toHaveBeenCalled();

    await typeInto(byLabel(container, "Parolă nouă"), "Alta-parola-2028B");
    await submit(container.querySelector("form")!);
    expect(auth.updateUser).toHaveBeenCalledTimes(1);
    expect(mfa.verify.mock.invocationCallOrder[0]).toBeLessThan(
      auth.updateUser.mock.invocationCallOrder[0] ?? 0,
    );
  });

  it("does not move past the second factor when its code is wrong", async () => {
    mfa.listFactors.mockResolvedValue({
      data: { all: [], totp: [{ id: "f9", status: "verified" }] },
      error: null,
    });
    mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({
      data: { currentLevel: "aal1", nextLevel: "aal2" },
      error: null,
    });
    mfa.challenge.mockResolvedValue({ data: { id: "c9" }, error: null });
    mfa.verify.mockResolvedValue({
      data: null,
      error: { code: "mfa_verification_failed", status: 400 },
    });
    const { container } = await render(
      createElement(RecoveryForm, { email: "", onDone: vi.fn(), onBack: vi.fn() }),
    );
    await reachCodeStep(container);
    await settle();
    await typeInto(byLabel(container, "Codul din aplicația de autentificare"), "000000");
    await submit(container.querySelector("form")!);
    expect(auth.updateUser).not.toHaveBeenCalled();
    expect(byButton(container, "Verifică")).toBeTruthy();
  });

  it("answers the per-address sending interval like a sent code (WR-05)", async () => {
    auth.resetPasswordForEmail.mockResolvedValue({
      data: {},
      error: { code: "over_email_send_rate_limit", status: 429 },
    });
    const { container } = await render(
      createElement(RecoveryForm, { email: "", onDone: vi.fn(), onBack: vi.fn() }),
    );
    await typeInto(byLabel(container, "Email"), "ana@stud.ura.example");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain(
      "Ți-am trimis un cod de 6 cifre la ana@stud.ura.example.",
    );
  });

  it("fails closed when the assurance level cannot be read: no password form, an error and a retry (WR-03)", async () => {
    mfa.getAuthenticatorAssuranceLevel
      .mockResolvedValue({ data: { currentLevel: "aal1", nextLevel: "aal2" }, error: null })
      .mockResolvedValueOnce({ data: null, error: { status: 503, message: "down" } });
    mfa.listFactors.mockResolvedValue({
      data: { all: [], totp: [{ id: "f9", status: "verified" }] },
      error: null,
    });
    mfa.challenge.mockResolvedValue({ data: { id: "c9" }, error: null });
    const { container } = await render(
      createElement(RecoveryForm, { email: "", onDone: vi.fn(), onBack: vi.fn() }),
    );
    await reachCodeStep(container);
    await settle();

    expect(container.querySelector("#auth-recovery-password")).toBeNull();
    expect(container.textContent).toContain("Ceva nu a mers. Încearcă din nou.");

    byButton(container, "Încearcă din nou").click();
    await settle();
    await settle();
    expect(container.querySelector("#auth-recovery-password")).toBeNull();
    expect(container.textContent).toContain("Introdu codul din aplicația de autentificare.");
  });

  it("titles the window after the step (IN-04)", async () => {
    mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({
      data: { currentLevel: "aal1", nextLevel: "aal1" },
      error: null,
    });
    const onHeading = vi.fn();
    const { container } = await render(
      createElement(RecoveryForm, { email: "", onDone: vi.fn(), onBack: vi.fn(), onHeading }),
    );
    await reachCodeStep(container);
    await settle();
    expect(onHeading).toHaveBeenLastCalledWith(
      expect.objectContaining({ title: "Alege o parolă nouă" }),
    );
  });
});
