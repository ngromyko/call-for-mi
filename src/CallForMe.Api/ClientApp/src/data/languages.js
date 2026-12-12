export const callLanguages = [
  { code: "ru-RU", name: "Русский" },
  { code: "uk-UA", name: "Українська" },
  { code: "en-US", name: "English" },
  { code: "pl-PL", name: "Polski" },
  { code: "de-DE", name: "Deutsch" },
  { code: "es-ES", name: "Español" },
  { code: "fr-FR", name: "Français" },
  { code: "it-IT", name: "Italiano" },
  { code: "cs-CZ", name: "Čeština" },
  { code: "nl-NL", name: "Nederlands" },
  { code: "sv-SE", name: "Svenska" },
  { code: "da-DK", name: "Dansk" },
  { code: "nb-NO", name: "Norsk" }
];

export const remoteLanguages = [
  { code: "auto", labelKey: "languages.autoRemote" },
  ...callLanguages
];

export function callLanguageName(code, fallback = "Auto") {
  if (code === "auto") return fallback;
  return callLanguages.find(language => language.code === code)?.name || code || fallback;
}

const userLanguageKey = "callforme_user_language";

// The language the user reads: the one they picked last time, otherwise the language of the site.
export function defaultUserLanguage(locale) {
  try {
    const saved = localStorage.getItem(userLanguageKey);
    if (saved && callLanguages.some(language => language.code === saved)) return saved;
  } catch {
    // Storage can be unavailable (private mode); the site language is a fine default.
  }
  return callLanguages.find(language => language.code.startsWith(`${locale}-`))?.code || "ru-RU";
}

export function rememberUserLanguage(code) {
  try {
    localStorage.setItem(userLanguageKey, code);
  } catch {
    // Not remembered this time.
  }
}
