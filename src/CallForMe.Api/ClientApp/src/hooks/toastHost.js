import { useSyncExternalStore } from "react";

// Where a notification shows: in the brand row next to the logo when one is on screen,
// else (a dialog is open, or no brand is visible) as the floating pill.
const brands = new Set();
// Rows that take a notification only when no logo row is on screen (the call header on a phone).
const fallbacks = new Set();
let host = null;
const listeners = new Set();

function visible(element) {
  if (!element?.isConnected || element.getClientRects().length === 0) return false;
  const rect = element.getBoundingClientRect();
  return rect.width > 0 && rect.bottom > 0 && rect.top < window.innerHeight;
}

export function registerBrand(element, { fallback = false } = {}) {
  const set = fallback ? fallbacks : brands;
  set.add(element);
  return () => {
    set.delete(element);
    if (host === element) setHost(null);
  };
}

function setHost(next) {
  if (host === next) return;
  host = next;
  listeners.forEach(listener => listener());
}

/** Picks the brand that shows the next notification. */
export function pickToastHost() {
  const dialogOpen = Boolean(document.querySelector("dialog[open]"));
  setHost(dialogOpen ? null : [...brands].find(visible) || [...fallbacks].find(visible) || null);
}

// A window that closes while a notification is up (signing in closes the sign-in window only after the
// "signed in" note is shown) hands the note over to the logo row instead of leaving it floating.
if (typeof document !== "undefined") {
  document.addEventListener("close", event => {
    if (event.target instanceof HTMLDialogElement) requestAnimationFrame(pickToastHost);
  }, true);
}

export function useToastHost() {
  return useSyncExternalStore(
    listener => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    () => host
  );
}
