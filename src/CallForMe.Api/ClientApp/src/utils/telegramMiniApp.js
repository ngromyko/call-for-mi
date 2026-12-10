// The site opened as a Telegram Mini App (the bot's menu button or a t.me/<bot>/<app> link). Telegram's script is
// loaded by index.html only there; window.Telegram.WebApp.initData is the signed proof of who opened it.

const SITE_PURPLE = "#5b2fd6";
const SITE_BACKGROUND = "#f4f2f9";

function webApp() {
  const app = typeof window !== "undefined" ? window.Telegram?.WebApp : null;
  return app?.initData ? app : null;
}

export function isTelegramMiniApp() {
  return !!webApp();
}

export function telegramInitData() {
  return webApp()?.initData || "";
}

// Older Telegram apps lack some of these calls and throw on them; none is worth breaking the start for.
function attempt(call) {
  try {
    call();
  } catch {
  }
}

/** Tells Telegram the page is up, takes the full height and paints Telegram's frame in the site's colours. */
export function prepareTelegramMiniApp() {
  const app = webApp();
  if (!app) return;
  document.documentElement.classList.add("tg-mini-app");
  attempt(() => app.ready());
  attempt(() => app.expand());
  // Hex colours are accepted from 6.9 on; before that only Telegram's own theme keys.
  if (app.isVersionAtLeast?.("6.9")) {
    attempt(() => app.setHeaderColor(SITE_PURPLE));
    attempt(() => app.setBackgroundColor(SITE_BACKGROUND));
  }
  if (app.isVersionAtLeast?.("7.10")) attempt(() => app.setBottomBarColor(SITE_BACKGROUND));
  // A swipe down would close the app in the middle of scrolling the call list.
  if (app.isVersionAtLeast?.("7.7")) attempt(() => app.disableVerticalSwipes());
}

/**
 * An invite in the launch link (t.me/<bot>/<app>?startapp=ref_CODE, or the bare CODE) goes into the same cookie
 * as a ?invite= link, so the server links the new account to the inviter. Telegram allows only A-Z, a-z, 0-9, _ and -.
 */
export function applyTelegramStartParam() {
  const app = webApp();
  const param = String(app?.initDataUnsafe?.start_param || "").trim();
  const code = param.replace(/^(ref|invite)[_-]/i, "").toUpperCase();
  if (!/^[A-Z0-9]{4,16}$/.test(code)) return;
  const secure = window.location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `cfm_ref=${code}; Max-Age=2592000; Path=/; SameSite=Lax${secure}`;
}

/**
 * Opens a page outside the Mini App, in the phone's browser: card payment pages and the like do not belong in
 * Telegram's webview (Apple Pay and Google Pay do not work there, and coming back to the app would be lost).
 * Returns false outside Telegram, where the caller navigates as usual.
 */
export function openOutsideTelegram(url) {
  const app = webApp();
  if (!app?.openLink) return false;
  try {
    app.openLink(url);
    return true;
  } catch {
    return false;
  }
}
