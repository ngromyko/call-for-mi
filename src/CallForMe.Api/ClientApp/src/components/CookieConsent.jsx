import { useEffect, useState } from "react";
import { consentPending, onConsentChange, setAdsConsent } from "../utils/adsTracking.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// Asked once: may we store ad-measurement cookies? Either answer closes it for good.
export function CookieConsent() {
  const { t } = useI18n();
  const [pending, setPending] = useState(consentPending);
  useEffect(() => onConsentChange(() => setPending(consentPending())), []);
  if (!pending) return null;

  return (
    <div className="cookie-consent" role="region" aria-label={t("consent.title")}>
      <p>{t("consent.text")}</p>
      <div className="cookie-consent-actions">
        <button type="button" className="secondary-button" onClick={() => setAdsConsent(false)}>{t("consent.decline")}</button>
        <button type="button" className="primary-button" onClick={() => setAdsConsent(true)}>{t("consent.accept")}</button>
      </div>
    </div>
  );
}
