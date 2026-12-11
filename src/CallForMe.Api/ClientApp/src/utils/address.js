// What the landing page (landing/index.html) and the in-app browsers hand over to the app in the address.
import { readDraftText, saveDraft } from "./redial.js";

const APP_COOKIE = "cfm_app"; // Services/HomePage.cs: with it "/" does not send to the landing page
const DRAFT_HASH = "#draft=";
let askedLocale = "";

/** From now on "/" opens the app here: until the browser closes, or for a year once someone has signed in or installed it. */
export function rememberApp(forLong) {
  const secure = window.location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `${APP_COOKIE}=1${forLong ? "; Max-Age=31536000" : ""}; Path=/; SameSite=Lax${secure}`;
}

/** Runs first at start-up, before the ad tags see the address: takes ?lang=, ?app= and #draft= out of it. */
export function readAppAddress() {
  let known = false;
  try {
    known = localStorage.getItem("cfm-known-user") === "1";
  } catch {
  }
  // The installed app always opens the app, also for someone who has not signed in yet.
  rememberApp(known || window.matchMedia("(display-mode: standalone)").matches || window.navigator.standalone === true);

  const url = new URL(window.location.href);
  if (url.pathname !== "/") return;
  const lang = (url.searchParams.get("lang") || "").toLowerCase();
  // There is no Belarusian interface: Russian is the closest one.
  askedLocale = lang === "be" ? "ru" : lang;
  url.searchParams.delete("lang");
  url.searchParams.delete("app");
  if (url.hash.startsWith(DRAFT_HASH)) {
    try {
      const form = JSON.parse(decodeURIComponent(url.hash.slice(DRAFT_HASH.length)));
      if (typeof form?.prompt === "string" && form.prompt.length <= 4000) saveDraft(form);
    } catch {
    }
    url.hash = "";
  }
  if (url.href !== window.location.href) window.history.replaceState(window.history.state, "", url.pathname + url.search + url.hash);
}

/** The language the visitor had on the landing, or "". */
export function requestedLocale() {
  return askedLocale;
}

/**
 * The typed task for the phone's own browser, which does not share storage with Instagram's or Telegram's.
 * It travels after "#", the part of an address that is never sent to a server.
 */
export function draftHash() {
  const draft = readDraftText();
  return draft ? DRAFT_HASH + encodeURIComponent(draft) : "";
}
