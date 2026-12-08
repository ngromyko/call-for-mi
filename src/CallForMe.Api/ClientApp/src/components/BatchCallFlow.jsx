import { useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { callLanguageName, callLanguages, defaultUserLanguage, rememberUserLanguage, remoteLanguages } from "../data/languages.js";
import { callPrice } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { useSpeechInput } from "../hooks/useSpeechInput.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// "Find every place that rents out X in Y and call them": the AI searches the web, the user checks the list,
// and each place they keep gets an ordinary call with the same goal.
export function BatchCallFlow({ config, onStart, onClose }) {
  const { locale, t } = useI18n();
  const [query, setQuery] = useState("");
  const [userLanguage, setUserLanguage] = useState(() => defaultUserLanguage(locale));
  const [remoteLanguage, setRemoteLanguage] = useState("auto");
  const [step, setStep] = useState("ask");
  const [found, setFound] = useState(null);
  const [goal, setGoal] = useState("");
  const [picked, setPicked] = useState([]);
  const [error, setError] = useState("");
  const price = formatBalance(callPrice(config));
  const speech = useSpeechInput({
    language: userLanguage,
    onText: text => setQuery(current => (current ? `${current.trimEnd()} ${text}` : text))
  });

  async function search(event) {
    event.preventDefault();
    speech.stop();
    const text = query.trim();
    if (text.length < 10) {
      setError(t("batch.invalidQuery"));
      return;
    }

    setError("");
    setStep("searching");
    try {
      const result = await apiClient.placeSearch({ query: text, userLanguage });
      if (!result?.places?.length) {
        setError(t("batch.nothingFound"));
        setStep("ask");
        return;
      }
      setFound(result);
      setGoal(result.goal || text);
      setPicked(result.places.map(place => place.phone));
      setStep("review");
    } catch (failure) {
      setError(failure.message || t("batch.searchFailed"));
      setStep("ask");
    }
  }

  async function start(event) {
    event.preventDefault();
    const prompt = goal.trim();
    if (prompt.length < 10) {
      setError(t("newCall.invalidPrompt"));
      return;
    }

    setError("");
    setStep("starting");
    const places = found.places.filter(place => picked.includes(place.phone));
    const result = await onStart(places.map(place => ({
      phoneNumber: place.phone,
      displayName: place.name,
      prompt,
      userLanguage,
      language: remoteLanguage,
      autoPilot: true
    })));
    if (result.started > 0) {
      rememberUserLanguage(userLanguage);
      onClose();
      return;
    }
    setError(result.error || t("batch.startFailed"));
    setStep("review");
  }

  function toggle(phone) {
    setPicked(current => (current.includes(phone) ? current.filter(item => item !== phone) : [...current, phone]));
  }

  if (step === "review" || step === "starting") {
    return (
      <form className="batch-flow" noValidate onSubmit={start}>
        <div className="form-error-summary" hidden={!error}>{error}</div>
        <label>
          <span>{t("batch.goal")}</span>
          <textarea rows="3" value={goal} onChange={event => setGoal(event.target.value)} />
        </label>

        <div className="batch-list-heading">
          <strong>{t("batch.found", { count: found.places.length })}</strong>
          <span>{t("batch.checkList")}</span>
        </div>
        <ul className="batch-list">
          {found.places.map(place => (
            <li key={place.phone}>
              <label className="batch-place">
                <input type="checkbox" checked={picked.includes(place.phone)} onChange={() => toggle(place.phone)} />
                <span className="batch-check" aria-hidden="true"><Icon>check</Icon></span>
                <span className="batch-place-text">
                  <strong>{place.name}</strong>
                  <span className="batch-phone">{place.phone}</span>
                  {place.address || place.note ? <span>{[place.address, place.note].filter(Boolean).join(" · ")}</span> : null}
                </span>
              </label>
              {place.source ? (
                <a className="batch-source" href={place.source} target="_blank" rel="noopener noreferrer" aria-label={t("batch.source")}>
                  <Icon>open_in_new</Icon>
                </a>
              ) : null}
            </li>
          ))}
        </ul>

        {/* The call languages matter only once there is someone to call, so they come with the results. */}
        <label>
          <span>{t("newCall.remoteLanguage")}</span>
          <select value={remoteLanguage} onChange={event => setRemoteLanguage(event.target.value)}>
            {remoteLanguages.map(language => (
              <option key={language.code} value={language.code}>
                {language.labelKey ? t(language.labelKey) : language.name}
              </option>
            ))}
          </select>
        </label>

        <details className="lang-settings">
          <summary>
            <Icon>translate</Icon>
            <span>{t("newCall.langSummaryUser", { user: callLanguageName(userLanguage) })}</span>
            <em>{t("newCall.langChange")}</em>
          </summary>
          <label>
            <span>{t("newCall.userLanguage")}</span>
            <select value={userLanguage} onChange={event => setUserLanguage(event.target.value)}>
              {callLanguages.map(language => <option key={language.code} value={language.code}>{language.name}</option>)}
            </select>
          </label>
        </details>

        <div className="call-price-note">
          <Icon>payments</Icon>
          <span>{t("batch.price", { price, count: picked.length })}</span>
        </div>
        <div className="modal-actions">
          <button type="button" className="secondary-button batch-back" onClick={() => setStep("ask")} disabled={step === "starting"}>
            {t("batch.back")}
          </button>
          <button type="submit" className="primary-button" disabled={!picked.length || step === "starting"}>
            <Icon>call</Icon>
            <span>{step === "starting" ? t("batch.starting") : t("batch.start", { count: picked.length })}</span>
          </button>
        </div>
      </form>
    );
  }

  return (
    <form className="batch-flow" noValidate onSubmit={search}>
      <div className="form-error-summary" hidden={!error}>{error}</div>
      <label>
        <span>{t("batch.query")}</span>
        <div className="voice-field">
          <textarea
            name="query"
            rows="4"
            placeholder={t("batch.queryPlaceholder")}
            value={query}
            disabled={step === "searching"}
            onChange={event => setQuery(event.target.value)}
          />
          {speech.supported ? (
            <button
              type="button"
              className={`voice-button ${speech.listening ? "listening" : ""}`}
              onClick={speech.toggle}
              aria-pressed={speech.listening}
              aria-label={speech.listening ? t("batch.voiceStop") : t("batch.voiceStart")}
            >
              <Icon>{speech.listening ? "stop" : "mic"}</Icon>
            </button>
          ) : null}
        </div>
        <small className="field-hint">{speech.listening ? t("batch.listening") : t("batch.queryHint")}</small>
      </label>


      <div className="modal-actions">
        <button type="button" className="secondary-button" onClick={onClose}>{t("dialogs.cancel")}</button>
        <button type="submit" className="primary-button" disabled={step === "searching"}>
          <Icon>{step === "searching" ? "progress_activity" : "travel_explore"}</Icon>
          <span>{step === "searching" ? t("batch.searching") : t("batch.search")}</span>
        </button>
      </div>
    </form>
  );
}
