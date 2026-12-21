type Verifier = () => Promise<boolean>;

let verifier: Verifier | undefined;
let pending: Promise<boolean> | undefined;
let cancelPending: (() => void) | undefined;

/**
 * The second-factor dialog registers itself here; returns the unregister function. Unregistering settles an open
 * verification as refused, so a request waiting on a dialog that unmounted (a locale switch, a remount) does not
 * hang, and the next request opens the new dialog.
 */
export function registerVerifier(fn: Verifier): () => void {
  verifier = fn;
  return () => {
    if (verifier === fn) {
      verifier = undefined;
      cancelPending?.();
      pending = undefined;
      cancelPending = undefined;
    }
  };
}

/**
 * Asks the registered dialog for a second-factor verification. Concurrent requests share one dialog; without a
 * registered verifier the answer is false.
 */
export function requestVerification(): Promise<boolean> {
  const current = verifier;
  if (current === undefined) {
    return Promise.resolve(false);
  }
  if (pending === undefined) {
    const request = new Promise<boolean>((resolve) => {
      cancelPending = () => resolve(false);
      current().then(resolve, () => resolve(false));
    }).finally(() => {
      if (pending === request) {
        pending = undefined;
        cancelPending = undefined;
      }
    });
    pending = request;
  }
  return pending;
}
