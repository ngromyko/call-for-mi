import { useEffect, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { AdminCard } from "./AdminCard.jsx";

// The Meta app for "Continue with Facebook". The App ID is public and shown in full; the App Secret is never
// sent back to the page: the field only replaces it, and left empty keeps the saved one.
export function FacebookSettings({ config, onSave }) {
  const { t } = useI18n();
  const facebook = config.facebookAuth || {};
  const saved = facebook.appId || "";
  const enabled = Boolean(facebook.enabled);
  const hasSecret = Boolean(facebook.hasAppSecret);
  const [appId, setAppId] = useState(saved);
  const [appSecret, setAppSecret] = useState("");

  useEffect(() => setAppId(saved), [saved]);

  return (
    <AdminCard
      icon="login"
      title={t("admin.facebookTitle")}
      status={enabled ? t("admin.facebookOn") : t("admin.facebookOff")}
      tone={enabled ? "ok" : ""}
      help={t("admin.facebookHelp", { origin: window.location.origin })}
    >
      <div className="admin-fields">
        <label>
          <span>{t("admin.facebookAppId")}</span>
          <input
            type="text"
            inputMode="numeric"
            autoComplete="off"
            spellCheck="false"
            placeholder="1857952342792112"
            value={appId}
            onChange={event => setAppId(event.target.value)}
          />
        </label>
        <label>
          <span>{t("admin.facebookAppSecret")}</span>
          <input
            type="password"
            autoComplete="off"
            spellCheck="false"
            placeholder={hasSecret ? t("admin.stripeKeySaved") : t("admin.facebookSecretMissing")}
            value={appSecret}
            onChange={event => setAppSecret(event.target.value)}
          />
        </label>
      </div>
      <div className="admin-actions">
        <button
          type="button"
          className="primary-button"
          onClick={() => onSave({ appId: appId.trim(), appSecret: appSecret.trim() }).then(ok => ok && setAppSecret(""))}
        >
          <Icon>login</Icon>
          {t("admin.saveGoogle")}
        </button>
      </div>
    </AdminCard>
  );
}
