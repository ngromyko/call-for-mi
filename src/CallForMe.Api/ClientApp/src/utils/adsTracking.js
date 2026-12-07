// Google Ads conversion measurement (sign-ups and card payments from the ads).
// Consent mode: nothing is stored on the device until the visitor allows it in the cookie notice;
// until then Google gets only cookieless pings. Only the live site measures, so local tests count nothing.
import { useEffect, useState } from "react";

const TAG_ID = "AW-17339268068";
const SIGN_UP = `${TAG_ID}/m6cpCO-6nccdEOT3gMxA`;
const PURCHASE = `${TAG_ID}/e9_YCPK6nccdEOT3gMxA`;
const CONSENT_KEY = "cfm-ads-consent";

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

let started = false;

/** Loads the Google tag once, at start-up. */
export function startAdsTracking() {
  if (!live || started) return;
  started = true;
  gtag("consent", "default", consentState(storedConsent() === "granted"));
  gtag("set", "url_passthrough", true);
  gtag("js", new Date());
  gtag("config", TAG_ID);
  const script = document.createElement("script");
  script.async = true;
  script.src = `https://www.googletagmanager.com/gtag/js?id=${TAG_ID}`;
  document.head.appendChild(script);
}

/** A new account: by the form, Google or Telegram. */
export function trackSignUp() {
  if (!live) return;
  gtag("event", "conversion", { send_to: SIGN_UP, value: 1.0, currency: "PLN" });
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
}

export function setAdsConsent(granted) {
  try {
    localStorage.setItem(CONSENT_KEY, granted ? "granted" : "denied");
  } catch {
    // Private mode: the choice lasts for this visit only.
  }
  if (live) gtag("consent", "update", consentState(granted));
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
