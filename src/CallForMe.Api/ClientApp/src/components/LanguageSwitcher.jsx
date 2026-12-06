import { useI18n } from "../i18n/I18nContext.jsx";

export function LanguageSwitcher() {
  const { locale, locales, setLocale, t } = useI18n();

  return (
    <section className="language-switcher" aria-label={t("languages.uiLanguage")}>
      <span className="language-switcher-label">{t("languages.uiLanguage")}</span>
      <select aria-label={t("languages.uiLanguage")} value={locale} onChange={event => setLocale(event.target.value)}>
        {locales.map(item => (
          <option key={item.code} value={item.code} lang={item.code}>{item.name}</option>
        ))}
      </select>
    </section>
  );
}
