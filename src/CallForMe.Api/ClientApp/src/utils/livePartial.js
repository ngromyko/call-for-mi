import { useSyncExternalStore } from "react";

// What the other side is saying right now (not yet a finished sentence), per call.
// Kept outside React state so the realtime hook can update it without re-rendering the whole app.
let current = { callId: null, text: "" };
let timer = null;
const listeners = new Set();

function emit(next) {
  current = next;
  listeners.forEach(listener => listener());
}

export function setLivePartial(callId, text) {
  clearTimeout(timer);
  emit({ callId, text: String(text || "") });
  // If the finished sentence never arrives (dropped packet, hang-up), do not leave a stale bubble.
  timer = setTimeout(() => emit({ callId: null, text: "" }), 8000);
}

export function clearLivePartial() {
  clearTimeout(timer);
  if (current.text) emit({ callId: null, text: "" });
}

export function useLivePartial(callId) {
  const value = useSyncExternalStore(
    listener => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    () => current);
  return callId && value.callId === callId ? value.text : "";
}
