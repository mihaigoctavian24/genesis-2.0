import { useSyncExternalStore } from "react";

export interface LoginParams {
  /** Where to go after signing in; a path of this site. */
  next: string | undefined;
  /** `mfa`: open directly on the second-factor step of a signed-in administrator. */
  step: "mfa" | undefined;
  /** The page was opened from an invitation e-mail. */
  invitation: boolean;
}

const none: LoginParams = { next: undefined, step: undefined, invitation: false };

let current: LoginParams = none;
const listeners = new Set<() => void>();

/**
 * The query of the sign-in page lives here so the page itself stays prerendered: the screen renders at once from the
 * defaults and picks the query up after hydration, without remounting (a remount would drop what the user typed).
 */
export function setLoginParams(next: LoginParams): void {
  if (
    next.next === current.next &&
    next.step === current.step &&
    next.invitation === current.invitation
  ) {
    return;
  }
  current = next;
  for (const listener of listeners) {
    listener();
  }
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function useLoginParams(): LoginParams {
  return useSyncExternalStore(
    subscribe,
    () => current,
    () => none,
  );
}
