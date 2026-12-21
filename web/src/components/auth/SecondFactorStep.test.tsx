// @vitest-environment jsdom
import { createElement } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { mfa, resetSupabase } from "@/test/supabase-mock";
import { byButton, byLabel, render, settle, submit, typeInto } from "@/test/render";
import { SecondFactorStep } from "./SecondFactorStep";

vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

beforeEach(() => {
  resetSupabase();
  document.body.replaceChildren();
});

const level = (currentLevel: string, nextLevel: string) =>
  mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({
    data: { currentLevel, nextLevel },
    error: null,
  });

describe("SecondFactorStep", () => {
  it("enrols: shows the QR image from Supabase, removes abandoned factors first, and verifies the first code", async () => {
    level("aal1", "aal1");
    mfa.listFactors.mockResolvedValue({
      data: { all: [{ id: "old", factor_type: "totp", status: "unverified" }], totp: [] },
      error: null,
    });
    mfa.unenroll.mockResolvedValue({ data: {}, error: null });
    mfa.enroll.mockResolvedValue({
      data: {
        id: "f1",
        totp: { qr_code: "data:image/svg+xml;utf-8,<svg/>", secret: "ABCDEF234567" },
      },
      error: null,
    });
    mfa.challenge.mockResolvedValue({ data: { id: "c1" }, error: null });
    mfa.verify.mockResolvedValue({ data: {}, error: null });
    const onDone = vi.fn();
    const { container } = await render(createElement(SecondFactorStep, { onDone }));
    await settle();

    const image = container.querySelector("img");
    expect(image?.getAttribute("src")?.startsWith("data:image/svg+xml")).toBe(true);
    expect(container.textContent).toContain("ABCDEF234567");
    expect(mfa.unenroll).toHaveBeenCalledWith({ factorId: "old" });
    expect(mfa.enroll).toHaveBeenCalledWith({ factorType: "totp", issuer: "GENESIS" });
    expect(mfa.unenroll.mock.invocationCallOrder[0]).toBeLessThan(
      mfa.enroll.mock.invocationCallOrder[0] ?? 0,
    );

    const input = byLabel(container, "Codul din aplicația de autentificare");
    expect(input.getAttribute("autocomplete")).toBe("one-time-code");
    await typeInto(input, "123456");
    await submit(container.querySelector("form")!);
    expect(mfa.challenge).toHaveBeenCalledWith({ factorId: "f1" });
    expect(mfa.verify).toHaveBeenCalledWith({ factorId: "f1", challengeId: "c1", code: "123456" });
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("asks only for the code when a factor is already confirmed", async () => {
    level("aal1", "aal2");
    mfa.listFactors.mockResolvedValue({
      data: {
        all: [{ id: "f9", factor_type: "totp", status: "verified" }],
        totp: [{ id: "f9", status: "verified" }],
      },
      error: null,
    });
    mfa.challenge.mockResolvedValue({ data: { id: "c9" }, error: null });
    mfa.verify.mockResolvedValue({ data: {}, error: null });
    const onDone = vi.fn();
    const { container } = await render(createElement(SecondFactorStep, { onDone }));
    await settle();
    expect(container.querySelector("img")).toBeNull();
    expect(mfa.enroll).not.toHaveBeenCalled();
    await typeInto(byLabel(container, "Codul din aplicația de autentificare"), "654321");
    await submit(container.querySelector("form")!);
    expect(mfa.verify).toHaveBeenCalledWith({ factorId: "f9", challengeId: "c9", code: "654321" });
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("keeps the step open and clears the field after a wrong code", async () => {
    level("aal1", "aal2");
    mfa.listFactors.mockResolvedValue({
      data: { all: [], totp: [{ id: "f9", status: "verified" }] },
      error: null,
    });
    mfa.challenge.mockResolvedValue({ data: { id: "c9" }, error: null });
    mfa.verify.mockResolvedValue({
      data: null,
      error: { code: "mfa_verification_failed", status: 400 },
    });
    const onDone = vi.fn();
    const { container } = await render(createElement(SecondFactorStep, { onDone }));
    await settle();
    await typeInto(byLabel(container, "Codul din aplicația de autentificare"), "000000");
    await submit(container.querySelector("form")!);
    expect(onDone).not.toHaveBeenCalled();
    expect(container.textContent).toContain("Codul nu e corect sau a expirat.");
    expect(byLabel(container, "Codul din aplicația de autentificare").value).toBe("");
  });

  it("finishes at once when the session is already at the second level", async () => {
    level("aal2", "aal2");
    const onDone = vi.fn();
    await render(createElement(SecondFactorStep, { onDone }));
    await settle();
    expect(onDone).toHaveBeenCalledTimes(1);
    expect(mfa.enroll).not.toHaveBeenCalled();
  });

  it("never enrols a new factor when the factor list fails, and offers a retry (WR-11)", async () => {
    level("aal1", "aal2");
    mfa.listFactors
      .mockResolvedValue({
        data: { all: [], totp: [{ id: "f9", status: "verified" }] },
        error: null,
      })
      .mockResolvedValueOnce({ data: null, error: { status: 503, message: "down" } });
    const { container } = await render(createElement(SecondFactorStep, { onDone: vi.fn() }));
    await settle();

    expect(mfa.enroll).not.toHaveBeenCalled();
    expect(container.textContent).toContain("Ceva nu a mers. Încearcă din nou.");

    byButton(container, "Încearcă din nou").click();
    await settle();
    await settle();
    expect(mfa.enroll).not.toHaveBeenCalled();
    expect(byLabel(container, "Codul din aplicația de autentificare")).toBeTruthy();
  });

  it("stops on an error instead of loading forever when a call throws (WR-11)", async () => {
    mfa.getAuthenticatorAssuranceLevel.mockRejectedValue(new Error("chunk load failed"));
    const { container } = await render(createElement(SecondFactorStep, { onDone: vi.fn() }));
    await settle();
    expect(container.textContent).toContain("Ceva nu a mers. Încearcă din nou.");
    expect(byButton(container, "Încearcă din nou").disabled).toBe(false);
  });

  it("stops on an error when the assurance level cannot be read (WR-11)", async () => {
    mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({ data: null, error: { status: 500 } });
    const { container } = await render(createElement(SecondFactorStep, { onDone: vi.fn() }));
    await settle();
    expect(mfa.listFactors).not.toHaveBeenCalled();
    expect(byButton(container, "Încearcă din nou")).toBeTruthy();
  });
});
