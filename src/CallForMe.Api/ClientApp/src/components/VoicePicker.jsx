import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// A row in the account tab: the voice the assistant speaks with on this user's calls.
export function VoicePicker({ voices }) {
  const { t } = useI18n();
  const [voice, setVoice] = useState("");
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    apiClient.accountVoice().then(result => setVoice(result.voice || "")).catch(() => {});
  }, []);

  const choose = async next => {
    const previous = voice;
    setVoice(next);
    setBusy(true);
    setSaved(false);
    try {
      await apiClient.saveAccountVoice(next);
      setSaved(true);
    } catch {
      setVoice(previous);
    } finally {
      setBusy(false);
    }
  };

  // A voice the admin has since taken off the list plays as the default one.
  const value = voices.some(item => item.id === voice) ? voice : "";

  return (
    <label className="acct-row">
      <Icon>record_voice_over</Icon>
      <span>
        {t("account.voice")}
        <small>{saved ? t("account.voiceSaved") : t("account.voiceHint")}</small>
      </span>
      <select className="acct-select" value={value} disabled={busy} onChange={event => choose(event.target.value)}>
        <option value="">{t("account.voiceDefault")}</option>
        {voices.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select>
    </label>
  );
}
