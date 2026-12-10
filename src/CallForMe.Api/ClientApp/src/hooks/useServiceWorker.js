import { useEffect } from "react";
import { isTelegramMiniApp } from "../utils/telegramMiniApp.js";

// The iPhone's Telegram webview has no mark in its user agent: the Mini App is recognised by its launch data.
function isTelegramWebView() {
  return /Telegram|TelegramBot|tgWebApp/i.test(navigator.userAgent || "") || isTelegramMiniApp();
}

export function useServiceWorker() {
  useEffect(() => {
    if (!("serviceWorker" in navigator)) return;

    if (isTelegramWebView()) {
      navigator.serviceWorker.getRegistrations()
        .then(registrations => registrations.forEach(registration => registration.unregister()))
        .catch(() => {});
      return;
    }

    // The app often mounts after "load" has already fired; waiting for it then never registered
    // the worker, and without it the browser does not offer to install the app.
    const register = () => navigator.serviceWorker.register("/service-worker.js").catch(() => {});
    if (document.readyState === "complete") {
      register();
    } else {
      window.addEventListener("load", register, { once: true });
    }
  }, []);
}
