// Ads measurement: Google Ads conversions and the Meta pixel (sign-ups and card payments from the ads).
// Consent mode: nothing is stored on the device until the visitor allows it in the cookie notice;
// until then Google gets only cookieless pings and the Meta pixel is not loaded at all.
// The server reports the same sign-ups and payments to Meta (Conversions API) with the same event ids, and only
// for visitors who allowed it: the choice also goes into a cookie the server reads.
// Only the live site measures, so local tests count nothing.
import { useEffect, useState } from "react";

const TAG_ID = "AW-17339268068";
const SIGN_UP = `${TAG_ID}/m6cpCO-6nccdEOT3gMxA`;
const PURCHASE = `${TAG_ID}/e9_YCPK6nccdEOT3gMxA`;
const CONSENT_KEY = "cfm-ads-consent";
const META_PIXEL_ID = "1803885111739024";

const live = typeof window !== "undefined" && /(^|\.)callforme\.xyz$/.test(window.location.hostname);
const listeners = new Set();

function gtag() {
  window.dataLayer = window.dataLayer || [];
  // gtag.js reads the arguments object itself, exactly as Google's snippet pushes it.
  // eslint-disable-next-line prefer-rest-params
  window.dataLayer.push(arguments);
}

function storedConsent() {
  try {
    return localStorage.getItem(CONSENT_KEY);
  } catch {
    return null;
  }
}

function consentState(granted) {
  const value = granted ? "granted" : "denied";
  return { ad_storage: value, ad_user_data: value, ad_personalization: value, analytics_storage: value };
}

// The server's copy of the choice (cookie of the same name), so its Meta events follow it too.
function writeConsentCookie(value) {
  const secure = window.location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `${CONSENT_KEY}=${value}; Max-Age=31536000; Path=/; SameSite=Lax${secure}`;
}

let metaStarted = false;

function fbq(...args) {
  if (typeof window.fbq === "function") window.fbq(...args);
}

/** Meta's pixel, only after consent. An ad click's fbclid is kept for the server's events as well. */
function startMetaPixel() {
  if (!live || metaStarted) return;
  metaStarted = true;
  const fbclid = new URLSearchParams(window.location.search).get("fbclid");
  if (fbclid && /^[\w-]{1,200}$/.test(fbclid)) {
    document.cookie = `cfm-fbclid=${fbclid}; Max-Age=7776000; Path=/; SameSite=Lax; Secure`;
  }
  // Meta's loader, as in its snippet: queues calls until fbevents.js arrives.
  const queue = function () {
    // eslint-disable-next-line prefer-rest-params
    queue.callMethod ? queue.callMethod.apply(queue, arguments) : queue.queue.push(arguments);
  };
  if (!window.fbq) {
    window.fbq = queue;
    window._fbq = queue;
    queue.push = queue;
    queue.loaded = true;
    queue.version = "2.0";
    queue.queue = [];
    const script = document.createElement("script");
    script.async = true;
    script.src = "https://connect.facebook.net/en_US/fbevents.js";
    document.head.appendChild(script);
  }
  // No automatic events: only the page view, the sign-up and the purchase below.
  fbq("set", "autoConfig", false, META_PIXEL_ID);
  fbq("init", META_PIXEL_ID);
  fbq("track", "PageView");
}

const compactId = id => String(id || "").replace(/-/g, "").toLowerCase();

let started = false;

/** Loads the Google tag once, at start-up. */
export function startAdsTracking() {
  if (!live || started) return;
  started = true;
  const granted = storedConsent() === "granted";
  gtag("consent", "default", consentState(granted));
  if (storedConsent()) writeConsentCookie(storedConsent());
  if (granted) startMetaPixel();
  gtag("set", "url_passthrough", true);
  gtag("js", new Date());
  gtag("config", TAG_ID);
  const script = document.createElement("script");
  script.async = true;
  script.src = `https://www.googletagmanager.com/gtag/js?id=${TAG_ID}`;
  document.head.appendChild(script);
}

/** A new account: by the form, Google, Facebook or Telegram. The event id matches the server's. */
export function trackSignUp(userId) {
  if (!live) return;
  gtag("event", "conversion", { send_to: SIGN_UP, value: 1.0, currency: "PLN" });
  if (userId) fbq("track", "CompleteRegistration", {}, { eventID: `signup-${compactId(userId)}` });
}

/** A card payment the server confirmed with Stripe. The reference keeps a reload from counting it twice. */
export function trackPurchase({ value, currency, transactionId }) {
  if (!live || !(Number(value) > 0)) return;
  gtag("event", "conversion", {
    send_to: PURCHASE,
    value: Number(value),
    currency: String(currency || "USD").toUpperCase(),
    transaction_id: transactionId || ""
  });
  fbq("track", "Purchase", { value: Number(value), currency: String(currency || "USD").toUpperCase() }, { eventID: `stripe-${transactionId || ""}` });
}

export function setAdsConsent(granted) {
  try {
    localStorage.setItem(CONSENT_KEY, granted ? "granted" : "denied");
  } catch {
    // Private mode: the choice lasts for this visit only.
  }
  if (live) {
    gtag("consent", "update", consentState(granted));
    writeConsentCookie(granted ? "granted" : "denied");
    if (granted) startMetaPixel();
    // Signed in: the server keeps or drops its copy now. Signed out, the next sign-in does it.
    fetch("/api/ads/consent", { method: "POST", credentials: "same-origin" }).catch(() => {});
  }
  listeners.forEach(listener => listener());
}

/** True while the visitor has not answered the cookie notice (always false off the live site). */
export function useConsentPending() {
  const [pending, setPending] = useState(() => live && !storedConsent());
  useEffect(() => {
    const listener = () => setPending(live && !storedConsent());
    listeners.add(listener);
    return () => listeners.delete(listener);
  }, []);
  return pending;
}
