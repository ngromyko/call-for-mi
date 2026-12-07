import { useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { AdminCard } from "./AdminCard.jsx";

// The Telegram bot that takes call requests in chat. The token is never sent back to the page:
// the field only replaces it (or, sent empty, switches the bot off).
export function TelegramBotSettings({ config, onSave }) {
  const { t } = useI18n();
  const hasToken = Boolean(config.telegramBot?.hasToken);
  const [token, setToken] = useState("");

  return (
    <AdminCard
      icon="smart_toy"
      title={t("admin.telegramBotTitle")}
      status={t(hasToken ? "admin.telegramBotOn" : "admin.telegramBotOff")}
      tone={hasToken ? "ok" : ""}
      help={t("admin.telegramBotHelp")}
    >
      <div className="admin-fields">
        <label className="admin-field-wide">
          <span>{t("admin.telegramBotToken")}</span>
          <input
            type="password"
            autoComplete="off"
            spellCheck="false"
            placeholder={hasToken ? t("admin.stripeKeySaved") : "123456789:AA…"}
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
          onClick={() => onSave({ botToken: token.trim() }).then(ok => ok && setToken(""))}
        >
          <Icon>smart_toy</Icon>
          {t("admin.saveGoogle")}
        </button>
      </div>
    </AdminCard>
  );
}
