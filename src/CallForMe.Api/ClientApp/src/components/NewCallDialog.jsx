import { useEffect, useState } from "react";
import { BatchCallFlow } from "./BatchCallFlow.jsx";
import { ContextFiles, contextText } from "./ContextFiles.jsx";
import { DictationButton } from "./DictationButton.jsx";
import { Dialog, Icon } from "./Dialog.jsx";
import { callLanguages, defaultUserLanguage, rememberUserLanguage, remoteLanguages } from "../data/languages.js";
import { callErrorText } from "../utils/callState.js";
import { callPrice, freeCallOffer, freeMinutes, homeCountryCode, ownFreeCall, pricierDestination } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { saveDraft, takeDraft, takeRedial } from "../utils/redial.js";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const initialForm = {
  phoneNumber: "",
  prompt: "",
  userLanguage: "ru-RU",
  language: "auto",
  autoPilot: true
};

export function NewCallDialog({ open, mode = "single", config, balance, isAdmin, guest = false, calls = [], onClose, onSubmit, onSubmitBatch, onTrial, onTopUp, onSignIn, submitting }) {
  const { locale, t } = useI18n();
  const phone = usePhone();
  const [form, setForm] = useState(initialForm);
  const [errors, setErrors] = useState({});
  const [summary, setSummary] = useState("");
  const [files, setFiles] = useState([]);
  const reading = files.some(file => file.status === "loading");
  // A number typed without a country code is read in the country of the last call, as the server does.
  const home = homeCountryCode(calls);
  const pricePerMinute = callPrice(config, form.phoneNumber, home);
  const pricier = pricierDestination(config, form.phoneNumber, home);
  // The free first call: promised to a guest (a new account gets it), or still waiting on this account.
  // It goes to any country and needs nothing on the balance.
  const freeSeconds = guest ? freeCallOffer(config) : ownFreeCall(balance);
  const firstCallFree = freeSeconds > 0;
  const emptyBalance = !guest && Number(balance?.balance || 0) < pricePerMinute;
  // Not enough for a real minute and no free call: the main button leads to the top-up, a free trial still works.
  // A guest has no balance yet; signing in comes first.
  const lowBalance = emptyBalance && !firstCallFree;
  const [trialEngine, setTrialEngine] = useState("");
  const [phoneFocused, setPhoneFocused] = useState(false);
  const recent = recentNumbers(calls, form.phoneNumber);
  const geminiReady = !!config?.callEngine?.hasGeminiKey;
  // The first voice trial is free, later ones cost about what they cost us (the server decides and charges).
  const [trialTerms, setTrialTerms] = useState({ freeVoice: true, voicePrice: 0.25, text: false });

  useEffect(() => {
    if (!open) return;
    let alive = true;
    apiClient.trialTerms().then(terms => { if (alive && terms) setTrialTerms(terms); }).catch(() => {});
    return () => { alive = false; };
  }, [open]);

  useEffect(() => {
    if (open) {
      const redial = takeRedial() || takeDraft();
      // The default reading language goes only into a fresh form: a form kept from the last open
      // (closed with Cancel) keeps the language the user picked in it.
      setForm(current => {
        const next = redial ? { ...initialForm, ...redial } : current;
        const pristine = redial ? !redial.userLanguage : current === initialForm;
        return pristine ? { ...next, userLanguage: defaultUserLanguage(locale) } : next;
      });
      setErrors({});
      setSummary("");
      setFiles([]);
    }
  }, [open]);

  function update(name, value) {
    setForm(current => ({ ...current, [name]: value }));
  }

  async function submit(event) {
    event.preventDefault();
    const payload = {
      ...form,
      // Sent as typed: the server accepts spaces, brackets, a missing "+" or country code.
      phoneNumber: form.phoneNumber.trim(),
      prompt: form.prompt.trim(),
      context: contextText(files) || null
    };

    // A guest who pressed the button on an empty form wants in, not a list of what is missing: sign-up first.
    // Closing that window brings the form back.
    if (guest && !payload.phoneNumber && !payload.prompt) {
      setErrors({});
      setSummary("");
      onSignIn?.();
      return;
    }

    const localErrors = {};
    const phoneDigits = payload.phoneNumber.replace(/\D/g, "").length;
    if (phoneDigits === 0) {
      localErrors.phoneNumber = [t("newCall.missingPhone")];
    } else if (phoneDigits < 7 || phoneDigits > 17) {
      localErrors.phoneNumber = [t("newCall.invalidPhone")];
    }
    if (payload.prompt.length < 10) {
      localErrors.prompt = [t("newCall.invalidPrompt")];
    }
    if (Object.keys(localErrors).length) {
      // Each message already sits under its field; a banner repeating it would only say it twice.
      setErrors(localErrors);
      setSummary("");
      if (phoneDigits === 0 && !localErrors.prompt) {
        // No number at all: most likely they wanted to try it first, so show the trial instead of the keyboard.
        const trial = document.querySelector(".new-call-form .trial-card");
        trial?.scrollIntoView({ behavior: "smooth", block: "center" });
        trial?.classList.remove("trial-card-hint");
        void trial?.offsetWidth;
        trial?.classList.add("trial-card-hint");
        return;
      }
      document.querySelector(`.new-call-form [name="${Object.keys(localErrors)[0]}"]`)?.focus();
      return;
    }

    if (guest) {
      // Keep what they typed and sign in; the form comes back filled in afterwards.
      saveDraft(form);
      onSignIn?.();
      return;
    }

    try {
      await onSubmit(payload);
      rememberUserLanguage(payload.userLanguage);
      setForm(initialForm);
      setFiles([]);
      onClose();
    } catch (error) {
      const nextErrors = normalizeErrors(error.errors || {});
      setErrors(nextErrors);
      const shownUnderFields = ["phoneNumber", "prompt"].some(key => nextErrors[key]);
      setSummary(shownUnderFields ? "" : firstError(nextErrors) || callErrorText(error.message, t) || t("newCall.checkFields"));
    }
  }

  // A trial run: the number is optional (it is never dialled), the goal is what matters.
  async function startTrial(trialMode) {
    const payload = {
      phoneNumber: form.phoneNumber.trim() || null,
      prompt: form.prompt.trim(),
      language: form.language,
      userLanguage: form.userLanguage,
      autoPilot: form.autoPilot,
      context: contextText(files) || null,
      engine: trialMode === "voice" && trialEngine ? trialEngine : null
    };
    if (payload.prompt.length < 10) {
      setErrors({ prompt: [t("newCall.invalidPrompt")] });
      setSummary("");
      document.querySelector('.new-call-form [name="prompt"]')?.focus();
      return;
    }

    if (guest) {
      saveDraft(form);
      onSignIn?.();
      return;
    }

    try {
      await onTrial(payload, trialMode);
      rememberUserLanguage(payload.userLanguage);
      setForm(initialForm);
      setFiles([]);
      onClose();
    } catch (error) {
      setErrors(normalizeErrors(error.errors || {}));
      setSummary(error.name === "NotAllowedError" || error.name === "NotFoundError"
        ? t("trial.micDenied")
        : callErrorText(error.message, t) || error.message || t("trial.failed"));
    }
  }

  return (
    // On a phone Find opens under the bottom navigation, which stays usable: Find is one of its tabs.
    <Dialog open={open} modal={!(mode === "batch" && phone)} onCancel={onClose}>
      <div className="modal-card new-call-form">
        {/* Docked Find on a phone: the same logo row as the other tabs. Not <Brand>, which would take over the toasts. */}
        <div className="brand docked-brand" aria-hidden="true">
          <img className="brand-mark" src="/brand-mark.webp?v=1" alt="" width="54" height="54" />
          <div className="brand-text">
            <div className="brand-label">
              <strong>CallForMe</strong>
              <span>{t("app.assistant")}</span>
            </div>
          </div>
        </div>
        <div className="modal-header">
          <div>
            <h2>{mode === "batch" ? t("batch.title") : t("newCall.title")}</h2>
            <p>{mode === "batch" ? t("batch.help") : t("newCall.help")}</p>
          </div>
          <button type="button" className="icon-button" onClick={onClose} aria-label={t("dialogs.close")}>
            <Icon>close</Icon>
          </button>
        </div>

        {mode === "batch" ? (
          <BatchCallFlow config={config} balance={balance} onStart={onSubmitBatch} onClose={onClose} onTopUp={onTopUp} />
        ) : (
        <form noValidate onSubmit={submit}>
        <div className="form-error-summary" hidden={!summary}>{summary}</div>

        <Field label={t("newCall.phone")} error={errors.phoneNumber}>
          <input
            name="phoneNumber"
            type="tel"
            inputMode="tel"
            required
            autoComplete="tel"
            placeholder={t("newCall.phonePlaceholder")}
            value={form.phoneNumber}
            onChange={event => update("phoneNumber", event.target.value)}
            onFocus={() => setPhoneFocused(true)}
            // A tap on a suggestion lands before the blur hides it.
            onBlur={() => setTimeout(() => setPhoneFocused(false), 150)}
            className={errors.phoneNumber ? "field-invalid" : ""}
            aria-invalid={!!errors.phoneNumber}
          />
        </Field>
        {/* Numbers called before: one tap to call the same place again. */}
        {recent.length > 0 && (phoneFocused || !form.phoneNumber) ? (
          <div className="recent-numbers" aria-label={t("newCall.recentNumbers")}>
            <span className="recent-numbers-label"><Icon>history</Icon>{t("newCall.recentNumbers")}</span>
            <div className="recent-numbers-list">
              {recent.map(item => (
                <button
                  key={item.phoneNumber}
                  type="button"
                  className="recent-number"
                  onMouseDown={event => event.preventDefault()}
                  onClick={() => { update("phoneNumber", item.phoneNumber); setPhoneFocused(false); }}
                >
                  <strong>{item.phoneNumber}</strong>
                  {item.name ? <small>{item.name}</small> : null}
                </button>
              ))}
            </div>
          </div>
        ) : null}
        {pricier ? (
          <div className="pricier-note" role="status">
            <Icon>trending_up</Icon>
            <span>{t("newCall.pricierDestination", {
              country: regionName(pricier.code, locale) || pricier.country,
              price: formatBalance(pricier.perMinute),
              base: formatBalance(callPrice(config))
            })}</span>
          </div>
        ) : null}

        <Field label={t("newCall.prompt")} error={errors.prompt}>
          <div className="voice-field">
            <textarea
              name="prompt"
              required
              rows="4"
              placeholder={t("newCall.promptPlaceholder")}
              value={form.prompt}
              onChange={event => update("prompt", event.target.value)}
              className={errors.prompt ? "field-invalid" : ""}
              aria-invalid={!!errors.prompt}
            />
            {/* Say the goal instead of typing it: the words are added to what is already written. */}
            <DictationButton
              disabled={submitting}
              onText={text => setForm(current => ({ ...current, prompt: current.prompt.trim() ? `${current.prompt.trim()} ${text}` : text }))}
            />
          </div>
        </Field>

        <ContextFiles files={files} onChange={setFiles} guest={guest} />

        {/* Two languages side by side: the one spoken on the call, and the one the user reads the translation in. */}
        <div className="lang-columns">
          <label>
            <span>{t("newCall.remoteLanguage")}</span>
            <select value={form.language} onChange={event => update("language", event.target.value)}>
              {remoteLanguages.map(language => (
                <option key={language.code} value={language.code}>
                  {language.labelKey ? t(language.labelKey) : language.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            <span>{t("newCall.userLanguage")}</span>
            <select value={form.userLanguage} onChange={event => update("userLanguage", event.target.value)}>
              {callLanguages.map(language => <option key={language.code} value={language.code}>{language.name}</option>)}
            </select>
          </label>
        </div>

        <label className="modal-toggle">
          <input
            type="checkbox"
            checked={form.autoPilot}
            onChange={event => update("autoPilot", event.target.checked)}
          />
          <span className="toggle-visual"><span /></span>
          <span><strong>{t("newCall.autoPilot")}</strong><small>{t("newCall.autoPilotHelp")}</small></span>
        </label>

        <div className="modal-actions">
          {/* A guest learns before pressing Call that signing in comes first, and what a new account gets;
              someone whose free first call is still waiting, that this call is the one.
              Inside the pinned row, so on a phone it is in sight from the start, right above the button. */}
          {guest || firstCallFree ? (
            <p className={firstCallFree ? "guest-call-note free" : "guest-call-note"}>
              <Icon>{firstCallFree ? "redeem" : "lock"}</Icon>
              <span>{firstCallFree
                ? t(guest ? "free.formNote" : "free.yourCall", { minutes: freeMinutes(freeSeconds) })
                : t("auth.callReason")}</span>
            </p>
          ) : null}
          <button type="button" className="secondary-button" onClick={onClose}>{t("dialogs.cancel")}</button>
          {lowBalance ? (
            <button type="button" className="primary-button" onClick={() => { onClose(); onTopUp?.(); }}>
              <Icon>account_balance_wallet</Icon>
              <span>{t("trial.topUp")}</span>
            </button>
          ) : (
            <button type="submit" className="primary-button" disabled={submitting || reading}>
              <Icon>{guest ? "login" : "call"}</Icon>
              <span>{submitting ? t("newCall.submitting") : guest ? t("newCall.submitGuest") : t("newCall.submit")}</span>
            </button>
          )}
        </div>
        {/* The price is a caption of the button above. */}
        <p className="call-price-note">
          <Icon>payments</Icon>
          {/* With nothing on the balance the free call stops when its free minutes end: said before it starts. */}
          <span>{firstCallFree && emptyBalance
            ? t("free.endsThere", { minutes: freeMinutes(freeSeconds), price: formatBalance(pricePerMinute) })
            : t(firstCallFree ? "newCall.priceAfterFree" : "newCall.pricePerMinute", { price: formatBalance(pricePerMinute) })}</span>
        </p>

        {/* Try the assistant before paying: the user plays the other side, typed or by voice. */}
        <div className="trial-card">
          <div className="trial-head">
            <span className="trial-icon"><Icon>science</Icon></span>
            <div className="trial-copy">
              <strong>{t("trial.title")}</strong>
              <small>{t("trial.help")}</small>
            </div>
          </div>
          {isAdmin && geminiReady ? (
            <label className="trial-engine">
              <span>{t("trial.engine")}</span>
              <select value={trialEngine} onChange={event => setTrialEngine(event.target.value)}>
                <option value="">{t("trial.engineDefault")}</option>
                <option value="ConversationRelay">ConversationRelay</option>
                <option value="GeminiLive">Gemini Live</option>
              </select>
            </label>
          ) : null}
          <div className="trial-buttons">
            <button type="button" className="secondary-button" disabled={submitting || reading} onClick={() => startTrial("voice")}>
              <Icon>mic</Icon>
              <span>{trialTerms.freeVoice
                ? t("trial.voiceFree")
                : t("trial.voicePaid", { price: formatBalance(trialTerms.voicePrice) })}</span>
            </button>
            {/* Typing the other side's lines is kept for testing the assistant without a Twilio call. */}
            {isAdmin || trialTerms.text ? (
              <button type="button" className="secondary-button" disabled={submitting || reading} onClick={() => startTrial("text")}>
                <Icon>chat</Icon>
                <span>{t("trial.textAdmin")}</span>
              </button>
            ) : null}
          </div>
        </div>
        </form>
        )}
      </div>
    </Dialog>
  );
}

// The last few numbers this person called, newest first, narrowed to those matching what is typed.
function recentNumbers(calls, typed) {
  const digits = (typed || "").replace(/\D/g, "");
  const seen = new Map();
  const sorted = [...(calls || [])]
    .filter(call => call?.phoneNumber && !call.testMode)
    .sort((a, b) => String(b.createdAt || "").localeCompare(String(a.createdAt || "")));
  for (const call of sorted) {
    const key = call.phoneNumber.replace(/\D/g, "");
    if (!key || seen.has(key)) continue;
    seen.set(key, { phoneNumber: call.phoneNumber, name: call.displayName || "" });
  }
  return [...seen.entries()]
    .filter(([key]) => !digits || (key.includes(digits) && key !== digits))
    .slice(0, 4)
    .map(([, item]) => item);
}

function Field({ label, error, hint, children }) {
  const message = Array.isArray(error) ? error.join(" ") : error || "";
  return (
    <label>
      <span>{label}</span>
      {children}
      {hint && !message ? <small className="field-hint">{hint}</small> : null}
      <small className="field-error">{message}</small>
    </label>
  );
}

function normalizeErrors(errors) {
  return Object.fromEntries(Object.entries(errors).map(([key, value]) => [
    key.charAt(0).toLowerCase() + key.slice(1),
    value
  ]));
}

function firstError(errors) {
  return Object.values(errors).flat().filter(Boolean)[0];
}

// "Ukraine" in the site language; empty when the browser cannot name it.
function regionName(code, locale) {
  try {
    return new Intl.DisplayNames([locale], { type: "region" }).of(code) || "";
  } catch {
    return "";
  }
}

function usePhone() {
  const query = "(max-width: 780px)";
  const [phone, setPhone] = useState(() => window.matchMedia(query).matches);
  useEffect(() => {
    const list = window.matchMedia(query);
    const update = () => setPhone(list.matches);
    list.addEventListener("change", update);
    return () => list.removeEventListener("change", update);
  }, []);
  return phone;
}
