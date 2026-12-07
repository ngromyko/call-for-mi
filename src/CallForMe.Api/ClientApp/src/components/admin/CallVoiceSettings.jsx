import { useEffect, useMemo, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { AdminCard } from "./AdminCard.jsx";
import { GeminiVoiceGallery } from "./GeminiVoiceGallery.jsx";
import { TtsVoicePanel } from "./VoiceSettings.jsx";

const ENGINES = {
  ConversationRelay: { icon: "graphic_eq", name: "admin.engineRelayName", text: "admin.engineRelayText" },
  GeminiLive: { icon: "auto_awesome", name: "admin.engineGeminiName", text: "admin.engineGeminiText" }
};

function sameVoices(a, b) {
  const left = Object.entries(a || {}).sort().join("|");
  const right = Object.entries(b || {}).sort().join("|");
  return left === right;
}

// Everything about how a call sounds, in one card: which engine runs new calls, then the settings of the chosen
// engine (the TTS voice for ConversationRelay; key, model and voices for Gemini Live), the other engine folded away.
// The Gemini key is never sent back to the page: the field only replaces it, and an empty field keeps the saved one.
export function CallVoiceSettings({ config, onSaveVoice, onSaveCallEngine }) {
  const { t } = useI18n();
  const saved = config.callEngine || {};
  const savedEngine = saved.engine || "ConversationRelay";
  const savedByLanguage = useMemo(() => saved.geminiVoicesByLanguage || {}, [saved.geminiVoicesByLanguage]);
  const [engine, setEngine] = useState(savedEngine);
  const [apiKey, setApiKey] = useState("");
  const [model, setModel] = useState(saved.geminiModel || "");
  const [voice, setVoice] = useState(saved.geminiVoice || "");
  const [byLanguage, setByLanguage] = useState(savedByLanguage);

  useEffect(() => {
    setEngine(savedEngine);
    setModel(saved.geminiModel || "");
    setVoice(saved.geminiVoice || "");
    setByLanguage(savedByLanguage);
  }, [savedEngine, saved.geminiModel, saved.geminiVoice, savedByLanguage]);

  const effective = saved.effectiveEngine || savedEngine;
  const needsKey = engine === "GeminiLive" && !saved.hasGeminiKey && !apiKey.trim();
  const geminiDirty = Boolean(apiKey.trim())
    || model !== (saved.geminiModel || "")
    || voice !== (saved.geminiVoice || "")
    || !sameVoices(byLanguage, savedByLanguage);

  const save = () => onSaveCallEngine({
    engine,
    geminiApiKey: apiKey.trim(),
    geminiModel: model.trim(),
    geminiVoice: voice,
    geminiVoicesByLanguage: byLanguage
  }).then(ok => ok && setApiKey(""));

  const relayPanel = <TtsVoicePanel config={config} onSave={onSaveVoice} />;
  const geminiPanel = (
    <div className="engine-panel-body">
      <div className="admin-fields">
        <label>
          <span>{t("admin.geminiApiKey")}</span>
          <input
            type="password"
            autoComplete="off"
            spellCheck="false"
            placeholder={saved.hasGeminiKey ? t("admin.stripeKeySaved") : "AIza…"}
            value={apiKey}
            onChange={event => setApiKey(event.target.value)}
          />
        </label>
        <label>
          <span>{t("admin.geminiModel")}</span>
          <input type="text" autoComplete="off" spellCheck="false" value={model} onChange={event => setModel(event.target.value)} />
        </label>
      </div>
      <h5 className="engine-subtitle">{t("admin.geminiVoicesTitle")}</h5>
      <GeminiVoiceGallery voice={voice} byLanguage={byLanguage} onChangeVoice={setVoice} onChangeByLanguage={setByLanguage} />
      <div className="admin-actions">
        {geminiDirty ? <span className="admin-unsaved">{t("admin.unsavedChanges")}</span> : null}
        <button type="button" className="primary-button" disabled={needsKey} onClick={save}>
          <Icon>settings_voice</Icon>
          {t("admin.saveGemini")}
        </button>
      </div>
    </div>
  );

  const other = engine === "GeminiLive" ? "ConversationRelay" : "GeminiLive";

  return (
    <AdminCard
      icon="record_voice_over"
      title={t("admin.callEngineTitle")}
      status={t(effective === "GeminiLive" ? "admin.callEngineGeminiOn" : "admin.callEngineRelayOn")}
      tone="ok"
      help={t("admin.callEngineHelp")}
      className="call-voice-card"
    >
      <div className="engine-choice" role="radiogroup" aria-label={t("admin.callEngineTitle")}>
        {Object.entries(ENGINES).map(([id, item]) => (
          <label key={id} className={`engine-option ${engine === id ? "selected" : ""}`.trim()}>
            <input type="radio" name="call-engine" value={id} checked={engine === id} onChange={() => setEngine(id)} />
            <span className="engine-option-icon" aria-hidden="true"><Icon>{item.icon}</Icon></span>
            <span className="engine-option-body">
              <span className="engine-option-name">
                {t(item.name)}
                {effective === id ? <em className="engine-live">{t("admin.engineActive")}</em> : null}
              </span>
              <span className="engine-option-text">{t(item.text)}</span>
            </span>
          </label>
        ))}
      </div>

      {engine !== savedEngine ? (
        <div className="engine-switch">
          <p>{needsKey ? t("admin.engineNeedsKey") : t("admin.engineSwitchHint")}</p>
          <button type="button" className="primary-button" disabled={needsKey} onClick={save}>
            <Icon>swap_horiz</Icon>
            {t("admin.engineSwitch", { engine: t(ENGINES[engine].name) })}
          </button>
        </div>
      ) : null}

      <div className="engine-panel">
        <h4>
          {t(engine === "GeminiLive" ? "admin.geminiSettingsTitle" : "admin.relaySettingsTitle")}
        </h4>
        {engine === "GeminiLive" ? geminiPanel : relayPanel}
      </div>

      <details className="engine-other">
        <summary>{t("admin.otherEngineSettings", { engine: t(ENGINES[other].name) })}</summary>
        <p className="admin-card-note">{t(other === "GeminiLive" ? "admin.geminiSettingsHint" : "admin.relaySettingsHint")}</p>
        {other === "GeminiLive" ? geminiPanel : relayPanel}
      </details>
    </AdminCard>
  );
}
