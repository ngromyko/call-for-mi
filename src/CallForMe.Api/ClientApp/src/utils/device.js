import { apiClient } from "../api/client.js";

// Installing the site as an app, and notifications while it is closed.

let installPrompt = null;
const listeners = new Set();

function changed() {
  listeners.forEach(listener => listener());
}

// The browser offers the install prompt once, often before the app has drawn anything.
window.addEventListener("beforeinstallprompt", event => {
  event.preventDefault();
  installPrompt = event;
  changed();
});
window.addEventListener("appinstalled", () => {
  installPrompt = null;
  changed();
});

export function onDeviceChange(listener) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function isInstalled() {
  return window.matchMedia?.("(display-mode: standalone)").matches || navigator.standalone === true;
}

export function isIos() {
  return /iPad|iPhone|iPod/.test(navigator.userAgent || "") ||
    (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);
}

export function canInstall() {
  return !!installPrompt;
}

export async function install() {
  if (!installPrompt) return false;
  const prompt = installPrompt;
  installPrompt = null;
  prompt.prompt();
  const choice = await prompt.userChoice.catch(() => null);
  changed();
  return choice?.outcome === "accepted";
}

export function pushSupported() {
  return "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;
}

function keyBytes(base64Url) {
  const base64 = (base64Url + "=".repeat((4 - base64Url.length % 4) % 4)).replace(/-/g, "+").replace(/_/g, "/");
  return Uint8Array.from(atob(base64), character => character.charCodeAt(0));
}

async function currentSubscription() {
  const registration = await navigator.serviceWorker.getRegistration();
  return registration ? registration.pushManager.getSubscription() : null;
}

async function save(subscription) {
  const { endpoint, keys } = subscription.toJSON();
  await apiClient.pushSubscribe({ endpoint, p256dh: keys.p256dh, auth: keys.auth });
}

// "on" | "off" | "blocked" | "unsupported"
export async function pushState() {
  if (!pushSupported()) return "unsupported";
  if (Notification.permission === "denied") return "blocked";
  if (Notification.permission !== "granted") return "off";
  return (await currentSubscription().catch(() => null)) ? "on" : "off";
}

export async function enablePush() {
  if (!pushSupported()) return "unsupported";
  const permission = await Notification.requestPermission();
  if (permission !== "granted") return permission === "denied" ? "blocked" : "off";

  const registration = await navigator.serviceWorker.ready;
  let subscription = await registration.pushManager.getSubscription();
  if (!subscription) {
    const { publicKey } = await apiClient.pushKey();
    subscription = await registration.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey: keyBytes(publicKey)
    });
  }

  await save(subscription);
  return "on";
}

export async function disablePush() {
  if (!pushSupported()) return;
  const subscription = await currentSubscription().catch(() => null);
  if (!subscription) return;
  await apiClient.pushUnsubscribe({ endpoint: subscription.endpoint }).catch(() => {});
  await subscription.unsubscribe().catch(() => {});
}

// A device that already allowed notifications is tied to whoever is signed in now.
export async function syncPush() {
  if (!pushSupported() || Notification.permission !== "granted") return;
  const subscription = await currentSubscription().catch(() => null);
  if (subscription) await save(subscription).catch(() => {});
}
