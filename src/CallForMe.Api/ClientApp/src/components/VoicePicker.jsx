import { useEffect, useRef, useState } from "react";
import { Dialog, Icon, useLingering } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// A row in the account tab: the voice the assistant speaks with on this user's calls.
// It opens a sheet where each voice can be heard before it is saved.
// The voices for the site language: native speakers of it, plus any voice the admin set for every language.
// A voice of another language speaks only that language on calls, so it is not offered here.
function voicesFor(voices, locale) {
  const own = voices.filter(item => !item.language || item.language.split("-")[0] === locale);
  return own.some(item => item.language) ? own : voices.filter(item => !item.language || item.language.startsWith("en"));
}

export function VoicePicker({ voices: all, preview }) {
  const { t, locale } = useI18n();
  const voices = voicesFor(all, locale);
  const [voice, setVoice] = useState("");
  const [open, setOpen] = useState(false);
  const [saved, setSaved] = useState(false);
  const sheetPresent = useLingering(open);

  useEffect(() => {
    apiClient.accountVoice().then(result => setVoice(result.voice || "")).catch(() => {});
  }, []);

  // A voice the admin has since taken off the list, or one of another language, shows as the default one.
  const value = voices.some(item => item.id === voice) ? voice : "";
  const current = voices.find(item => item.id === value);

  return (
    <>
      <button type="button" className="acct-row acct-row-link" onClick={() => setOpen(true)}>
        <Icon>record_voice_over</Icon>
        <span>
          {t("account.voice")}
          <small>{saved ? t("account.voiceSaved") : t("account.voiceHint")}</small>
        </span>
        <span className="voice-current">{current ? current.name : t("account.voiceDefault")}</span>
        <Icon className="voice-chevron">chevron_right</Icon>
      </button>
      {sheetPresent ? (
        <VoiceSheet
          open={open}
          voices={voices}
          preview={preview}
          initial={value}
          onClose={() => setOpen(false)}
          onSaved={next => {
            setVoice(next);
            setSaved(true);
            setOpen(false);
          }}
        />
      ) : null}
    </>
  );
}

function VoiceSheet({ open, voices, preview, initial, onClose, onSaved }) {
  const { t, locale } = useI18n();
  const [selected, setSelected] = useState(initial);
  const [playing, setPlaying] = useState(null);
  const [loading, setLoading] = useState(null);
  const [failed, setFailed] = useState(null);
  const [busy, setBusy] = useState(false);
  const audioRef = useRef(null);

  useEffect(() => () => audioRef.current?.pause(), []);

  // Gemini voices get a short "female, calm" line; their names alone say nothing.
  const hintFor = id => {
    const key = `account.voiceHints.${id}`;
    const text = t(key);
    return text && text !== key ? text : "";
  };
  const options = [
    { id: "", name: t("account.voiceDefault"), hint: t("account.voiceStandardHint") },
    ...voices.map(item => ({ ...item, hint: item.hint || hintFor(item.id) }))
  ];

  const stop = () => {
    audioRef.current?.pause();
    audioRef.current = null;
    setPlaying(null);
    setLoading(null);
  };

  const play = id => {
    if (playing === id || loading === id) {
      stop();
      return;
    }

    stop();
    setFailed(null);
    setLoading(id);
    const audio = new Audio(`/api/voices/preview?voice=${encodeURIComponent(id)}&lang=${encodeURIComponent(locale)}`);
    audioRef.current = audio;
    audio.addEventListener("playing", () => {
      if (audioRef.current !== audio) return;
      setLoading(null);
      setPlaying(id);
    });
    audio.addEventListener("ended", () => {
      if (audioRef.current === audio) stop();
    });
    audio.addEventListener("error", () => {
      if (audioRef.current !== audio) return;
      stop();
      setFailed(id);
    });
    audio.play().catch(() => {
      if (audioRef.current !== audio) return;
      stop();
      setFailed(id);
    });
  };

  const save = async () => {
    setBusy(true);
    try {
      await apiClient.saveAccountVoice(selected);
      stop();
      onSaved(selected);
    } catch {
      setBusy(false);
    }
  };

  const close = () => {
    stop();
    onClose();
  };

  return (
    <Dialog open={open} className="modal small-modal" onCancel={close}>
      <form method="dialog" className="modal-card voice-sheet" onSubmit={event => {
        event.preventDefault();
        save();
      }}>
        <div className="modal-header">
          <div>
            <h2>{t("account.voice")}</h2>
            {preview ? <p>{t("account.voiceIntro")}</p> : null}
          </div>
          <button type="button" className="icon-button" onClick={close} aria-label={t("dialogs.close")}>
            <Icon>close</Icon>
          </button>
        </div>

        <div className="voice-list" role="radiogroup" aria-label={t("account.voice")}>
          {options.map(item => {
            const active = selected === item.id;
            const isPlaying = playing === item.id;
            const isLoading = loading === item.id;
            return (
              <div key={item.id || "standard"} className={`voice-option${active ? " active" : ""}${isPlaying ? " playing" : ""}`}>
                <label>
                  <input type="radio" name="voice" checked={active} onChange={() => setSelected(item.id)} />
                  <span className="voice-avatar" aria-hidden="true">
                    {isPlaying ? <span className="voice-bars"><i /><i /><i /><i /></span> : (item.name || "?").slice(0, 1).toUpperCase()}
                  </span>
                  <span className="voice-name">
                    {item.name}
                    {failed === item.id ? <small className="voice-error">{t("account.voicePreviewError")}</small>
                      : item.hint ? <small>{item.hint}</small> : null}
                  </span>
                  {active ? <Icon className="voice-check">check_circle</Icon> : null}
                </label>
                {preview ? (
                  <button
                    type="button"
                    className="voice-play"
                    onClick={() => play(item.id)}
                    aria-label={isPlaying || isLoading ? t("account.voiceStop") : `${t("account.voicePlay")}: ${item.name}`}
                    title={isPlaying || isLoading ? t("account.voiceStop") : t("account.voicePlay")}
                  >
                    {isLoading ? <span className="voice-spinner" /> : <Icon>{isPlaying ? "stop" : "play_arrow"}</Icon>}
                  </button>
                ) : null}
              </div>
            );
          })}
        </div>

        <div className="modal-actions">
          <button type="button" className="secondary-button" onClick={close}>{t("account.voiceCancel")}</button>
          <button type="submit" className="primary-button" disabled={busy || selected === initial}>{t("account.voiceSave")}</button>
        </div>
      </form>
    </Dialog>
  );
}
