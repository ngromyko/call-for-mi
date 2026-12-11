import React, { lazy, Suspense } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App.jsx";
import { I18nProvider } from "./i18n/I18nContext.jsx";
import "./styles/index.css";
import { startAdsTracking } from "./utils/adsTracking.js";
import { readAppAddress } from "./utils/address.js";
import { rememberInvite } from "./utils/invite.js";
import { trackViewportBottom } from "./utils/viewportBottom.js";
import { readFacebookRedirect } from "./utils/facebookLogin.js";
import { readGoogleRedirect } from "./utils/googleRedirect.js";
import { readTelegramRedirect } from "./utils/telegramRedirect.js";
import { returnToConsentPage } from "./utils/oauthConsent.js";
import { prepareTelegramMiniApp } from "./utils/telegramMiniApp.js";

// A task or a language brought from the landing page; out of the address before the ad tags read it.
readAppAddress();
startAdsTracking();
// Inside Telegram: tell it the page is up (its loading placeholder goes away) and take the full height.
prepareTelegramMiniApp();
// Before the app starts and rewrites the address: back from Facebook's login page with a token after "#".
readFacebookRedirect();
readGoogleRedirect();
// Back from Telegram's sign-in page with ?code=… (the way in on phones).
readTelegramRedirect();
// An AI assistant asking to connect (OAuth consent), also when a sign-in it started just came back to the root.
const consentPage = returnToConsentPage();
const OAuthConsentPage = lazy(() => import("./components/OAuthConsentPage.jsx").then(module => ({ default: module.OAuthConsentPage })));

// After a deploy an open page still asks for the old build's lazy files, which are gone: load the new build
// instead of going blank. Once per minute at most, so a file that is really missing cannot loop the page.
window.addEventListener("vite:preloadError", event => {
  const key = "callforme_reloaded_at";
  const last = Number(sessionStorage.getItem(key) || 0);
  if (Date.now() - last < 60000) return;
  event.preventDefault();
  sessionStorage.setItem(key, String(Date.now()));
  window.location.reload();
});
trackViewportBottom();

rememberInvite();

const root = createRoot(document.getElementById("root"));
root.render(
  <I18nProvider>
    {consentPage ? <Suspense fallback={null}><OAuthConsentPage /></Suspense> : <App />}
  </I18nProvider>
);

// Start-up splash (markup and styles live in index.html): keep it up briefly so the
// entrance animation can land, then fade it out and hand the status bar back to the light app.
const splash = document.getElementById("boot-splash");
if (splash) {
  const minVisibleMs = 1200;
  setTimeout(() => {
    requestAnimationFrame(() => {
      splash.classList.add("is-leaving");
      document.querySelector('meta[name="theme-color"]')?.setAttribute("content", "#f4f2f9");
      setTimeout(() => splash.remove(), 500);
    });
  }, Math.max(0, minVisibleMs - performance.now()));
}
