import { createContext, useContext, useMemo, useState } from "react";
import { availableLocales, messages } from "./locales.js";
import { setDisplayLocale } from "../utils/format.js";

const STORAGE_KEY = "callforme_locale";
const fallbackLocale = "en";
// Browser languages whose speakers are best served by one of the site languages.
const browserLocaleMap = { ru: "ru", be: "ru", kk: "ru", uk: "uk", pl: "pl", en: "en" };

const I18nContext = createContext(null);

function getInitialLocale() {
  const saved = localStorage.getItem(STORAGE_KEY);
  if (saved && messages[saved]) return saved;

  const browserLanguages = navigator.languages?.length ? navigator.languages : [navigator.language];
  for (const language of browserLanguages) {
    const match = browserLocaleMap[String(language || "").slice(0, 2).toLowerCase()];
    if (match && messages[match]) return match;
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

  const value = useMemo(() => {
    const setLocale = nextLocale => {
      const safeLocale = messages[nextLocale] ? nextLocale : fallbackLocale;
      localStorage.setItem(STORAGE_KEY, safeLocale);
      document.documentElement.lang = safeLocale;
      setLocaleState(safeLocale);
    };

    return {
      locale,
      locales: availableLocales,
      setLocale,
      t: (key, values) => interpolate(resolveMessage(locale, key), values)
    };
  }, [locale]);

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
