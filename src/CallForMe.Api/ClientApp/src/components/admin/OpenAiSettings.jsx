import { useEffect, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { AdminCard } from "./AdminCard.jsx";

const PROVIDERS = {
  openai: { label: "OpenAI", keyHint: "sk-...", model: "gpt-6-luna" },
  anthropic: { label: "Claude (Anthropic)", keyHint: "sk-ant-...", model: "claude-haiku-5-5" }
};

export function OpenAiSettings({ config, onSave }) {
  const { t } = useI18n();
  const savedProvider = PROVIDERS[config.aiProvider] ? config.aiProvider : "openai";
  const [provider, setProvider] = useState(savedProvider);
  const [apiKey, setApiKey] = useState("");
  const [model, setModel] = useState(config.aiModel || PROVIDERS[savedProvider].model);

  useEffect(() => {
    setProvider(savedProvider);
    setModel(config.aiModel || PROVIDERS[savedProvider].model);
  }, [config.aiModel, savedProvider]);

  const changeProvider = next => {
    setProvider(next);
    setApiKey("");
    setModel(next === savedProvider && config.aiModel ? config.aiModel : PROVIDERS[next].model);
  };

  return (
    <AdminCard
      icon="psychology"
      title={t("admin.aiTitle")}
      status={config.hasAiKey ? t("admin.aiReady", { model: config.aiModel || t("admin.aiDefault") }) : t("admin.aiMissing")}
      tone={config.hasAiKey ? "ok" : "warn"}
      help={t("admin.openAiHelp")}
    >
      <div className="admin-fields">
        <label>
          <span>{t("admin.aiProvider")}</span>
          <select value={provider} onChange={event => changeProvider(event.target.value)}>
            {Object.entries(PROVIDERS).map(([id, item]) => <option key={id} value={id}>{item.label}</option>)}
          </select>
        </label>
        <label>
          <span>{t("admin.apiKey")}</span>
          <input type="password" placeholder={PROVIDERS[provider].keyHint} autoComplete="off" value={apiKey} onChange={event => setApiKey(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.model")}</span>
          <input type="text" autoComplete="off" value={model} onChange={event => setModel(event.target.value)} />
        </label>
      </div>
      <div className="admin-actions">
        <button type="button" className="primary-button" onClick={() => onSave({ provider, apiKey, model }, () => setApiKey(""))}>
          <Icon>key</Icon>
          {t("admin.saveOpenAi")}
        </button>
      </div>
    </AdminCard>
  );
}
