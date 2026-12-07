import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

// One settings block in the admin: icon, title, a status line, the fields, and help text at the bottom.
// Long help is folded away so the fields stay in view on a phone.
export function AdminCard({ icon, title, status, tone = "", help, children, className = "" }) {
  const { t } = useI18n();
  const longHelp = typeof help === "string" && help.length > 160;

  return (
    <section className={`admin-card ${className}`.trim()}>
      <header className="admin-card-head">
        <span className="admin-card-icon" aria-hidden="true"><Icon>{icon}</Icon></span>
        <div>
          <h3>{title}</h3>
          {status ? <p className={`admin-card-status ${tone}`.trim()}>{status}</p> : null}
        </div>
      </header>
      {children}
      {help ? (
        longHelp ? (
          <details className="admin-card-help">
            <summary>{t("admin.moreHelp")}</summary>
            <p>{help}</p>
          </details>
        ) : (
          <p className="admin-card-note">{help}</p>
        )
      ) : null}
    </section>
  );
}

// A titled run of cards inside the Settings tab.
export function AdminGroup({ title, children }) {
  return (
    <div className="admin-group">
      <h2 className="admin-group-title">{title}</h2>
      {children}
    </div>
  );
}
