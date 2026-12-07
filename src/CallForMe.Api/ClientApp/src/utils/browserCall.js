// A voice trial: Twilio calls this browser tab instead of a phone, and the person talks for the other side
// through the microphone. The Twilio SDK is loaded only when someone starts such a trial.
import { apiClient } from "../api/client.js";

let current = null;
const listeners = new Set();

/** { state: "idle" | "connecting" | "ringing" | "live", muted } — for the trial bar on the call screen. */
export function browserCallState() {
  return current ? { state: current.state, muted: current.muted } : { state: "idle", muted: false };
}

export function onBrowserCallChange(listener) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

function emit() {
  const state = browserCallState();
  listeners.forEach(listener => listener(state));
}

/** Asks for the microphone and gets the tab ready to receive the trial call. Resolves once Twilio can ring it. */
export async function prepareBrowserCall() {
  hangUpBrowserCall();
  // Asking first means the call is never rung into a tab that cannot hear anyone.
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
  stream.getTracks().forEach(track => track.stop());

  const [{ Device }, { token }] = await Promise.all([
    import("@twilio/voice-sdk"),
    apiClient.trialVoiceToken()
  ]);
  const device = new Device(token, { closeProtection: false, codecPreferences: ["opus", "pcmu"] });
  const session = { device, call: null, state: "connecting", muted: false };
  current = session;
  emit();

  device.on("tokenWillExpire", async () => {
    try {
      device.updateToken((await apiClient.trialVoiceToken()).token);
    } catch {
    }
  });
  device.on("incoming", call => {
    if (current !== session) {
      call.reject();
      return;
    }

    session.call = call;
    call.on("disconnect", () => finish(session));
    call.on("cancel", () => finish(session));
    call.on("error", () => finish(session));
    call.accept();
    session.state = "live";
    emit();
  });
  device.on("error", () => {});

  await device.register();
  session.state = "ringing";
  emit();
}

export function setBrowserCallMuted(muted) {
  if (!current?.call) return;
  current.call.mute(muted);
  current.muted = muted;
  emit();
}

export function hangUpBrowserCall() {
  if (current) finish(current);
}

function finish(session) {
  if (current !== session) return;
  current = null;
  try { session.call?.disconnect(); } catch {}
  try { session.device.destroy(); } catch {}
  emit();
}
