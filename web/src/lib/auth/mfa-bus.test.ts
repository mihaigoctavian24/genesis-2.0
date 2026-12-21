import { afterEach, describe, expect, it, vi } from "vitest";
import { registerVerifier, requestVerification } from "./mfa-bus";

let unregister: (() => void) | undefined;
afterEach(() => unregister?.());

describe("mfa bus", () => {
  it("resolves false when no verifier is registered", async () => {
    await expect(requestVerification()).resolves.toBe(false);
  });

  it("returns the answer of the registered verifier", async () => {
    unregister = registerVerifier(() => Promise.resolve(true));

    await expect(requestVerification()).resolves.toBe(true);
  });

  it("shares one dialog between concurrent requests", async () => {
    const verifier = vi.fn(() => Promise.resolve(true));
    unregister = registerVerifier(verifier);

    await Promise.all([requestVerification(), requestVerification()]);

    expect(verifier).toHaveBeenCalledTimes(1);
  });

  it("treats a failing verifier as a refusal and allows a later attempt", async () => {
    const verifier = vi.fn().mockRejectedValueOnce(new Error("closed")).mockResolvedValueOnce(true);
    unregister = registerVerifier(verifier);

    await expect(requestVerification()).resolves.toBe(false);
    await expect(requestVerification()).resolves.toBe(true);
  });

  it("stops answering after the verifier unregisters", async () => {
    registerVerifier(() => Promise.resolve(true))();

    await expect(requestVerification()).resolves.toBe(false);
  });

  it("settles an open verification as refused when the dialog unregisters, and serves the next dialog", async () => {
    const first = registerVerifier(() => new Promise<boolean>(() => undefined));
    const waiting = requestVerification();

    first();

    await expect(waiting).resolves.toBe(false);
    unregister = registerVerifier(() => Promise.resolve(true));
    await expect(requestVerification()).resolves.toBe(true);
  });

  it("ignores a stale unregister after a newer dialog registered", async () => {
    const stale = registerVerifier(() => Promise.resolve(false));
    unregister = registerVerifier(() => Promise.resolve(true));

    stale();

    await expect(requestVerification()).resolves.toBe(true);
  });
});
