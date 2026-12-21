type Verifier = () => Promise<boolean>;

let verifier: Verifier | undefined;
let pending: Promise<boolean> | undefined;

/** The second-factor dialog registers itself here; returns the unregister function. */
export function registerVerifier(fn: Verifier): () => void {
  verifier = fn;
  return () => {
    if (verifier === fn) {
      verifier = undefined;
    }
  };
}

/**
 * Asks the registered dialog for a second-factor verification. Concurrent requests share one dialog; without a
 * registered verifier the answer is false.
 */
export function requestVerification(): Promise<boolean> {
  if (verifier === undefined) {
    return Promise.resolve(false);
  }
  pending ??= verifier()
    .catch(() => false)
    .finally(() => {
      pending = undefined;
    });
  return pending;
}
