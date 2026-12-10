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
  const hasLoginSecret = Boolean(config.telegramBot?.hasLoginSecret);
  const [loginSecret, setLoginSecret] = useState("");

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
        {/* The client secret of the bot's Web Login: with it sign-in on phones goes through Telegram's page and back. */}
        <label className="admin-field-wide">
          <span>{t("admin.telegramLoginSecret")}</span>
          <input
            type="password"
            autoComplete="off"
            spellCheck="false"
            placeholder={hasLoginSecret ? t("admin.stripeKeySaved") : "Client Secret"}
            value={loginSecret}
            onChange={event => setLoginSecret(event.target.value)}
          />
        </label>
      </div>
      <div className="admin-actions">
        <button
          type="button"
          className="primary-button"
          disabled={!token.trim() && !loginSecret.trim()}
          onClick={() => onSave({
            ...(token.trim() ? { botToken: token.trim() } : {}),
            ...(loginSecret.trim() ? { loginSecret: loginSecret.trim() } : {})
          }).then(ok => {
            if (ok) {
              setToken("");
              setLoginSecret("");
            }
          })}
        >
          <Icon>smart_toy</Icon>
          {t("admin.saveGoogle")}
        </button>
      </div>
    </AdminCard>
  );
}
