import { useCallback, useEffect, useState } from "react";
import { autoCurrency, setMoneyDisplay, storeCurrency, storedCurrency } from "../utils/money.js";

// Which currency prices are shown in, and the rate from dollars (credits) to it.
// The chosen one is remembered on this device; "" means automatic, from the time zone.
export function useMoney(config, locale) {
  const [chosen, setChosen] = useState(storedCurrency);
  const [rates, setRates] = useState(null);

  useEffect(() => {
    let alive = true;
    fetch("/api/fx")
      .then(response => (response.ok ? response.json() : null))
      .then(data => { if (alive && data?.rates) setRates(data.rates); })
      .catch(() => {});
    return () => { alive = false; };
  }, []);

  const currency = chosen || autoCurrency();
  const stripe = config?.stripePayments;
  // Card payments are charged at a fixed price per credit; in that currency show exactly that. Not for dollars:
  // a credit is a dollar, so a card price of, say, 1.10 per credit would show a $12.50 balance as $13.75.
  const rate = stripe?.enabled && currency !== "USD" && stripe.currency?.toUpperCase() === currency && stripe.pricePerCredit > 0
    ? Number(stripe.pricePerCredit)
    : Number(rates?.[currency]) || (currency === "USD" ? 1 : 0);
  // Until the rates arrive, a currency other than dollars would show wrong sums: show dollars meanwhile.
  const shown = rate > 0 ? currency : "USD";
  setMoneyDisplay({ currency: shown, rate: rate > 0 ? rate : 1, locale });

  const chooseCurrency = useCallback(code => {
    storeCurrency(code);
    setChosen(code);
  }, []);

  return { currency: shown, chosenCurrency: chosen, autoCurrency: autoCurrency(), chooseCurrency };
}
