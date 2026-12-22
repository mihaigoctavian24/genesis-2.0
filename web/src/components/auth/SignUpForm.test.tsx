// @vitest-environment jsdom
import { createElement } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { auth, resetSupabase } from "@/test/supabase-mock";
import { byLabel, render, submit, typeInto } from "@/test/render";
import { SignUpForm } from "./SignUpForm";

vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

beforeEach(() => {
  resetSupabase();
  document.body.replaceChildren();
});

const form = () => createElement(SignUpForm, { email: "", onSignedIn: vi.fn(), onBack: vi.fn() });

describe("SignUpForm", () => {
  it("checks the domain in the browser before calling Supabase", async () => {
    const { container } = await render(form());
    await typeInto(byLabel(container, "Email"), "cineva@gmail.com");
    await typeInto(byLabel(container, "Parolă"), "Parola-de-test-2027A");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain("(@ura.example sau @stud.ura.example)");
    expect(auth.signUp).not.toHaveBeenCalled();
  });

  it("maps a hook refusal (400 unknown) to the domain message and never shows the raw text", async () => {
    auth.signUp.mockResolvedValue({
      data: {},
      error: { code: "unknown", status: 400, message: "RAW hook refusal text" },
    });
    const { container } = await render(form());
    await typeInto(byLabel(container, "Email"), "ana@stud.ura.example");
    await typeInto(byLabel(container, "Parolă"), "Parola-de-test-2027A");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain(
      "Folosește adresa ta de email a universității (@ura.example sau @stud.ura.example).",
    );
    expect(container.textContent).not.toContain("RAW hook refusal text");
  });

  it("moves to the confirmation code after a successful sign-up", async () => {
    auth.signUp.mockResolvedValue({ data: {}, error: null });
    const { container } = await render(form());
    await typeInto(byLabel(container, "Email"), "ana@stud.ura.example");
    await typeInto(byLabel(container, "Parolă"), "Parola-de-test-2027A");
    await submit(container.querySelector("form")!);
    expect(auth.signUp).toHaveBeenCalledWith({
      email: "ana@stud.ura.example",
      password: "Parola-de-test-2027A",
    });
    expect(container.textContent).toContain(
      "Ți-am trimis un cod de 6 cifre la ana@stud.ura.example.",
    );
  });

  it("answers a recent sign-up of the same address like a new one (WR-05)", async () => {
    auth.signUp.mockResolvedValue({
      data: {},
      error: { code: "over_email_send_rate_limit", status: 429 },
    });
    const { container } = await render(form());
    await typeInto(byLabel(container, "Email"), "ana@stud.ura.example");
    await typeInto(byLabel(container, "Parolă"), "Parola-de-test-2027A");
    await submit(container.querySelector("form")!);
    expect(container.textContent).toContain(
      "Ți-am trimis un cod de 6 cifre la ana@stud.ura.example.",
    );
  });
});
