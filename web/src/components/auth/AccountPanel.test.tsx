// @vitest-environment jsdom
import { QueryClient } from "@tanstack/react-query";
import { createElement } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError, type MeDto } from "@/lib/api/client";
import { auth, resetSupabase } from "@/test/supabase-mock";
import { byButton, click, render, settle } from "@/test/render";
import { AccountPanel } from "./AccountPanel";
import { AccountStateNotice } from "./AccountStateNotice";

const router = { replace: vi.fn(), refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() };
vi.mock("next/navigation", () => ({ useRouter: () => router }));
vi.mock("@/lib/supabase/client", async () => {
  const { supabase } = await import("@/test/supabase-mock");
  return { createBrowserSupabase: () => supabase };
});

const me = (overrides: Partial<MeDto> = {}): MeDto => ({
  id: "2f6c0a0e-0000-4000-8000-000000000001",
  email: "ioana.popescu@stud.ura.example",
  displayName: "Ioana Popescu",
  language: "ro",
  status: "active",
  roles: [{ role: "student", facultyId: null } as unknown as MeDto["roles"][number]],
  teacherId: null,
  studentGroups: [],
  state: "student_without_group",
  mfa: { required: false, aal: "aal1" },
  privacyNotice: { currentVersion: "2027-01-v1", seenVersion: null },
  ...overrides,
});

beforeEach(() => {
  resetSupabase();
  document.body.replaceChildren();
  for (const fn of Object.values(router)) {
    fn.mockReset();
  }
});

describe("AccountPanel", () => {
  it("greets by first name, lists the roles and shows the card of a student without a group (frame 15/16)", async () => {
    const { container } = await render(createElement(AccountPanel), { seed: [[["me"], me()]] });
    expect(container.querySelector("h1")?.textContent).toBe("Bună ziua, Ioana");
    expect(container.textContent).toContain("Student · ioana.popescu@stud.ura.example");
    expect(container.textContent).toContain("Contul tău nu e încă legat de o grupă.");
  });

  it("joins roles with the locale's list format and shows an unknown role by its code (IN-06)", async () => {
    const grants = [
      { role: "teacher", facultyId: null },
      { role: "faculty_secretariat", facultyId: "f" },
      { role: "future_role", facultyId: null },
    ] as unknown as MeDto["roles"];
    const { container } = await render(createElement(AccountPanel), {
      seed: [[["me"], me({ roles: grants, state: "active" })]],
    });
    expect(container.textContent).toContain("Profesor, secretariat de facultate și future_role");
    expect(container.textContent).not.toContain("Auth.role");
  });

  it("keeps the invitation when it sends an aal1 administrator to the second factor (IN-10)", async () => {
    await render(createElement(AccountPanel, { invitation: true }), {
      seed: [[["me"], me({ mfa: { required: true, aal: "aal1" }, state: "active" })]],
    });
    expect(router.replace).toHaveBeenCalledWith(
      `/ro/login?step=mfa&next=${encodeURIComponent("/ro?invitation=1")}`,
    );
  });

  it("follows a sign-out from another tab back to sign-in (IN-03)", async () => {
    const assign = vi.fn();
    vi.stubGlobal("location", { ...window.location, pathname: "/ro", search: "", assign });
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    await render(createElement(AccountPanel), { seed: [[["me"], me()]], client });
    const listener = (auth.onAuthStateChange.mock.calls as unknown as unknown[][])[0]?.[0] as (
      event: string,
      session: unknown,
    ) => void;

    listener("SIGNED_OUT", null);

    expect(client.getQueryData(["me"])).toBeUndefined();
    expect(assign).toHaveBeenCalledWith("/ro/login?next=%2Fro");
    vi.unstubAllGlobals();
  });

  it("resets the cache when another person signs in in another tab (IN-03)", async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const reset = vi.spyOn(client, "resetQueries");
    await render(createElement(AccountPanel), { seed: [[["me"], me()]], client });
    await settle();
    const listener = (auth.onAuthStateChange.mock.calls as unknown as unknown[][])[0]?.[0] as (
      event: string,
      session: unknown,
    ) => void;

    listener("SIGNED_IN", { user: { id: "2f6c0a0e-0000-4000-8000-000000000001" } });
    expect(reset).not.toHaveBeenCalled();
    listener("SIGNED_IN", { user: { id: "someone-else" } });
    expect(reset).toHaveBeenCalledTimes(1);
  });

  it("signs out an account without access and offers to sign in with another address (IN-10)", async () => {
    auth.signOut.mockResolvedValue({ error: null });
    // A cached refusal, not refetched on mount: the panel reacts to what `GET /me` answered.
    const client = new QueryClient({
      defaultOptions: { queries: { retry: false, retryOnMount: false, refetchOnMount: false } },
    });
    const problem = { status: 403, title: "x", code: "identity.not_provisioned", traceId: "t" };
    client
      .getQueryCache()
      .build(client, { queryKey: ["me"] })
      .setState({
        status: "error",
        error: new ApiError(problem, 403),
        fetchStatus: "idle",
      });
    const { container } = await render(createElement(AccountPanel), { client });
    expect(auth.signOut).toHaveBeenCalledWith({ scope: "local" });
    expect(container.textContent).toContain("Contul tău nu are încă acces la GENESIS.");
    const link = container.querySelector<HTMLAnchorElement>('a[href="/ro/login"]');
    expect(link?.textContent).toBe("Intră cu altă adresă");
  });
});

describe("IdentityMenu (WR-02)", () => {
  it("reports a failed sign-out everywhere and stays on the page", async () => {
    auth.signOut.mockResolvedValue({ error: { status: 0, message: "Failed to fetch" } });
    const { container } = await render(createElement(AccountPanel), {
      seed: [[["me"], me({ state: "active" })]],
    });
    const [button] = [...container.querySelectorAll("button")].filter(
      (node) => node.textContent === "Deconectează-mă peste tot",
    );
    await click(button!);
    expect(auth.signOut).toHaveBeenCalledWith({ scope: "global" });
    expect(container.textContent).toContain("Nu te-am putut deconecta.");
    expect(router.replace).not.toHaveBeenCalled();
    expect(button!.disabled).toBe(false);
  });

  it("goes to sign-in after a successful sign-out", async () => {
    auth.signOut.mockResolvedValue({ error: null });
    const { container } = await render(createElement(AccountPanel), {
      seed: [[["me"], me({ state: "active" })]],
    });
    await click(byButton(container, "Ieși"));
    expect(router.replace).toHaveBeenCalledWith("/ro/login");
  });
});

describe("AccountStateNotice (WR-08)", () => {
  it("labels the retry button for what it does", async () => {
    const onRetry = vi.fn();
    const { container } = await render(
      createElement(AccountStateNotice, { state: "loadError", onRetry }),
    );
    await click(byButton(container, "Încearcă din nou"));
    expect(onRetry).toHaveBeenCalledTimes(1);
    expect(container.textContent).not.toContain("Înapoi");
  });
});
