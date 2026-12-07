import { useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

// The Telegram bot that takes call requests in chat. The token is never sent back to the page:
// the field only replaces it (or, sent empty, switches the bot off).
export function TelegramBotSettings({ config, onSave }) {
  const { t } = useI18n();
  const hasToken = Boolean(config.telegramBot?.hasToken);
  const [token, setToken] = useState("");

  return (
    <div className="settings-section">
      <h3>{t("admin.telegramBotTitle")}</h3>
      <p className="settings-help-text">{t(hasToken ? "admin.telegramBotOn" : "admin.telegramBotOff")}</p>
      <div className="settings-form">
        <label>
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
      <p>{t("admin.telegramBotHelp")}</p>
    </div>
  );
}
