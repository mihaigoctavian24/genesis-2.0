// @vitest-environment jsdom
import { createElement } from "react";
import { act } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { requestVerification } from "@/lib/auth/mfa-bus";
import { mfa, resetSupabase } from "@/test/supabase-mock";
import { byButton, byLabel, render, settle, submit, typeInto } from "@/test/render";
import { MfaDialog } from "./MfaDialog";

vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

beforeEach(() => {
  resetSupabase();
  document.body.replaceChildren();
  mfa.getAuthenticatorAssuranceLevel.mockResolvedValue({
    data: { currentLevel: "aal1", nextLevel: "aal2" },
    error: null,
  });
  mfa.listFactors.mockResolvedValue({
    data: { all: [], totp: [{ id: "f9", status: "verified" }] },
    error: null,
  });
  mfa.challenge.mockResolvedValue({ data: { id: "c9" }, error: null });
});

async function ask(): Promise<{ result: Promise<boolean> }> {
  let result!: Promise<boolean>;
  act(() => {
    result = requestVerification();
  });
  // The dialog and the step inside it load on demand.
  await vi.waitFor(() => expect(document.querySelector("form")).not.toBeNull());
  await settle();
  return { result };
}

describe("MfaDialog", () => {
  it("renders nothing until a verification is requested", async () => {
    const { container, unmount } = await render(createElement(MfaDialog));
    expect(document.querySelector("[role=dialog]")).toBeNull();
    expect(container.textContent).toBe("");
    unmount();
  });

  it("opens on request; a valid code resolves true and closes the dialog", async () => {
    mfa.verify.mockResolvedValue({ data: {}, error: null });
    const { unmount } = await render(createElement(MfaDialog));
    const { result } = await ask();
    const dialog = document.querySelector<HTMLElement>("[role=dialog]");
    expect(dialog).not.toBeNull();
    await typeInto(byLabel(dialog!, "Codul din aplicația de autentificare"), "123456");
    await submit(dialog!.querySelector("form")!);
    await expect(result).resolves.toBe(true);
    expect(document.querySelector("[role=dialog]")).toBeNull();
    unmount();
  });

  it("resolves false when the user cancels", async () => {
    const { unmount } = await render(createElement(MfaDialog));
    const { result } = await ask();
    const dialog = document.querySelector<HTMLElement>("[role=dialog]")!;
    act(() => {
      byButton(dialog, "Renunță").click();
    });
    await settle();
    await expect(result).resolves.toBe(false);
    expect(document.querySelector("[role=dialog]")).toBeNull();
    unmount();
  });

  it("resolves false when the dialog unmounts mid-verification, and a new dialog serves later requests (WR-01)", async () => {
    const first = await render(createElement(MfaDialog));
    const { result } = await ask();
    first.unmount();
    await expect(result).resolves.toBe(false);

    mfa.verify.mockResolvedValue({ data: {}, error: null });
    const second = await render(createElement(MfaDialog));
    const { result: again } = await ask();
    const dialog = document.querySelector<HTMLElement>("[role=dialog]")!;
    await typeInto(byLabel(dialog, "Codul din aplicația de autentificare"), "123456");
    await submit(dialog.querySelector("form")!);
    await expect(again).resolves.toBe(true);
    second.unmount();
  });

  it("answers false when no dialog is mounted", async () => {
    await expect(requestVerification()).resolves.toBe(false);
  });
});
