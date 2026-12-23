/*
 * Radix locks the page's scroll with a `<style>` element that it creates itself. The page's policy allows styles only
 * with the per-request nonce, and Radix reads that nonce from the global `__webpack_nonce__`, which nothing sets
 * here: take it from a script of the page (the browser keeps `.nonce` readable on the element) before any drawer renders.
 */
if (typeof document !== "undefined") {
  const nonce = document.querySelector<HTMLScriptElement>("script[nonce]")?.nonce;
  if (nonce) {
    (globalThis as { __webpack_nonce__?: string }).__webpack_nonce__ = nonce;
  }
}
