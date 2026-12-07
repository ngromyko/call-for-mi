import { useEffect, useRef, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

// The 30 prebuilt Gemini voices in Google's order, with Google's gender and style word for each.
export const GEMINI_VOICES = [
  ["Zephyr", "F", "Bright"], ["Puck", "M", "Upbeat"], ["Charon", "M", "Informative"], ["Kore", "F", "Firm"],
  ["Fenrir", "M", "Excitable"], ["Leda", "F", "Youthful"], ["Orus", "M", "Firm"], ["Aoede", "F", "Breezy"],
  ["Callirrhoe", "F", "Easy-going"], ["Autonoe", "F", "Bright"], ["Enceladus", "M", "Breathy"], ["Iapetus", "M", "Clear"],
  ["Umbriel", "M", "Easy-going"], ["Algieba", "M", "Smooth"], ["Despina", "F", "Smooth"], ["Erinome", "F", "Clear"],
  ["Algenib", "M", "Gravelly"], ["Rasalgethi", "M", "Informative"], ["Laomedeia", "F", "Upbeat"], ["Achernar", "F", "Soft"],
  ["Alnilam", "M", "Firm"], ["Schedar", "M", "Even"], ["Gacrux", "F", "Mature"], ["Pulcherrima", "F", "Forward"],
  ["Achird", "M", "Friendly"], ["Zubenelgenubi", "M", "Casual"], ["Vindemiatrix", "F", "Gentle"], ["Sadachbia", "M", "Lively"],
  ["Sadaltager", "M", "Knowledgeable"], ["Sulafat", "F", "Warm"]
].map(([name, gender, style]) => ({ name, gender, style }));

export const DEFAULT_GEMINI_VOICE = "Kore";

// Languages the admin can give a voice of their own (native names, the same in every interface language).
export const VOICE_LANGUAGES = [
  ["ru", "Русский"], ["pl", "Polski"], ["uk", "Українська"], ["de", "Deutsch"], ["en", "English"], ["cs", "Čeština"]
];

// Google's own demo of each voice, played straight from the Text-to-Speech docs, which moved to docs.cloud.google.com
// (the old cloud.google.com/static address answers 404). Aoede's file is spelled "aoeda".
function sampleUrl(name) {
  const file = name === "Aoede" ? "aoeda" : name.toLowerCase();
  return `https://docs.cloud.google.com/static/text-to-speech/docs/audio/chirp3-hd-${file}.wav`;
}

const COLLAPSED_COUNT = 10;

// Pick a voice for the target the admin has chosen (every call, or one language), hearing Google's samples first.
export function GeminiVoiceGallery({ voice, byLanguage, onChangeVoice, onChangeByLanguage }) {
  const { t } = useI18n();
  const [target, setTarget] = useState("");
  const [gender, setGender] = useState("");
  const [showAll, setShowAll] = useState(false);
  const [playing, setPlaying] = useState("");
  const [failed, setFailed] = useState("");
  const audioRef = useRef(null);

  useEffect(() => () => audioRef.current?.pause(), []);

  const defaultVoice = voice || DEFAULT_GEMINI_VOICE;
  const current = target ? byLanguage[target] || "" : voice;
  const effective = target ? byLanguage[target] || defaultVoice : defaultVoice;

  function togglePlay(name) {
    audioRef.current?.pause();
    if (playing === name) {
      setPlaying("");
      return;
    }
    const audio = new Audio(sampleUrl(name));
    audioRef.current = audio;
    audio.onended = () => setPlaying(value => (value === name ? "" : value));
    setFailed("");
    setPlaying(name);
    audio.play().catch(() => {
      setPlaying(value => (value === name ? "" : value));
      setFailed(name);
    });
  }

  function choose(name) {
    if (!target) {
      onChangeVoice(name === DEFAULT_GEMINI_VOICE && !voice ? "" : name);
      return;
    }
    onChangeByLanguage({ ...byLanguage, [target]: name });
  }

  function reset() {
    if (!target) {
      onChangeVoice("");
      return;
    }
    const next = { ...byLanguage };
    delete next[target];
    onChangeByLanguage(next);
  }

  // Languages that use a voice, shown on its card: "RU PL".
  function usedBy(name) {
    const codes = VOICE_LANGUAGES.filter(([code]) => (byLanguage[code] || defaultVoice) === name).map(([code]) => code.toUpperCase());
    return codes;
  }

  const filtered = GEMINI_VOICES.filter(item => !gender || item.gender === gender);
  const shown = showAll || gender
    ? filtered
    : filtered.filter((item, index) => index < COLLAPSED_COUNT || item.name === effective);

  const targets = [["", t("admin.geminiTargetDefault")], ...VOICE_LANGUAGES];

  return (
    <div className="gemini-voices">
      <div className="gemini-targets" role="radiogroup" aria-label={t("admin.geminiTargetLabel")}>
        <span className="gemini-targets-label">{t("admin.geminiTargetLabel")}</span>
        <div className="gemini-target-list">
          {targets.map(([code, label]) => {
            const assigned = code ? byLanguage[code] : voice;
            return (
              <button
                key={code || "default"}
                type="button"
                role="radio"
                aria-checked={target === code}
                className={`gemini-target ${target === code ? "active" : ""} ${assigned ? "set" : ""}`.trim()}
                onClick={() => setTarget(code)}
              >
                <span>{label}</span>
                <strong>{assigned || (code ? t("admin.geminiAsDefault") : DEFAULT_GEMINI_VOICE)}</strong>
              </button>
            );
          })}
        </div>
        <p className="gemini-target-summary">
          {target
            ? t("admin.geminiTargetLanguageNow", { language: VOICE_LANGUAGES.find(([code]) => code === target)?.[1], voice: effective })
            : t("admin.geminiTargetDefaultNow", { voice: defaultVoice })}
          {current ? (
            <button type="button" className="text-button" onClick={reset}>
              {target ? t("admin.geminiResetLanguage") : t("admin.geminiResetDefault", { voice: DEFAULT_GEMINI_VOICE })}
            </button>
          ) : null}
        </p>
      </div>

      <div className="segmented gemini-filter" role="radiogroup" aria-label={t("admin.geminiFilterLabel")}>
        {[["", t("admin.geminiFilterAll")], ["F", t("admin.geminiFilterFemale")], ["M", t("admin.geminiFilterMale")]].map(([id, label]) => (
          <button key={id || "all"} type="button" role="radio" aria-checked={gender === id} className={gender === id ? "active" : ""} onClick={() => setGender(id)}>
            {label}
          </button>
        ))}
      </div>

      <ul className="gemini-voice-grid">
        {shown.map(item => {
          const selected = item.name === effective;
          const languages = usedBy(item.name);
          return (
            <li key={item.name} className={`gemini-voice-card ${selected ? "selected" : ""}`.trim()}>
              <div className="gemini-voice-info">
                <strong>{item.name}</strong>
                <span>
                  <abbr title={t(item.gender === "F" ? "admin.genderFemale" : "admin.genderMale")}>
                    {t(item.gender === "F" ? "admin.genderF" : "admin.genderM")}
                  </abbr>
                  {", "}
                  {t(`admin.geminiStyles.${item.style}`)}
                </span>
                {languages.length ? <small>{languages.join(" ")}</small> : null}
                {failed === item.name ? <small className="voice-error">{t("admin.geminiPlayFailed")}</small> : null}
              </div>
              <div className="gemini-voice-actions">
                <button
                  type="button"
                  className={`gemini-play ${playing === item.name ? "playing" : ""}`.trim()}
                  aria-label={playing === item.name ? t("admin.geminiStop") : t("admin.geminiPlay", { voice: item.name })}
                  title={playing === item.name ? t("admin.geminiStop") : t("admin.geminiPlay", { voice: item.name })}
                  onClick={() => togglePlay(item.name)}
                >
                  <Icon>{playing === item.name ? "stop" : "play_arrow"}</Icon>
                </button>
                <button
                  type="button"
                  className={`gemini-choose ${selected ? "chosen" : ""}`.trim()}
                  aria-pressed={selected}
                  onClick={() => choose(item.name)}
                >
                  {selected ? <Icon>check</Icon> : null}
                  {selected ? t("admin.geminiChosen") : t("admin.geminiChoose")}
                </button>
              </div>
            </li>
          );
        })}
      </ul>

      {!gender && filtered.length > COLLAPSED_COUNT ? (
        <button type="button" className="secondary-button gemini-more" onClick={() => setShowAll(value => !value)}>
          <Icon>{showAll ? "expand_less" : "expand_more"}</Icon>
          {showAll ? t("admin.geminiShowLess") : t("admin.geminiShowAll", { count: GEMINI_VOICES.length })}
        </button>
      ) : null}
      <p className="admin-card-note">{t("admin.geminiSamplesNote")}</p>
    </div>
  );
}
