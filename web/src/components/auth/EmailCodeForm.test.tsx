// @vitest-environment jsdom
import { createElement } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { auth, resetSupabase } from "@/test/supabase-mock";
import { byButton, byLabel, render, submit, typeInto } from "@/test/render";
import { EmailCodeForm } from "./EmailCodeForm";

vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

beforeEach(() => {
  resetSupabase();
  document.body.replaceChildren();
});

function form(type: "email" | "signup" | "recovery", onVerified = vi.fn()) {
  return createElement(EmailCodeForm, {
    email: "ana@stud.rau.ro",
    type,
    submitLabel: "Intră",
    backLabel: "Înapoi la parolă",
    onBack: vi.fn(),
    onVerified,
  });
}

describe("EmailCodeForm", () => {
  it("takes the code as a one-time numeric code and shows the disabled resend countdown", async () => {
    const { container } = await render(form("email"));
    const input = byLabel(container, "Cod de 6 cifre");
    expect(input.getAttribute("autocomplete")).toBe("one-time-code");
    expect(input.getAttribute("inputmode")).toBe("numeric");
    expect(container.textContent).toContain("Ți-am trimis un cod de 6 cifre la ana@stud.rau.ro.");
    const resend = byButton(container, /Retrimite codul \(în 1:00\)/);
    expect(resend.disabled).toBe(true);
  });

  it("verifies a sign-in code with type 'email'", async () => {
    auth.verifyOtp.mockResolvedValue({ data: {}, error: null });
    const onVerified = vi.fn();
    const { container } = await render(form("email", onVerified));
    await typeInto(byLabel(container, "Cod de 6 cifre"), "123456");
    await submit(container.querySelector("form")!);
    expect(auth.verifyOtp).toHaveBeenCalledWith({
      email: "ana@stud.rau.ro",
      token: "123456",
      type: "email",
    });
    expect(onVerified).toHaveBeenCalledTimes(1);
  });

  it("verifies a sign-up confirmation code with type 'signup'", async () => {
    auth.verifyOtp.mockResolvedValue({ data: {}, error: null });
    const { container } = await render(form("signup"));
    await typeInto(byLabel(container, "Cod de 6 cifre"), "654321");
    await submit(container.querySelector("form")!);
    expect(auth.verifyOtp).toHaveBeenCalledWith({
      email: "ana@stud.rau.ro",
      token: "654321",
      type: "signup",
    });
  });

  it("keeps digits only and asks for all six before calling Supabase", async () => {
    const { container } = await render(form("email"));
    const input = byLabel(container, "Cod de 6 cifre");
    await typeInto(input, "12a3-4");
    expect(input.value).toBe("1234");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain("Introdu cele 6 cifre ale codului.");
    expect(auth.verifyOtp).not.toHaveBeenCalled();
  });

  it("answers a wrong code with the invalid-code message and clears the field", async () => {
    auth.verifyOtp.mockResolvedValue({ data: {}, error: { code: "otp_expired", status: 403 } });
    const { container } = await render(form("email"));
    await typeInto(byLabel(container, "Cod de 6 cifre"), "000000");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain("Codul nu e corect sau a expirat.");
    expect(byLabel(container, "Cod de 6 cifre").value).toBe("");
  });
});
