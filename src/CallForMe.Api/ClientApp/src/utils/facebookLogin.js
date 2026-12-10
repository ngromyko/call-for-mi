// Facebook Login. The JS SDK's popup is the quick way; where a popup cannot open (the browsers inside
// Instagram and Facebook often block it) the page goes to Facebook's own login page and comes back to
// /auth/facebook/callback with the token in the address (#access_token=…), which the server then checks.
// Unlike Google, Facebook allows sign-in inside its own apps, so nobody is sent to another browser.

const SDK_URL = "https://connect.facebook.net/en_US/sdk.js";
const GRAPH_VERSION = "v21.0";
const SCOPE = "public_profile,email";
const STATE_KEY = "cfm-fb-state";
export const CALLBACK_PATH = "/auth/facebook/callback";

let sdkPromise = null;
let sdkAppId = "";
let pendingToken = "";
let pendingError = false;

/** Loads the SDK once and initialises it for the app; rejects if the script cannot load. */
export function loadFacebookSdk(appId) {
  if (sdkPromise && sdkAppId === appId) return sdkPromise;
  sdkAppId = appId;
  sdkPromise = new Promise((resolve, reject) => {
    const init = () => {
      window.FB.init({ appId, version: GRAPH_VERSION, cookie: false, xfbml: false });
      resolve(window.FB);
    };
    if (window.FB) {
      init();
      return;
    }
    window.fbAsyncInit = init;
    const script = document.createElement("script");
    script.id = "facebook-jssdk";
    script.async = true;
    script.crossOrigin = "anonymous";
    script.src = SDK_URL;
    script.onerror = () => {
      sdkPromise = null;
      script.remove();
      reject(new Error("Facebook SDK did not load"));
    };
    document.head.appendChild(script);
  });
  return sdkPromise;
}

/** True once FB.init has run, so FB.login can open its popup right inside the click. */
export function facebookSdkReady(appId) {
  return Boolean(window.FB && sdkAppId === appId);
}

/** Goes to Facebook's login page; the answer comes back to /auth/facebook/callback. */
export function startFacebookRedirect(appId) {
  const state = Array.from(crypto.getRandomValues(new Uint8Array(12)), byte => byte.toString(16).padStart(2, "0")).join("");
  try {
    sessionStorage.setItem(STATE_KEY, state);
  } catch {
    // Without storage the state cannot be checked on return; the login is then refused there.
  }
  const params = new URLSearchParams({
    client_id: appId,
    redirect_uri: `${window.location.origin}${CALLBACK_PATH}`,
    response_type: "token",
    scope: SCOPE,
    state
  });
  window.location.assign(`https://www.facebook.com/${GRAPH_VERSION}/dialog/oauth?${params}`);
}

/**
 * Runs once at start-up, before the app's router rewrites the address: takes the token Facebook put after
 * "#", checks the state we saved before leaving, and removes both from the address bar and history.
 */
export function readFacebookRedirect() {
  const hash = window.location.hash.startsWith("#") ? window.location.hash.slice(1) : "";
  const onCallback = window.location.pathname.replace(/\/+$/, "") === CALLBACK_PATH;
  const params = new URLSearchParams(hash);
  // Only on our callback path: Google's page (googleRedirect.js) also comes back with #access_token=…, to its own path.
  const fromFacebook = onCallback && (params.has("access_token") || params.has("error") || params.has("error_reason"));
  if (!fromFacebook && !onCallback) return;

  let saved = "";
  try {
    saved = sessionStorage.getItem(STATE_KEY) || "";
    sessionStorage.removeItem(STATE_KEY);
  } catch {
  }

  const token = params.get("access_token") || "";
  if (token && saved && params.get("state") === saved) {
    pendingToken = token;
  } else if (fromFacebook && params.get("error_reason") !== "user_denied") {
    pendingError = true;
  }

  window.history.replaceState(null, "", onCallback ? "/" : window.location.pathname + window.location.search);
}

/** The token from the redirect, handed out once; error is true when Facebook came back without a usable one. */
export function takeFacebookRedirect() {
  const result = { token: pendingToken, error: pendingError };
  pendingToken = "";
  pendingError = false;
  return result;
}

export const facebookLoginOptions = { scope: SCOPE };

/** True while a token (or a failure) from Facebook's page waits to be taken (the OAuth consent page checks this). */
export function facebookRedirectPending() {
  return Boolean(pendingToken || pendingError);
}
