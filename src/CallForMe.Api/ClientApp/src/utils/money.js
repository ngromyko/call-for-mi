// Prices and balances are kept in credits, and a credit is one US dollar. They are shown in money:
// the visitor's currency, picked from their time zone, or the one they chose in Account.
// The rate is the day's exchange rate, except for the currency card payments are taken in, where it is
// the price actually charged per credit, so a top-up shows the same sum as the bank statement.

export const DISPLAY_CURRENCIES = ["EUR", "USD", "PLN", "UAH", "GBP", "CZK", "CAD", "AUD", "CHF", "SEK", "NOK", "DKK"];
const STORAGE_KEY = "cfm-currency";

const state = { currency: "USD", rate: 1, locale: undefined };

const CANADA_ZONES = new Set([
  "America/Toronto", "America/Vancouver", "America/Edmonton", "America/Winnipeg", "America/Halifax", "America/St_Johns",
  "America/Regina", "America/Montreal", "America/Moncton", "America/Whitehorse", "America/Yellowknife", "America/Iqaluit"
]);

export function autoCurrency() {
  let zone = "";
  try { zone = Intl.DateTimeFormat().resolvedOptions().timeZone || ""; } catch { /* old browsers */ }
  if (zone === "Europe/Warsaw") return "PLN";
  if (zone === "Europe/Kyiv" || zone === "Europe/Kiev") return "UAH";
  if (zone === "Europe/Prague") return "CZK";
  if (zone === "Europe/London") return "GBP";
  if (zone === "Europe/Zurich") return "CHF";
  if (zone === "Europe/Stockholm") return "SEK";
  if (zone === "Europe/Oslo") return "NOK";
  if (zone === "Europe/Copenhagen") return "DKK";
  if (zone.startsWith("Europe/")) return "EUR";
  if (zone.startsWith("Australia/")) return "AUD";
  if (CANADA_ZONES.has(zone)) return "CAD";
  return "USD";
}

export function storedCurrency() {
  try {
    const value = localStorage.getItem(STORAGE_KEY);
    return DISPLAY_CURRENCIES.includes(value) ? value : "";
  } catch {
    return "";
  }
}

export function storeCurrency(code) {
  try {
    if (code) localStorage.setItem(STORAGE_KEY, code);
    else localStorage.removeItem(STORAGE_KEY);
  } catch { /* private mode */ }
}

// The currency to show and its rate from credits, from /api/config and /api/fx.
export function displayMoney(currency, stripe, rates) {
  // Card payments are charged at a fixed price per credit; in that currency show exactly that. Not for dollars:
  // a credit is a dollar, so a card price of, say, 1.10 per credit would show a $12.50 balance as $13.75.
  const rate = stripe?.enabled && currency !== "USD" && stripe.currency?.toUpperCase() === currency && stripe.pricePerCredit > 0
    ? Number(stripe.pricePerCredit)
    : Number(rates?.[currency]) || (currency === "USD" ? 1 : 0);
  // Until the rates arrive, a currency other than dollars would show wrong sums: show dollars meanwhile.
  return rate > 0 ? { currency, rate } : { currency: "USD", rate: 1 };
}

export function setMoneyDisplay({ currency, rate, locale }) {
  state.currency = currency;
  state.rate = rate > 0 ? rate : 1;
  state.locale = locale;
}

export function moneyCurrency() {
  return state.currency;
}

// How many units of the shown currency make a dollar (a credit).
export function moneyRate() {
  return state.rate;
}

// "€0.46", "1,85 zł", "₴20.75". Small sums keep two decimals; hryvnia and koruna round to whole units above 100.
export function formatMoney(credits) {
  const amount = Number(credits || 0) * state.rate;
  const value = Number.isFinite(amount) ? amount : 0;
  const whole = (state.currency === "UAH" || state.currency === "CZK") && Math.abs(value) >= 100;
  try {
    // Russian writes hryvnia as "грн." and sums often end a sentence, which would then read "90,29 грн..";
    // the trailing dot is dropped ("грн" is just as correct).
    return new Intl.NumberFormat(state.locale, {
      style: "currency",
      currency: state.currency,
      minimumFractionDigits: whole ? 0 : 2,
      maximumFractionDigits: whole ? 0 : 2
    }).format(value).replace(/\.$/, "");
  } catch {
    return `${value.toFixed(2)} ${state.currency}`;
  }
}
