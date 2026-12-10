import { useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { AdminCard } from "./AdminCard.jsx";

// Meta Conversions API: the server reports sign-ups and top-ups of visitors who allowed ad cookies. The pixel id is
// public and fixed in the site's settings; the access token is never sent back to the page, the field only replaces it.
export function MetaConversionsSettings({ config, onSave }) {
  const { t } = useI18n();
  const meta = config.metaConversions || {};
  const enabled = Boolean(meta.hasAccessToken && meta.pixelId);
  const [token, setToken] = useState("");

  return (
    <AdminCard
      icon="ads_click"
      title={t("admin.metaTitle")}
      status={enabled ? t("admin.metaOn", { pixel: meta.pixelId }) : t("admin.metaOff")}
      tone={enabled ? "ok" : ""}
      help={t("admin.metaHelp")}
    >
      <div className="admin-fields">
        <label>
          <span>{t("admin.metaToken")}</span>
          <input
            type="password"
            autoComplete="off"
            spellCheck="false"
            placeholder={meta.hasAccessToken ? t("admin.stripeKeySaved") : t("admin.facebookSecretMissing")}
            value={token}
            onChange={event => setToken(event.target.value)}
          />
        </label>
      </div>
      <div className="admin-actions">
        <button
          type="button"
          className="primary-button"
          disabled={!token.trim()}
          onClick={() => onSave({ accessToken: token.trim() }).then(ok => ok && setToken(""))}
        >
          <Icon>save</Icon>
          {t("admin.saveGoogle")}
        </button>
      </div>
    </AdminCard>
  );
}
