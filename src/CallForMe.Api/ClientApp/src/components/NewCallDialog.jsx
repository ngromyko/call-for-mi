import { useEffect, useState } from "react";
import { BatchCallFlow } from "./BatchCallFlow.jsx";
import { Dialog, Icon } from "./Dialog.jsx";
import { Segmented } from "./Segmented.jsx";
import { callLanguageName, callLanguages, defaultUserLanguage, rememberUserLanguage, remoteLanguages } from "../data/languages.js";
import { callErrorText } from "../utils/callState.js";
import { callPrice } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { takeRedial } from "../utils/redial.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const initialForm = {
  phoneNumber: "",
  prompt: "",
  userLanguage: "ru-RU",
  language: "auto",
  autoPilot: true
};

export function NewCallDialog({ open, config, onClose, onSubmit, onSubmitBatch, submitting }) {
  const { locale, t } = useI18n();
  const [form, setForm] = useState(initialForm);
  const [errors, setErrors] = useState({});
  const [summary, setSummary] = useState("");
  const [mode, setMode] = useState("single");
  const pricePerMinute = callPrice(config);

  useEffect(() => {
    if (open) {
      const redial = takeRedial();
      setForm(current => ({
        ...(redial ? { ...initialForm, ...redial } : current),
        ...(redial?.userLanguage ? {} : { userLanguage: defaultUserLanguage(locale) })
      }));
      setMode("single");
      setErrors({});
      setSummary("");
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
      prompt: form.prompt.trim()
    };

    const localErrors = {};
    const phoneDigits = payload.phoneNumber.replace(/\D/g, "").length;
    if (phoneDigits < 7 || phoneDigits > 17) {
      localErrors.phoneNumber = [t("newCall.invalidPhone")];
    }
    if (payload.prompt.length < 10) {
      localErrors.prompt = [t("newCall.invalidPrompt")];
    }
    if (Object.keys(localErrors).length) {
      setErrors(localErrors);
      setSummary(Object.values(localErrors)[0][0] || t("newCall.invalidFields"));
      return;
    }

    try {
      await onSubmit(payload);
      rememberUserLanguage(payload.userLanguage);
      setForm(initialForm);
      onClose();
    } catch (error) {
      const nextErrors = normalizeErrors(error.errors || {});
      setErrors(nextErrors);
      setSummary(firstError(nextErrors) || callErrorText(error.message, t) || t("newCall.checkFields"));
    }
  }

  return (
    <Dialog open={open} onCancel={onClose}>
      <div className="modal-card new-call-form">
        <div className="modal-header">
          <div>
            <h2>{t("newCall.title")}</h2>
            <p>{mode === "batch" ? t("batch.help") : t("newCall.help")}</p>
          </div>
          <button type="button" className="icon-button" onClick={onClose} aria-label={t("dialogs.close")}>
            <Icon>close</Icon>
          </button>
        </div>

        <Segmented
          label={t("batch.modeLabel")}
          value={mode}
          onChange={setMode}
          options={[
            { value: "single", label: t("batch.modeSingle") },
            { value: "batch", label: t("batch.modeBatch") }
          ]}
        />

        {mode === "batch" ? (
          <BatchCallFlow config={config} onStart={onSubmitBatch} onClose={onClose} />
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
            className={errors.phoneNumber ? "field-invalid" : ""}
            aria-invalid={!!errors.phoneNumber}
          />
        </Field>

        <Field label={t("newCall.prompt")} error={errors.prompt}>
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
        </Field>

        {/* Languages are right by default almost every time, so they sit behind one quiet line. */}
        <details className="lang-settings">
          <summary>
            <Icon>translate</Icon>
            <span>
              {form.language === "auto"
                ? t("newCall.langSummaryAuto", { user: callLanguageName(form.userLanguage) })
                : t("newCall.langSummary", { user: callLanguageName(form.userLanguage), remote: callLanguageName(form.language) })}
            </span>
            <em>{t("newCall.langChange")}</em>
          </summary>
        <div className="language-row">
          <label>
            <span>{t("newCall.userLanguage")}</span>
            <select value={form.userLanguage} onChange={event => update("userLanguage", event.target.value)}>
              {callLanguages.map(language => <option key={language.code} value={language.code}>{language.name}</option>)}
            </select>
          </label>
          <Icon>arrow_forward</Icon>
          <label>
            <span>{t("newCall.remoteLanguage")}</span>
            <select value={form.language} onChange={event => update("language", event.target.value)}>
              {remoteLanguages.map(language => (
                <option key={language.code} value={language.code}>
                  {typeof language.name === "string" ? language.name : language.name[locale] || language.name.ru}
                </option>
              ))}
            </select>
          </label>
        </div>
        </details>

        <label className="modal-toggle">
          <input
            type="checkbox"
            checked={form.autoPilot}
            onChange={event => update("autoPilot", event.target.checked)}
          />
          <span className="toggle-visual"><span /></span>
          <span><strong>{t("newCall.autoPilot")}</strong><small>{t("newCall.autoPilotHelp")}</small></span>
        </label>

        <div className="call-price-note">
          <Icon>payments</Icon>
          <span>{t("newCall.pricePerMinute", { price: formatBalance(pricePerMinute) })}</span>
        </div>

        <div className="modal-actions">
          <button type="button" className="secondary-button" onClick={onClose}>{t("dialogs.cancel")}</button>
          <button type="submit" className="primary-button" disabled={submitting}>
            <Icon>call</Icon>
            <span>{submitting ? t("newCall.submitting") : t("newCall.submit")}</span>
          </button>
        </div>
        </form>
        )}
      </div>
    </Dialog>
  );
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
