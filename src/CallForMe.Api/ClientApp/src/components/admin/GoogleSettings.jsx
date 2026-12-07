import { useEffect, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { AdminCard } from "./AdminCard.jsx";

// The Google OAuth client ID for "Sign in with Google". It is public, so it is shown in full.
export function GoogleSettings({ config, onSave }) {
  const { t } = useI18n();
  const saved = config.googleAuth?.clientId || "";
  const [clientId, setClientId] = useState(saved);

  useEffect(() => setClientId(saved), [saved]);

  return (
    <AdminCard
      icon="login"
      title={t("admin.googleTitle")}
      status={saved ? t("admin.googleOn") : t("admin.googleOff")}
      tone={saved ? "ok" : ""}
      help={t("admin.googleHelp", { origin: window.location.origin })}
    >
      <div className="admin-fields">
        <label className="admin-field-wide">
          <span>{t("admin.googleClientId")}</span>
          <input
            type="text"
            autoComplete="off"
            spellCheck="false"
            placeholder="1234567890-abc.apps.googleusercontent.com"
            value={clientId}
            onChange={event => setClientId(event.target.value)}
          />
        </label>
      </div>
      <div className="admin-actions">
        <button type="button" className="primary-button" onClick={() => onSave({ clientId: clientId.trim() })}>
          <Icon>login</Icon>
          {t("admin.saveGoogle")}
        </button>
      </div>
    </AdminCard>
  );
}
