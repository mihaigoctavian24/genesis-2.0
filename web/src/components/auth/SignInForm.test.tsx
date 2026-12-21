// @vitest-environment jsdom
import { createElement } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { auth, resetSupabase } from "@/test/supabase-mock";
import { byButton, byLabel, render, settle, submit, typeInto } from "@/test/render";
import { SignInForm } from "./SignInForm";

vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

const handlers = () => ({
  onSignedIn: vi.fn(),
  onCode: vi.fn(),
  onForgot: vi.fn(),
  onSignUp: vi.fn(),
});

beforeEach(() => {
  resetSupabase();
  document.body.replaceChildren();
});

describe("SignInForm", () => {
  it("refuses an address outside the institution's domains without calling Supabase", async () => {
    const { container } = await render(createElement(SignInForm, { email: "", ...handlers() }));
    await typeInto(byLabel(container, "Email"), "cineva@gmail.com");
    await typeInto(byLabel(container, "Parolă"), "oricare");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain(
      "Folosește adresa ta de email a universității (@rau.ro sau @stud.rau.ro).",
    );
    expect(auth.signInWithPassword).not.toHaveBeenCalled();
  });

  it("signs in once with the trimmed address and reports success", async () => {
    auth.signInWithPassword.mockResolvedValue({ data: {}, error: null });
    const on = handlers();
    const { container } = await render(createElement(SignInForm, { email: "", ...on }));
    await typeInto(byLabel(container, "Email"), " ana@stud.rau.ro ");
    await typeInto(byLabel(container, "Parolă"), "Parola-12-caractere");
    await submit(container.querySelector("form")!);
    expect(auth.signInWithPassword).toHaveBeenCalledTimes(1);
    expect(auth.signInWithPassword).toHaveBeenCalledWith({
      email: "ana@stud.rau.ro",
      password: "Parola-12-caractere",
    });
    expect(on.onSignedIn).toHaveBeenCalledTimes(1);
  });

  it("answers wrong credentials with the neutral message, keeps the address, clears and focuses the password", async () => {
    auth.signInWithPassword.mockResolvedValue({
      data: {},
      error: { code: "invalid_credentials", status: 400, message: "Invalid login credentials" },
    });
    const { container } = await render(createElement(SignInForm, { email: "", ...handlers() }), {});
    document.body.append(container);
    await typeInto(byLabel(container, "Email"), "ana@stud.rau.ro");
    await typeInto(byLabel(container, "Parolă"), "gresita");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain("Emailul sau parola nu sunt corecte.");
    expect(byLabel(container, "Email").value).toBe("ana@stud.rau.ro");
    expect(byLabel(container, "Parolă").value).toBe("");
    expect(document.activeElement).toBe(byLabel(container, "Parolă"));
  });

  it("shows the English text in the English locale", async () => {
    auth.signInWithPassword.mockResolvedValue({
      data: {},
      error: { code: "invalid_credentials", status: 400 },
    });
    const { container } = await render(createElement(SignInForm, { email: "", ...handlers() }), {
      locale: "en",
    });
    await typeInto(byLabel(container, "Email"), "ana@stud.rau.ro");
    await typeInto(byLabel(container, "Password"), "wrong");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain("The email or password is not correct.");
  });

  it("requests an e-mail code without creating accounts and moves to the code step", async () => {
    auth.signInWithOtp.mockResolvedValue({ data: {}, error: null });
    const on = handlers();
    const { container } = await render(createElement(SignInForm, { email: "", ...on }));
    await typeInto(byLabel(container, "Email"), "ana@stud.rau.ro");
    byButton(container, "Primește un cod pe email").click();
    await settle();
    expect(auth.signInWithOtp).toHaveBeenCalledWith({
      email: "ana@stud.rau.ro",
      options: { shouldCreateUser: false },
    });
    expect(on.onCode).toHaveBeenCalledWith("ana@stud.rau.ro");
  });

  it("treats an address without an account like a sent code", async () => {
    auth.signInWithOtp.mockResolvedValue({
      data: {},
      error: { code: "otp_disabled", status: 422 },
    });
    const on = handlers();
    const { container } = await render(createElement(SignInForm, { email: "", ...on }));
    await typeInto(byLabel(container, "Email"), "nou@stud.rau.ro");
    byButton(container, "Primește un cod pe email").click();
    await settle();
    expect(on.onCode).toHaveBeenCalledWith("nou@stud.rau.ro");
  });
});
