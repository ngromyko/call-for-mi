// The consent page for AI assistants signing in with OAuth (/oauth/consent?request=…). Signing in with
// Telegram or Facebook on a phone leaves the page and comes back to the site's root, so the page remembers
// its own address first; back at the root with a sign-in to finish, the app shows the consent page again.

import { facebookRedirectPending } from "./facebookLogin.js";
import { telegramRedirectPending } from "./telegramRedirect.js";

export const CONSENT_PATH = "/oauth/consent";
const RETURN_KEY = "cfm-oauth-return";
// The server keeps a sign-in request for 15 minutes.
const RETURN_LIFETIME_MS = 15 * 60 * 1000;

export function isConsentPath(pathname = window.location.pathname) {
  return pathname.replace(/\/+$/, "") === CONSENT_PATH;
}

export function rememberConsentPage() {
  try {
    sessionStorage.setItem(RETURN_KEY, JSON.stringify({ path: window.location.pathname + window.location.search, at: Date.now() }));
  } catch {
  }
}

export function forgetConsentPage() {
  try {
    sessionStorage.removeItem(RETURN_KEY);
  } catch {
  }
}

/**
 * Runs at start-up after the Telegram and Facebook redirects were read: when one of them finished a sign-in
 * that the consent page started, puts the consent page's address back and returns true.
 */
export function returnToConsentPage() {
  if (isConsentPath()) return true;
  if (!telegramRedirectPending() && !facebookRedirectPending()) return false;
  let saved = null;
  try {
    saved = JSON.parse(sessionStorage.getItem(RETURN_KEY) || "null");
  } catch {
  }
  if (!saved?.path || Date.now() - Number(saved.at || 0) > RETURN_LIFETIME_MS || !isConsentPath(saved.path.split("?")[0])) {
    return false;
  }
  window.history.replaceState(null, "", saved.path);
  return true;
}
