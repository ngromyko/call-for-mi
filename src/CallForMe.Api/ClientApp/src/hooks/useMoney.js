import { useCallback, useEffect, useState } from "react";
import { autoCurrency, displayMoney, setMoneyDisplay, storeCurrency, storedCurrency } from "../utils/money.js";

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
  const { currency: shown, rate } = displayMoney(currency, config?.stripePayments, rates);
  setMoneyDisplay({ currency: shown, rate, locale });

  const chooseCurrency = useCallback(code => {
    storeCurrency(code);
    setChosen(code);
  }, []);

  return { currency: shown, chosenCurrency: chosen, autoCurrency: autoCurrency(), chooseCurrency };
}
