// Google sign-in by going to Google's own page in the same tab (no popup). Used when the site was opened from
// Instagram or Facebook to sign in with Google: the phone's browser goes straight to Google's account chooser and
// comes back to /auth/google/callback with an access token after "#", which the server checks as usual.

const STATE_KEY = "cfm-google-state";
export const GOOGLE_CALLBACK_PATH = "/auth/google/callback";

let pendingToken = "";
let pendingError = false;

export function startGoogleRedirect(clientId) {
  const state = Array.from(crypto.getRandomValues(new Uint8Array(12)), byte => byte.toString(16).padStart(2, "0")).join("");
  try {
    sessionStorage.setItem(STATE_KEY, state);
  } catch {
    // Without storage the state cannot be checked on return; the login is then refused there.
  }
  const params = new URLSearchParams({
    client_id: clientId,
    redirect_uri: `${window.location.origin}${GOOGLE_CALLBACK_PATH}`,
    response_type: "token",
    scope: "openid email profile",
    prompt: "select_account",
    include_granted_scopes: "true",
    state
  });
  window.location.replace(`https://accounts.google.com/o/oauth2/v2/auth?${params}`);
}

/** Runs once at start-up, before the router rewrites the address: takes the token Google put after "#". */
export function readGoogleRedirect() {
  if (window.location.pathname.replace(/\/+$/, "") !== GOOGLE_CALLBACK_PATH) return;
  const params = new URLSearchParams(window.location.hash.replace(/^#/, ""));
  let saved = "";
  try {
    saved = sessionStorage.getItem(STATE_KEY) || "";
    sessionStorage.removeItem(STATE_KEY);
  } catch {
  }
  const token = params.get("access_token") || "";
  if (token && saved && params.get("state") === saved) pendingToken = token;
  else if (params.get("error") !== "access_denied") pendingError = true;
  window.history.replaceState(null, "", "/");
}

export function takeGoogleRedirect() {
  const result = { token: pendingToken, error: pendingError };
  pendingToken = "";
  pendingError = false;
  return result;
}

export function googleRedirectPending() {
  return Boolean(pendingToken || pendingError);
}
