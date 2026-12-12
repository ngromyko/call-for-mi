import { useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { callPrice } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { moneyCurrency, moneyRate } from "../utils/money.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { openOutsideTelegram } from "../utils/telegramMiniApp.js";

const packs = [5, 10, 20, 50];

export function formatMoney(amount, currency, locale, digits = 2) {
  try {
    // A trailing dot ("грн.") would double up where the sum ends a sentence.
    return new Intl.NumberFormat(locale, {
      style: "currency",
      currency: String(currency || "usd").toUpperCase(),
      minimumFractionDigits: digits,
      maximumFractionDigits: 2
    }).format(amount).replace(/\.$/, "");
  } catch {
    return `${amount.toFixed(2)} ${String(currency || "").toUpperCase()}`;
  }
}

// Topping up by card, Apple Pay, Google Pay or BLIK. The person picks how much to add (in credits, 1 credit = 1 USD) and
// is sent to Stripe's own payment page; the card is never typed on this site.
// The amount is picked in dollars everywhere in this form (packs, field, range), since that is what the field takes;
// the packs show the visitor's own currency beneath, and the price and Pay button show the real charge.
export function CardTopup({ config, methodPicker }) {
  const { t, locale } = useI18n();
  const stripe = config.stripePayments || {};
  const min = Number(stripe.minCredits) > 0 ? Number(stripe.minCredits) : 5;
  const max = Number(stripe.maxCredits) >= min ? Number(stripe.maxCredits) : 200;
  // The card is charged in the currency the app shows prices in. The main card currency (złoty, which also brings BLIK)
  // has its own price; any other costs the dollar price at the day's rate, rounded up to a cent as the server does.
  const shown = moneyCurrency().toLowerCase();
  const usdPrice = Number(stripe.usdPricePerCredit) || 0;
  const ownCurrency = shown !== stripe.currency && usdPrice > 0 && (stripe.currencies || []).includes(shown);
  const currency = ownCurrency ? shown : stripe.currency;
  const price = ownCurrency
    ? Math.ceil(Math.round(usdPrice * moneyRate() * 1e6) / 1e4) / 100
    : Number(stripe.pricePerCredit) || 0;
  const [credits, setCredits] = useState(() => String(Math.min(max, Math.max(min, 10))));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const typed = Number(credits);
  // A typed amount outside the range is not quietly swapped for another: the field says so and the button waits.
  const inRange = credits.trim() !== "" && Number.isFinite(typed) && typed >= min && typed <= max;
  const value = inRange ? Math.round(typed) : Math.min(max, Math.max(min, Math.round(Number.isFinite(typed) ? typed : min)));
  const total = formatMoney(value * price, currency, locale);
  const pricePerMinute = callPrice(config);
  const minutes = pricePerMinute > 0 ? Math.floor(value / pricePerMinute) : 0;
  const localShown = moneyCurrency() !== "USD";

  async function pay(event) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      const result = await apiClient.stripeCheckout(value, currency);
      // In the Telegram Mini App the payment page opens in the phone's browser (Apple Pay and Google Pay work
      // there); the balance here updates by itself once Stripe confirms.
      if (openOutsideTelegram(result.url)) {
        setBusy(false);
        return;
      }
      window.location.assign(result.url);
    } catch (failure) {
      setError(Object.values(failure.errors || {})[0]?.[0] || failure.message || t("topup.cardFailed"));
      setBusy(false);
    }
  }

  return (
    <form onSubmit={pay}>
      <div className="pack-row" role="group" aria-label={t("topup.packs")}>
        {packs.filter(pack => pack >= min && pack <= max).map(pack => (
          <button
            type="button"
            key={pack}
            className={`pack-chip ${value === pack ? "selected" : ""}`}
            aria-pressed={value === pack}
            onClick={() => setCredits(String(pack))}
          >
            <strong>{formatMoney(pack, "usd", locale, 0)}</strong>
            {localShown ? <span>≈ {formatBalance(pack)}</span> : null}
            {pricePerMinute > 0 ? <small>{t("topup.packMinutes", { minutes: Math.floor(pack / pricePerMinute) })}</small> : null}
          </button>
        ))}
      </div>
      <label>
        <span>{t("topup.cardCredits")}</span>
        <div className="amount-input-shell">
          <input
            type="number"
            min={min}
            max={max}
            step="1"
            value={credits}
            inputMode="decimal"
            aria-invalid={!inRange}
            onChange={event => setCredits(event.target.value)}
            onBlur={() => setCredits(String(value))}
          />
          <span>{t("topup.cardPrice", { amount: total })}</span>
        </div>
      </label>
      <small className={`card-range ${inRange ? "" : "out"}`}>{t("topup.cardRange", { min, max })}</small>
      {methodPicker}
      <p className="pack-summary">
        {minutes > 0
          ? t("topup.cardSummary", { credits: formatBalance(value), minutes, amount: total })
          : t("topup.cardSummaryNoMinutes", { credits: formatBalance(value), amount: total })}
      </p>
      <button type="submit" className="primary-button" disabled={busy || !inRange || !(price > 0)}>
        <Icon>credit_card</Icon>
        {busy ? t("topup.cardOpening") : t("topup.cardPay", { amount: total })}
      </button>
      <p className="topup-notice">{error || t(currency === "pln" ? "topup.cardHintBlik" : "topup.cardHint")}</p>
    </form>
  );
}
