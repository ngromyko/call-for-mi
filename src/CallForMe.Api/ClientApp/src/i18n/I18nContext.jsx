import { createContext, useContext, useEffect, useMemo, useState } from "react";
import { availableLocales, isKnownLocale, isLocaleLoaded, loadLocale, messages } from "./locales.js";
import { requestedLocale } from "../utils/address.js";
import { setDisplayLocale } from "../utils/format.js";

const STORAGE_KEY = "callforme_locale";
const fallbackLocale = "en";
// Browser languages whose speakers are best served by one of the site languages.
const browserLocaleMap = { ru: "ru", be: "ru", kk: "ru", uk: "uk", pl: "pl", en: "en" };

const I18nContext = createContext(null);

// With site data blocked, even reading localStorage throws; the app must still start, with the browser's language.
function savedLocale() {
  try {
    return localStorage.getItem(STORAGE_KEY);
  } catch {
    return null;
  }
}

function getInitialLocale() {
  // The language the visitor read the landing page in.
  const asked = requestedLocale();
  if (asked && isKnownLocale(asked)) {
    try {
      localStorage.setItem(STORAGE_KEY, asked);
    } catch {
      // Not remembered: it applies to this visit.
    }
    return asked;
  }

  const saved = savedLocale();
  if (saved && isKnownLocale(saved)) return saved;

  const browserLanguages = navigator.languages?.length ? navigator.languages : [navigator.language];
  for (const language of browserLanguages) {
    const match = browserLocaleMap[String(language || "").slice(0, 2).toLowerCase()];
    if (match && isKnownLocale(match)) return match;
  }
  return fallbackLocale;
}

function resolveMessage(locale, key) {
  const parts = key.split(".");
  let current = messages[locale];
  for (const part of parts) {
    current = current?.[part];
  }

  if (typeof current === "string") return current;
  if (locale !== fallbackLocale) return resolveMessage(fallbackLocale, key);
  return key;
}

function interpolate(template, values = {}) {
  return template.replace(/\{\{(\w+)\}\}/g, (_, key) => values[key] ?? "");
}

export function I18nProvider({ children }) {
  const [locale, setLocaleState] = useState(getInitialLocale);
  const [, setLoadedCount] = useState(0);
  const ready = isLocaleLoaded(locale);

  useEffect(() => {
    if (ready) return;
    let cancelled = false;
    loadLocale(locale)
      .then(() => { if (!cancelled) setLoadedCount(count => count + 1); })
      .catch(() => { if (!cancelled) setLocaleState(fallbackLocale); });
    return () => { cancelled = true; };
  }, [locale, ready]);

  const value = useMemo(() => {
    const setLocale = nextLocale => {
      const safeLocale = isKnownLocale(nextLocale) ? nextLocale : fallbackLocale;
      // Fetch the language first, so the app never blanks out while switching.
      loadLocale(safeLocale)
        .then(() => {
          try {
            localStorage.setItem(STORAGE_KEY, safeLocale);
          } catch {
            // Not remembered: the switch still applies to this visit.
          }
          document.documentElement.lang = safeLocale;
          setLocaleState(safeLocale);
        })
        .catch(() => {});
    };

    return {
      locale,
      locales: availableLocales,
      setLocale,
      t: (key, values) => interpolate(resolveMessage(locale, key), values)
    };
  }, [locale, ready]);

  // Until the chosen language arrives the start-up splash stays up (a moment, and only the first time).
  if (!ready && isKnownLocale(locale)) return null;

  document.documentElement.lang = locale;
  setDisplayLocale(locale);
  // The installed app takes its name and description from the manifest of the chosen language.
  document.querySelector('link[rel="manifest"]')
    ?.setAttribute("href", locale === "ru" ? "/manifest.webmanifest?v=3" : "/manifest.en.webmanifest?v=3"); // no uk/pl/es/de manifest yet: English
  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>;
}

export function useI18n() {
  const context = useContext(I18nContext);
  if (!context) {
    throw new Error("useI18n must be used inside I18nProvider");
  }

  return context;
}
