import { useI18n } from "../i18n/I18nContext.jsx";

export function Brand({ className = "" }) {
  const { t } = useI18n();

  return (
    <div className={`brand ${className}`.trim()}>
      <img className="brand-mark" src="/icon-192.png?v=3" alt="" width="54" height="54" />
      <div>
        <strong>Call for me</strong>
        <span>{t("app.assistant")}</span>
      </div>
    </div>
  );
}
