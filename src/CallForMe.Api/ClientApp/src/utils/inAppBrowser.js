import { draftHash } from "./address.js";
import { isTelegramMiniApp, openOutsideTelegram } from "./telegramMiniApp.js";

// The browsers built into Instagram, Facebook, Messenger, Threads, TikTok and Telegram. Ads and shared links open
// the site in them, and Google refuses its sign-in there ("disallowed_useragent"), so the page offers the real
// browser instead. Telegram's iPhone webview has no mark in its user agent: there only the Mini App is recognised.
const IN_APP = /Instagram|Barcelona|FBAN|FBAV|FB_IAB|FBIOS|FB4A|Messenger|musical_ly|TikTok|BytedanceWebview|Telegram/i;

export function isInAppBrowser() {
  return typeof navigator !== "undefined" && (IN_APP.test(navigator.userAgent || "") || isTelegramMiniApp());
}

export function isAndroid() {
  return /Android/i.test(navigator.userAgent || "");
}

export function isIos() {
  return /iPhone|iPad|iPod/i.test(navigator.userAgent || "");
}

/** Instagram or Threads on an iPhone: the strictest of these browsers, every sign-in goes to the real one. */
export function isInstagramIos() {
  return isIos() && /Instagram|Barcelona/i.test(navigator.userAgent || "");
}

/**
 * This page's address for the phone's own browser. ?signin=google (facebook, telegram) goes straight on to that
 * provider's sign-in page there, ?signin=1 opens the sign-in window, so nobody lands on a bare home page.
 * A task typed before signing in goes along after "#": that browser does not share this one's storage.
 */
export function externalUrl(signIn) {
  const url = new URL(window.location.href);
  if (signIn) url.searchParams.set("signin", signIn === true ? "1" : signIn);
  if (signIn && draftHash()) url.hash = draftHash();
  return url;
}

/**
 * Tries to reopen this page in the phone's own browser. Call it right inside the tap: iPhones ignore it later.
 * Android: Chrome through an intent link, falling back to the default browser.
 * Instagram and Threads on iOS: their own "extbrowser" link (they stopped letting x-safari through in 2026).
 * Other apps on iOS 17+: Safari through its x-safari scheme.
 * Returns false when nothing could be tried; the caller then shows how to do it by hand.
 */
export function openInExternalBrowser({ signIn = "" } = {}) {
  const url = externalUrl(signIn);
  const { href, host, pathname, search, hash } = url;
  // Telegram opens the phone's browser itself; an intent or x-safari link would stay inside its webview.
  if (openOutsideTelegram(href)) return true;
  if (isAndroid()) {
    window.location.href =
      `intent://${host}${pathname}${search}${hash}#Intent;scheme=https;package=com.android.chrome;` +
      `S.browser_fallback_url=${encodeURIComponent(href)};end`;
    return true;
  }
  if (isInstagramIos()) {
    const app = /Barcelona/i.test(navigator.userAgent) ? "barcelona" : "instagram";
    window.location.href = `${app}://extbrowser/?url=${encodeURIComponent(href)}`;
    return true;
  }
  if (isIos()) {
    window.location.href = `x-safari-${href}`;
    return true;
  }
  return false;
}

/** The app's own "Open in browser" takes the address of the page: make it the one that continues the sign-in. */
export function keepSignInInAddress(signIn) {
  window.history.replaceState(window.history.state, "", externalUrl(signIn).href);
}

export async function copyPageLink(signIn = "") {
  try {
    await navigator.clipboard.writeText(externalUrl(signIn).href);
    return true;
  } catch {
    return false;
  }
}
