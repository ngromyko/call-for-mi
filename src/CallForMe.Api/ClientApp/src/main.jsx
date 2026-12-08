import React from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App.jsx";
import { I18nProvider } from "./i18n/I18nContext.jsx";
import "./styles/index.css";
import { startAdsTracking } from "./utils/adsTracking.js";
import { trackViewportBottom } from "./utils/viewportBottom.js";

startAdsTracking();
trackViewportBottom();

// An invite link (?invite=CODE): remember the code for 30 days in a cookie the server reads when the
// account is created, and take it out of the address bar.
{
  const url = new URL(window.location.href);
  const invite = (url.searchParams.get("invite") || "").trim().toUpperCase();
  if (/^[A-Z0-9]{4,16}$/.test(invite)) {
    const secure = window.location.protocol === "https:" ? "; Secure" : "";
    document.cookie = `cfm_ref=${invite}; Max-Age=2592000; Path=/; SameSite=Lax${secure}`;
  }
  if (url.searchParams.has("invite")) {
    url.searchParams.delete("invite");
    window.history.replaceState(window.history.state, "", url.pathname + url.search + url.hash);
  }
}

const root = createRoot(document.getElementById("root"));
root.render(
  <I18nProvider>
    <App />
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
