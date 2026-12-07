import { useEffect, useRef, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

const ENGINES = ["ConversationRelay", "GeminiLive"];

// Which engine carries the voice of new calls. The Gemini key is never sent back to the page:
// the field only replaces it, and an empty field keeps the saved one.
export function CallEngineSettings({ config, onSave }) {
  const { t } = useI18n();
  const saved = config.callEngine || {};
  const [engine, setEngine] = useState(saved.engine || "ConversationRelay");
  const [apiKey, setApiKey] = useState("");
  const [model, setModel] = useState(saved.geminiModel || "");
  const [voice, setVoice] = useState(saved.geminiVoice || "");

  useEffect(() => {
    setEngine(saved.engine || "ConversationRelay");
    setModel(saved.geminiModel || "");
    setVoice(saved.geminiVoice || "");
  }, [saved.engine, saved.geminiModel, saved.geminiVoice]);

  // Hear a voice as the other side of a call will: the server asks Gemini for one phrase and returns it at phone quality.
  const [sampleLang, setSampleLang] = useState("ru-RU");
  const [sampleState, setSampleState] = useState("");
  const audioRef = useRef(null);
  const sampleVoice = voice || "Kore";
  async function playSample() {
    setSampleState("loading");
    try {
      const response = await fetch(`/api/admin/gemini-voice-sample?voice=${encodeURIComponent(sampleVoice)}&lang=${encodeURIComponent(sampleLang)}`, { credentials: "same-origin" });
      if (!response.ok) throw new Error(String(response.status));
      const url = URL.createObjectURL(await response.blob());
      audioRef.current?.pause();
      const audio = new Audio(url);
      audioRef.current = audio;
      audio.onended = () => { URL.revokeObjectURL(url); setSampleState(""); };
      await audio.play();
      setSampleState("playing");
    } catch {
      setSampleState("error");
    }
  }

  const needsKey = engine === "GeminiLive" && !saved.hasGeminiKey && !apiKey.trim();
  const status = saved.effectiveEngine === "GeminiLive" ? "admin.callEngineGeminiOn" : "admin.callEngineRelayOn";

  return (
    <div className="settings-section">
      <h3>{t("admin.callEngineTitle")}</h3>
      <p className="settings-help-text">{t(status)}</p>
      <div className="settings-form">
        <label>
          <span>{t("admin.callEngine")}</span>
          <select value={engine} onChange={event => setEngine(event.target.value)}>
            {ENGINES.map(id => <option key={id} value={id}>{t(`admin.callEngine${id}`)}</option>)}
          </select>
        </label>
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
        <label>
          <span>{t("admin.geminiVoice")}</span>
          <select value={voice} onChange={event => setVoice(event.target.value)}>
            <option value="">{t("admin.geminiVoiceAuto")}</option>
            {(saved.geminiVoices || []).map(name => <option key={name} value={name}>{name}</option>)}
          </select>
        </label>
        {saved.hasGeminiKey ? (
          <div className="gemini-voice-sample">
            <select value={sampleLang} onChange={event => setSampleLang(event.target.value)} aria-label={t("admin.geminiSampleLanguage")}>
              <option value="ru-RU">Русский</option>
              <option value="pl-PL">Polski</option>
              <option value="en-US">English</option>
            </select>
            <button type="button" className="secondary-button" disabled={sampleState === "loading"} onClick={playSample}>
              <Icon>{sampleState === "loading" ? "hourglass_top" : "play_arrow"}</Icon>
              {t("admin.geminiSample", { voice: sampleVoice })}
            </button>
            {sampleState === "error" ? <small className="voice-error">{t("account.voicePreviewError")}</small> : null}
          </div>
        ) : null}
        <button
          type="button"
          className="primary-button"
          disabled={needsKey}
          onClick={() => onSave({ engine, geminiApiKey: apiKey.trim(), geminiModel: model.trim(), geminiVoice: voice })
            .then(ok => ok && setApiKey(""))}
        >
          <Icon>settings_voice</Icon>
          {t("admin.saveGoogle")}
        </button>
      </div>
      <p>{t("admin.callEngineHelp")}</p>
    </div>
  );
}
