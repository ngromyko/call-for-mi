import { Segmented } from "./Segmented.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";

export function LanguageSwitcher() {
  const { locale, locales, setLocale, t } = useI18n();

  return (
    <section className="language-switcher" aria-label={t("languages.uiLanguage")}>
      <span className="language-switcher-label">{t("languages.uiLanguage")}</span>
      <Segmented
        label={t("languages.uiLanguage")}
        value={locale}
        options={locales.map(item => ({ value: item.code, label: item.name }))}
        onChange={setLocale}
      />
    </section>
  );
}
