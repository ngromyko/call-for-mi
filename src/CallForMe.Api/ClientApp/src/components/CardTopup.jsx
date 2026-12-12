import { useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { callPrice } from "../utils/callMetrics.js";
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

// Round sums for the packs in any currency: 4.65 euros shows as 5, 207 hryvnias as 200.
const NICE = [1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10];

function niceSums(amount) {
  const scale = 10 ** Math.floor(Math.log10(amount));
  return NICE.map(step => step * scale).concat(NICE.map(step => step * scale * 10));
}

function nicePack(amount, smallest) {
  const sums = niceSums(amount);
  const nearest = sums.reduce((best, sum) => (Math.abs(sum - amount) < Math.abs(best - amount) ? sum : best), sums[0]);
  return nearest >= smallest ? nearest : sums.find(sum => sum >= smallest) ?? Math.ceil(smallest);
}

// Topping up by card, Apple Pay, Google Pay or BLIK. The person picks how much to pay, in the currency they are charged
// in (the one the app shows prices in, where Stripe takes it), and is sent to Stripe's own payment page; the card is
// never typed on this site. The balance gets that sum in credits (1 credit = 1 USD), to the cent.
export function CardTopup({ config, methodPicker }) {
  const { t, locale } = useI18n();
  const stripe = config.stripePayments || {};
  const minCredits = Number(stripe.minCredits) > 0 ? Number(stripe.minCredits) : 5;
  const maxCredits = Number(stripe.maxCredits) >= minCredits ? Number(stripe.maxCredits) : 200;
  // The card is charged in the currency the app shows prices in. The main card currency (złoty, which also brings BLIK)
  // has its own price; any other costs the dollar price at the day's rate, rounded up to a cent as the server does.
  const shown = moneyCurrency().toLowerCase();
  const usdPrice = Number(stripe.usdPricePerCredit) || 0;
  const ownCurrency = shown !== stripe.currency && usdPrice > 0 && (stripe.currencies || []).includes(shown);
  const currency = ownCurrency ? shown : stripe.currency;
  const price = ownCurrency
    ? Math.ceil(Math.round(usdPrice * moneyRate() * 1e6) / 1e4) / 100
    : Number(stripe.pricePerCredit) || 0;
  // The smallest and largest sums, in the charged currency, that stay within the credits a payment may bring.
  const min = price > 0 ? Math.ceil(minCredits * price) : minCredits;
  const max = price > 0 ? Math.floor(maxCredits * price) : maxCredits;
  const packs = price > 0
    ? [...new Set([5, 10, 20, 50].map(pack => nicePack(pack * price, min)))].filter(pack => pack <= max)
    : [];
  const [amount, setAmount] = useState(() => String(packs[1] ?? packs[0] ?? min));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const typed = Number(String(amount).replace(",", "."));
  // A typed sum outside the range is not quietly swapped for another: the field says so and the button waits.
  const inRange = String(amount).trim() !== "" && Number.isFinite(typed) && typed >= min && typed <= max;
  const sum = inRange ? Math.round(typed * 100) / 100 : Math.min(max, Math.max(min, Number.isFinite(typed) ? typed : min));
  const credits = price > 0 ? Math.round((sum / price) * 100) / 100 : 0;
  // What Stripe will charge: the credits at the price per credit, to the cent, as the server works it out.
  const total = formatMoney(Math.round(credits * price * 100) / 100, currency, locale);
  const pricePerMinute = callPrice(config);
  const minutesFor = value => (pricePerMinute > 0 && price > 0 ? Math.floor(value / price / pricePerMinute) : 0);
  const minutes = inRange ? minutesFor(sum) : 0;

  async function pay(event) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      const result = await apiClient.stripeCheckout(credits, currency);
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
        {packs.map(pack => (
          <button
            type="button"
            key={pack}
            className={`pack-chip ${inRange && sum === pack ? "selected" : ""}`}
            aria-pressed={inRange && sum === pack}
            onClick={() => setAmount(String(pack))}
          >
            <strong>{formatMoney(pack, currency, locale, 0)}</strong>
            {minutesFor(pack) > 0 ? <small>{t("topup.packMinutes", { minutes: minutesFor(pack) })}</small> : null}
          </button>
        ))}
      </div>
      <label>
        <span>{t("topup.cardCredits", { currency: currency.toUpperCase() })}</span>
        <div className="amount-input-shell">
          <input
            type="number"
            min={min}
            max={max}
            step="any"
            value={amount}
            inputMode="decimal"
            aria-invalid={!inRange}
            onChange={event => setAmount(event.target.value)}
            onBlur={() => setAmount(String(sum))}
          />
          {minutes > 0 ? <span>{t("topup.packMinutes", { minutes })}</span> : null}
        </div>
      </label>
      {/* The allowed range is said only when the typed sum is outside it. */}
      {inRange ? null : (
        <small className="card-range out">
          {t("topup.cardRange", { min: formatMoney(min, currency, locale, 0), max: formatMoney(max, currency, locale, 0) })}
        </small>
      )}
      {methodPicker}
      <button type="submit" className="primary-button" disabled={busy || !inRange || !(price > 0)}>
        <Icon>credit_card</Icon>
        {busy ? t("topup.cardOpening") : t("topup.cardPay", { amount: total })}
      </button>
      <p className="topup-notice">{error || t(currency === "pln" ? "topup.cardHintBlik" : "topup.cardHint")}</p>
    </form>
  );
}
