import { useEffect, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

// Voices Twilio plays itself during a call; no separate account with the provider is needed.
const PROVIDERS = {
  "": { label: "twilioDefault", placeholder: "" },
  ElevenLabs: { label: "ElevenLabs", placeholder: "UgBBYS2sOqTuMpoF3BR0" },
  Google: { label: "Google", placeholder: "pl-PL-Chirp3-HD-Aoede" },
  Amazon: { label: "Amazon Polly", placeholder: "Ola-Neural" }
};

// One voice per line: "Name = VoiceID" (a bare ID is named after itself).
function parseList(text) {
  return text.split("\n")
    .map(line => line.trim())
    .filter(Boolean)
    .map(line => {
      const at = line.lastIndexOf("=");
      return at < 0
        ? { name: "", id: line }
        : { name: line.slice(0, at).trim(), id: line.slice(at + 1).trim() };
    });
}

function listText(voices) {
  return (voices || []).map(item => `${item.name} = ${item.id}`).join("\n");
}

// The text-to-speech voice Twilio speaks with. Used only by the ConversationRelay engine;
// it sits inside the call engine card (CallVoiceSettings), not as a card of its own.
export function TtsVoicePanel({ config, onSave }) {
  const { t } = useI18n();
  const savedProvider = PROVIDERS[config.ttsProvider] ? config.ttsProvider || "" : "";
  const [provider, setProvider] = useState(savedProvider);
  const [voice, setVoice] = useState(config.voice || "");
  const savedList = listText(config.voices);
  const [list, setList] = useState(savedList);

  useEffect(() => {
    setProvider(savedProvider);
    setVoice(config.voice || "");
    setList(savedList);
  }, [savedProvider, config.voice, savedList]);

  const changeProvider = next => {
    setProvider(next);
    setVoice(next === savedProvider ? config.voice || "" : "");
  };

  return (
    <div className="engine-panel-body">
      <div className="admin-fields">
        <label>
          <span>{t("admin.voiceProvider")}</span>
          <select value={provider} onChange={event => changeProvider(event.target.value)}>
            {Object.entries(PROVIDERS).map(([id, item]) => (
              <option key={id || "default"} value={id}>{id ? item.label : t("admin.voiceTwilioDefault")}</option>
            ))}
          </select>
        </label>
        {provider ? (
          <label>
            <span>{t("admin.voiceId")}</span>
            <input
              type="text"
              autoComplete="off"
              spellCheck="false"
              placeholder={PROVIDERS[provider].placeholder}
              value={voice}
              onChange={event => setVoice(event.target.value)}
            />
          </label>
        ) : null}
        {provider === "ElevenLabs" ? (
          <label className="admin-field-wide">
            <span>{t("admin.userVoices")}</span>
            <textarea
              rows={4}
              spellCheck="false"
              placeholder={"Anna = UgBBYS2sOqTuMpoF3BR0\nMarek = ..."}
              value={list}
              onChange={event => setList(event.target.value)}
            />
            <small>{t("admin.userVoicesHint")}</small>
          </label>
        ) : null}
      </div>
      <p className="admin-card-note">
        {provider === "ElevenLabs" ? t("admin.voiceHelpElevenLabs") : provider ? t("admin.voiceHelpOther") : t("admin.voiceHelpDefault")}
      </p>
      <div className="admin-actions">
        <button
          type="button"
          className="primary-button"
          onClick={() => onSave({ ttsProvider: provider, voice: voice.trim(), voices: provider === "ElevenLabs" ? parseList(list) : [] })}
        >
          <Icon>record_voice_over</Icon>
          {t("admin.saveVoice")}
        </button>
      </div>
    </div>
  );
}
