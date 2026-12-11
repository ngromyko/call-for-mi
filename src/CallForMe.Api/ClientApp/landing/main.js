// The landing page's share of the app's plumbing: ad measurement with the same cookie notice, invite links and the
// step counter. It also puts the price of a minute
// into the visitor's currency. The page itself (texts, form, demos) works without this file: see the script in index.html.
import { consentPending, onConsentChange, setAdsConsent, startAdsTracking } from "../src/utils/adsTracking.js";
import { rememberInvite } from "../src/utils/invite.js";
import { autoCurrency, displayMoney, formatMoney, setMoneyDisplay, storedCurrency } from "../src/utils/money.js";
import { countStep } from "../src/utils/steps.js";

const CONSENT = {
  ru: ["Разрешить cookie Google и Meta для оценки рекламы?", "Нет", "Разрешить"],
  uk: ["Дозволити cookie Google і Meta для оцінки реклами?", "Ні", "Дозволити"],
  be: ["Дазволіць cookie Google і Meta для ацэнкі рэкламы?", "Не", "Дазволіць"],
  en: ["Allow Google and Meta cookies to measure our ads?", "No", "Allow"]
};

// The script in the head sends people who belong in the app there; nothing is counted for them.
if (!window.cfmLeaving) {
  startAdsTracking();
  rememberInvite();
  countStep("landing_open");
  document.getElementById("task").addEventListener("input", () => countStep("landing_start"), { once: true });
  document.addEventListener("cfm:step", event => countStep(event.detail));
  if (consentPending()) showConsentAfterScroll();
  showMinutePrice();
}

// The price of a minute in the visitor's currency, as the app shows it. Until it is known, and if the server does not
// answer, the page keeps the price in złoty it came with.
async function showMinutePrice() {
  const [config, fx] = await Promise.all(["/api/config", "/api/fx"].map(url =>
    fetch(url).then(response => (response.ok ? response.json() : null)).catch(() => null)));
  if (!(config?.callPricePerMinute > 0) || !fx?.rates) return;
  const money = displayMoney(storedCurrency() || autoCurrency(), config.stripePayments, fx.rates);
  const show = () => {
    setMoneyDisplay({ ...money, locale: document.documentElement.lang.replace("be", "ru") }); // browsers write Belarusian sums the English way
    document.getElementById("minute").textContent = formatMoney(config.callPricePerMinute).replace("PLN", "zł"); // as in the examples above it
  };
  document.getElementById("langs").addEventListener("change", show);
  show();
}

// On a phone the notice would cover the form's button, so it waits until the visitor has moved down the page.
function showConsentAfterScroll() {
  const notice = document.getElementById("consent");
  const fill = () => {
    const [text, no, yes] = CONSENT[document.documentElement.lang] || CONSENT.en;
    notice.querySelector("p").textContent = text;
    notice.querySelector("[data-no]").textContent = no;
    notice.querySelector("[data-yes]").textContent = yes;
    notice.setAttribute("aria-label", text);
  };
  const show = () => {
    if (window.scrollY < 160) return;
    window.removeEventListener("scroll", show);
    fill();
    notice.hidden = false;
    document.body.classList.add("asking");
  };
  notice.querySelector("[data-no]").addEventListener("click", () => setAdsConsent(false));
  notice.querySelector("[data-yes]").addEventListener("click", () => setAdsConsent(true));
  document.getElementById("langs").addEventListener("change", fill);
  onConsentChange(() => {
    notice.hidden = true;
    document.body.classList.remove("asking");
  });
  window.addEventListener("scroll", show, { passive: true });
  show();
}
