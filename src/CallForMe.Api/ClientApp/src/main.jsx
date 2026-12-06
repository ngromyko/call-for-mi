import React from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App.jsx";
import { I18nProvider } from "./i18n/I18nContext.jsx";
import "./styles/index.css";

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
