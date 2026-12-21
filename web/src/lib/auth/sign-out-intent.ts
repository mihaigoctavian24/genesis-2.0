let intended = false;

/**
 * Marks the next sign-out of this tab as asked for here (the identity menu, an account without access), so the
 * listener that follows sign-outs from other tabs does not navigate on top of the screen's own handling.
 */
export function intendSignOut(value = true): void {
  intended = value;
}

export function isSignOutIntended(): boolean {
  return intended;
}
