import { useEffect, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

const currencies = ["pln", "eur", "usd", "gbp", "czk"];

// Card and BLIK payments through Stripe. Saved keys are never sent back to the page:
// an empty key field means "keep the key that is already saved".
export function StripeSettings({ config, onSave }) {
  const { t } = useI18n();
  const stripe = config.stripePayments || {};
  const [secretKey, setSecretKey] = useState("");
  const [webhookSecret, setWebhookSecret] = useState("");
  const [currency, setCurrency] = useState(stripe.currency || "pln");
  const [pricePerCredit, setPricePerCredit] = useState(stripe.pricePerCredit || 4);
  const [minCredits, setMinCredits] = useState(stripe.minCredits || 5);
  const [maxCredits, setMaxCredits] = useState(stripe.maxCredits || 200);

  useEffect(() => {
    setCurrency(stripe.currency || "pln");
    setPricePerCredit(stripe.pricePerCredit || 4);
    setMinCredits(stripe.minCredits || 5);
    setMaxCredits(stripe.maxCredits || 200);
  }, [stripe.currency, stripe.pricePerCredit, stripe.minCredits, stripe.maxCredits]);

  const webhookUrl = `${window.location.origin}/api/stripe/webhook`;
  const status = !stripe.hasSecretKey
    ? t("admin.stripeStatusOff")
    : stripe.enabled
      ? t(stripe.liveMode ? "admin.stripeStatusLive" : "admin.stripeStatusTest")
      : t("admin.stripeStatusIncomplete");

  return (
    <div className="settings-section">
      <h3>{t("admin.stripeTitle")}</h3>
      <p className="settings-help-text">{status}</p>
      <div className="settings-form stripe-settings-form">
        <label>
          <span>{t("admin.stripeSecretKey")}</span>
          <input
            type="password"
            autoComplete="off"
            placeholder={stripe.hasSecretKey ? t("admin.stripeKeySaved") : "sk_live_..."}
            value={secretKey}
            onChange={event => setSecretKey(event.target.value)}
          />
        </label>
        <label>
          <span>{t("admin.stripeWebhookSecret")}</span>
          <input
            type="password"
            autoComplete="off"
            placeholder={stripe.hasWebhookSecret ? t("admin.stripeKeySaved") : "whsec_..."}
            value={webhookSecret}
            onChange={event => setWebhookSecret(event.target.value)}
          />
        </label>
        <label>
          <span>{t("admin.stripeCurrency")}</span>
          <select value={currency} onChange={event => setCurrency(event.target.value)}>
            {currencies.map(code => <option key={code} value={code}>{code.toUpperCase()}</option>)}
          </select>
        </label>
        <label>
          <span>{t("admin.stripePricePerCredit", { currency: currency.toUpperCase() })}</span>
          <input type="number" min="0.01" step="0.01" value={pricePerCredit} onChange={event => setPricePerCredit(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.stripeMinCredits")}</span>
          <input type="number" min="1" step="1" value={minCredits} onChange={event => setMinCredits(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.stripeMaxCredits")}</span>
          <input type="number" min="1" step="1" value={maxCredits} onChange={event => setMaxCredits(event.target.value)} />
        </label>
        <button
          type="button"
          className="primary-button"
          onClick={() => onSave({
            secretKey: secretKey.trim(),
            webhookSecret: webhookSecret.trim(),
            currency,
            pricePerCredit: Number(pricePerCredit),
            minCredits: Number(minCredits),
            maxCredits: Number(maxCredits)
          }, () => {
            setSecretKey("");
            setWebhookSecret("");
          })}
        >
          <Icon>credit_card</Icon>
          {t("admin.saveStripe")}
        </button>
      </div>
      <p className="settings-help-text">{t("admin.stripeHelp", { url: webhookUrl })}</p>
    </div>
  );
}
