import { useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient, errorText } from "../api/client.js";
import { callLanguageName, callLanguages, defaultUserLanguage, rememberUserLanguage, remoteLanguages } from "../data/languages.js";
import { callPrice, ownFreeCall } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { DictationButton } from "./DictationButton.jsx";
import { SearchScene } from "./SearchScene.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";

// "Find every place that rents out X in Y and call them": the AI searches the web, the user checks the list,
// and each place they keep gets an ordinary call with the same goal.
export function BatchCallFlow({ config, balance, onStart, onClose, onTopUp }) {
  const { locale, t } = useI18n();
  const [query, setQuery] = useState("");
  const [userLanguage, setUserLanguage] = useState(() => defaultUserLanguage(locale));
  const [remoteLanguage, setRemoteLanguage] = useState("auto");
  const [step, setStep] = useState("ask");
  const [found, setFound] = useState(null);
  const [goal, setGoal] = useState("");
  const [picked, setPicked] = useState([]);
  const [error, setError] = useState("");
  // "Find more": idle | busy | none (the last try brought nothing new).
  const [more, setMore] = useState("idle");
  const price = formatBalance(callPrice(config));

  async function search(event) {
    event.preventDefault();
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
        // The search says what to add (a city, a kind of shop) when it can.
        setError(result?.hint?.trim() || t("batch.nothingFound"));
        setStep("ask");
        return;
      }
      setFound(result);
      setGoal(result.goal || text);
      setPicked(result.places.map(place => place.phone));
      setStep("review");
    } catch (failure) {
      setError(errorText(failure, t) || t("batch.searchFailed"));
      setStep("ask");
    }
  }

  // One search brings at most 8 places; this asks for new ones and adds them, already ticked, under the others.
  async function findMore() {
    if (more === "busy" || !found) return;
    setMore("busy");
    setError("");
    const digits = phone => String(phone || "").replace(/\D/g, "");
    try {
      const result = await apiClient.placeSearch({
        query: query.trim(),
        userLanguage,
        skip: found.places.map(place => `${place.name}, ${place.phone}`)
      });
      const known = new Set(found.places.map(place => digits(place.phone)));
      const fresh = (result?.places || []).filter(place => {
        const key = digits(place.phone);
        if (!key || known.has(key)) return false;
        known.add(key);
        return true;
      });
      if (!fresh.length) {
        setMore("none");
        return;
      }
      setFound(current => ({ ...current, places: [...current.places, ...fresh] }));
      setPicked(current => [...current, ...fresh.map(place => place.phone)]);
      setMore("idle");
    } catch (failure) {
      setError(errorText(failure, t) || t("batch.searchFailed"));
      setMore("idle");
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

  // Every call pays its first minute when it starts, so the balance decides how many of the picked calls can begin.
  // Prices differ by country, so they are added up place by place.
  // The account's free first call pays for nothing at the start: the first of the picked calls takes it.
  const freeFirst = ownFreeCall(balance) > 0;
  const pickedPrices = (found?.places || []).filter(place => picked.includes(place.phone))
    .map((place, index) => (freeFirst && index === 0 ? 0 : callPrice(config, place.phone)));
  const totalPerMinute = pickedPrices.reduce((sum, value) => sum + value, 0);
  const available = Number(balance?.balance || 0);
  let canStart = 0;
  for (let index = 0, left = available; index < pickedPrices.length && left >= pickedPrices[index]; index += 1) {
    left -= pickedPrices[index];
    canStart += 1;
  }
  const short = picked.length > 0 && canStart < picked.length;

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
                <PlaceIcon place={place} />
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
          {more === "busy" ? [0, 1].map(index => (
            <li key={`more-${index}`} className="skeleton-card" aria-hidden="true">
              <span className="skeleton-check" />
              <span className="skeleton-lines"><i /><i /><i /></span>
            </li>
          )) : null}
        </ul>
        <button
          type="button"
          className="batch-more"
          onClick={findMore}
          disabled={more !== "idle" || step === "starting"}
        >
          <Icon className={more === "busy" ? "spinning-icon" : ""}>{more === "busy" ? "progress_activity" : more === "none" ? "search_off" : "add_circle"}</Icon>
          <span>{more === "busy" ? t("batch.findingMore") : more === "none" ? t("batch.noMore") : t("batch.findMore")}</span>
        </button>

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
          <span>{t("batch.price", { price, count: picked.length, total: formatBalance(totalPerMinute) })}</span>
        </div>
        {short ? (
          <div className="batch-balance-warning" role="status">
            <Icon>account_balance_wallet</Icon>
            <span>{canStart > 0
              ? t("batch.balanceSome", { balance: formatBalance(available), can: canStart, count: picked.length })
              : t("batch.balanceNone", { balance: formatBalance(available) })}</span>
            {onTopUp ? <button type="button" onClick={() => { onClose(); onTopUp(); }}>{t("trial.topUp")}</button> : null}
          </div>
        ) : null}
        <div className="modal-actions">
          <button type="button" className="secondary-button batch-back" onClick={() => { setMore("idle"); setStep("ask"); }} disabled={step === "starting"}>
            {t("batch.back")}
          </button>
          <button type="submit" className="primary-button" disabled={!picked.length || canStart === 0 || step === "starting"}>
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
          {/* The same microphone as the goal of a single call: live sound waves while it records. */}
          <DictationButton
            disabled={step === "searching"}
            onText={text => setQuery(current => (current ? `${current.trimEnd()} ${text}` : text))}
          />
        </div>
        <small className="field-hint">{t("batch.queryHint")}</small>
      </label>


      <div className="modal-actions">
        <button type="button" className="secondary-button" onClick={onClose}>{t("dialogs.cancel")}</button>
        <button type="submit" className="primary-button" disabled={step === "searching"}>
          <Icon className={step === "searching" ? "spinning-icon" : ""}>{step === "searching" ? "progress_activity" : "travel_explore"}</Icon>
          <span>{step === "searching" ? t("batch.searching") : t("batch.search")}</span>
        </button>
      </div>
      {step === "searching" ? <SearchScene /> : null}
    </form>
  );
}

// The site's own icon when the search found its website, else the first letter of the name on a tinted tile.
function PlaceIcon({ place }) {
  const [failed, setFailed] = useState(false);
  const letter = (place.name || "?").trim().charAt(0).toUpperCase();
  const hue = [...(place.name || "")].reduce((sum, ch) => sum + ch.charCodeAt(0), 0) % 360;
  return (
    <span className="place-icon" aria-hidden="true" style={{ "--place-hue": hue }}>
      {place.website && !failed
        ? <img src={`/api/place-icon?domain=${encodeURIComponent(place.website)}`} alt="" loading="lazy" onError={() => setFailed(true)} />
        : letter}
    </span>
  );
}
