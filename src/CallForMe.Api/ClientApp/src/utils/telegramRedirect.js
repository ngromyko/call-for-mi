// Telegram sign-in through Telegram's own page, for phones. Telegram's script opens a popup and waits for a
// message from it; inside Instagram or Facebook (and often on phones generally) that popup becomes a separate
// view whose message never reaches the site, so the person confirms in Telegram and the site never learns it.
// Here the same tab goes to oauth.telegram.org and comes back to the site's root with ?code=…, which the server
// trades for the signed id_token (the code alone is useless without our client secret and the PKCE verifier).

const AUTH_URL = "https://oauth.telegram.org/auth";
const STATE_KEY = "cfm-tg-state";
const VERIFIER_KEY = "cfm-tg-verifier";

let pending = null;

function randomHex(bytes) {
  return Array.from(crypto.getRandomValues(new Uint8Array(bytes)), byte => byte.toString(16).padStart(2, "0")).join("");
}

function base64Url(buffer) {
  return btoa(String.fromCharCode(...new Uint8Array(buffer))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

/** The address Telegram returns to: the site's root, the same one its popup uses. */
export function telegramRedirectUri() {
  return `${window.location.origin}/`;
}

/** Goes to Telegram's sign-in page; the answer comes back to the root with ?code=…&state=…. */
export async function startTelegramRedirect(clientId) {
  const state = randomHex(12);
  const verifier = randomHex(32);
  const challenge = base64Url(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(verifier)));
  try {
    sessionStorage.setItem(STATE_KEY, state);
    sessionStorage.setItem(VERIFIER_KEY, verifier);
  } catch {
    // Without storage the return cannot be matched; the login is then refused there.
  }
  const params = new URLSearchParams({
    response_type: "code",
    client_id: String(clientId),
    redirect_uri: telegramRedirectUri(),
    scope: "openid profile",
    state,
    code_challenge: challenge,
    code_challenge_method: "S256"
  });
  window.location.assign(`${AUTH_URL}?${params}`);
}

/**
 * Runs once at start-up, before the app rewrites the address: takes ?code and ?state when they answer the
 * sign-in this tab started, and removes them from the address bar and history.
 */
export function readTelegramRedirect() {
  const query = new URLSearchParams(window.location.search);
  const state = query.get("state");
  if (!state || !(query.has("code") || query.has("error"))) return;

  let savedState = "";
  let verifier = "";
  try {
    savedState = sessionStorage.getItem(STATE_KEY) || "";
    verifier = sessionStorage.getItem(VERIFIER_KEY) || "";
  } catch {
  }
  // Another sign-in's ?state (Facebook uses the "#" part, so this is Telegram's or none at all).
  if (!savedState || savedState !== state) return;
  try {
    sessionStorage.removeItem(STATE_KEY);
    sessionStorage.removeItem(VERIFIER_KEY);
  } catch {
  }

  const code = query.get("code") || "";
  pending = code && verifier
    ? { code, verifier, error: false }
    : { code: "", verifier: "", error: query.get("error") !== "access_denied" };

  query.delete("code");
  query.delete("state");
  query.delete("error");
  query.delete("error_description");
  const rest = query.toString();
  window.history.replaceState(null, "", window.location.pathname + (rest ? `?${rest}` : ""));
}

/** The code from the redirect, handed out once. */
export function takeTelegramRedirect() {
  const result = pending || { code: "", verifier: "", error: false };
  pending = null;
  return result;
}

/** True while a code from Telegram's page waits to be taken (the OAuth consent page checks this). */
export function telegramRedirectPending() {
  return Boolean(pending);
}
