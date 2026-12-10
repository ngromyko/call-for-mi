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

/**
 * Tries to reopen this page in the phone's own browser.
 * Android: Chrome through an intent link, falling back to the default browser.
 * iOS 17+: Safari through its x-safari scheme.
 * Returns false when nothing could be tried; the caller then shows how to do it by hand.
 */
export function openInExternalBrowser({ signIn = "" } = {}) {
  // ?signin=google (or telegram) goes straight on to that provider's sign-in page in the browser, ?signin=1 opens
  // the sign-in window, so the person does not land on a bare home page.
  const url = new URL(window.location.href);
  if (signIn) url.searchParams.set("signin", signIn === true ? "1" : signIn);
  const { href, host, pathname, search, hash } = url;
  // Telegram opens the phone's browser itself; an intent or x-safari link would stay inside its webview.
  if (openOutsideTelegram(href)) return true;
  if (isAndroid()) {
    window.location.href =
      `intent://${host}${pathname}${search}${hash}#Intent;scheme=https;package=com.android.chrome;` +
      `S.browser_fallback_url=${encodeURIComponent(href)};end`;
    return true;
  }
  if (isIos()) {
    window.location.href = `x-safari-${href}`;
    return true;
  }
  return false;
}

export async function copyPageLink() {
  try {
    await navigator.clipboard.writeText(window.location.href);
    return true;
  } catch {
    return false;
  }
}
