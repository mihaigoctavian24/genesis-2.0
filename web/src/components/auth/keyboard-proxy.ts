/**
 * iOS Safari opens the software keyboard only for a `focus()` made while it is still handling the tap. When the
 * sign-in window cannot open in the same tap (its forms are still loading), the tap focuses this invisible stand-in
 * field instead, so the keyboard comes up at once; the e-mail field takes the focus from it once the window is in,
 * and iOS keeps the keyboard open across that programmatic move. The stand-in is 16 px, like every field on a touch
 * screen, so Safari does not zoom in on it.
 */

/** Marks the stand-in, so the window's isolation does not make it inert (which would drop the keyboard). */
export const KEYBOARD_PROXY_ATTRIBUTE = "data-auth-keyboard-proxy";

/**
 * Focuses a hidden stand-in field on a touch screen and returns its removal; on a screen without touch (no software
 * keyboard) nothing happens. Call it synchronously from the tap handler.
 */
export function holdKeyboard(): () => void {
  if (typeof window.matchMedia !== "function" || !window.matchMedia("(pointer: coarse)").matches) {
    return () => {};
  }
  const input = document.createElement("input");
  input.type = "email";
  input.tabIndex = -1;
  input.autocomplete = "off";
  input.setAttribute(KEYBOARD_PROXY_ATTRIBUTE, "");
  input.setAttribute("aria-hidden", "true");
  Object.assign(input.style, {
    position: "fixed",
    top: "0",
    left: "0",
    width: "1px",
    height: "1px",
    padding: "0",
    border: "0",
    opacity: "0",
    fontSize: "16px",
    pointerEvents: "none",
  });
  document.body.append(input);
  input.focus({ preventScroll: true });
  return () => input.remove();
}
