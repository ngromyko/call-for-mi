import { useEffect, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { AdminCard } from "./AdminCard.jsx";

export function TwilioSettings({ config, onSave, onCheck }) {
  const { t } = useI18n();
  const [accountSid, setAccountSid] = useState("");
  const [authToken, setAuthToken] = useState("");
  const [fromNumber, setFromNumber] = useState(config.fromNumber || "");
  const [publicBaseUrl, setPublicBaseUrl] = useState(config.publicBaseUrl || "");
  const [byocTrunkSid, setByocTrunkSid] = useState(config.byocTrunkSid || "");
  const [byocCountries, setByocCountries] = useState(config.byocCountries || "");
  const [byocFromNumber, setByocFromNumber] = useState(config.byocFromNumber || "");

  useEffect(() => {
    setFromNumber(config.fromNumber || "");
    setPublicBaseUrl(config.publicBaseUrl || "");
    setByocTrunkSid(config.byocTrunkSid || "");
    setByocCountries(config.byocCountries || "");
    setByocFromNumber(config.byocFromNumber || "");
  }, [config.fromNumber, config.publicBaseUrl, config.byocTrunkSid, config.byocCountries, config.byocFromNumber]);

  return (
    <AdminCard icon="call" title="Twilio" help={t("admin.twilioHelp")}>
      <div className="admin-fields">
        <label>
          <span>{t("admin.accountSid")}</span>
          <input type="text" placeholder={t("admin.fullSidPlaceholder")} autoComplete="off" value={accountSid} onChange={event => setAccountSid(event.target.value)} />
          <small className="saved-secret-hint">{config.accountSid ? t("admin.savedSid", { sid: config.accountSid }) : ""}</small>
        </label>
        <label>
          <span>{t("admin.authToken")}</span>
          <input type="password" placeholder="auth token" autoComplete="off" value={authToken} onChange={event => setAuthToken(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.twilioNumber")}</span>
          <input type="tel" placeholder="+1234567890" autoComplete="tel" value={fromNumber} onChange={event => setFromNumber(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.publicUrl")}</span>
          <input type="url" placeholder="https://your-tunnel.example" autoComplete="off" value={publicBaseUrl} onChange={event => setPublicBaseUrl(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.byocTrunk")}</span>
          <input type="text" placeholder="BY…" autoComplete="off" value={byocTrunkSid} onChange={event => setByocTrunkSid(event.target.value)} />
          <small className="saved-secret-hint">{t("admin.byocTrunkHint")}</small>
        </label>
        <label>
          <span>{t("admin.byocCountries")}</span>
          <input type="text" placeholder="+48, +420, +49" autoComplete="off" value={byocCountries} onChange={event => setByocCountries(event.target.value)} />
          <small className="saved-secret-hint">{t("admin.byocCountriesHint")}</small>
        </label>
        <label>
          <span>{t("admin.byocFrom")}</span>
          <input type="tel" placeholder="+48…" autoComplete="off" value={byocFromNumber} onChange={event => setByocFromNumber(event.target.value)} />
          <small className="saved-secret-hint">{t("admin.byocFromHint")}</small>
        </label>
      </div>
      <div className="admin-actions">
        <button type="button" className="secondary-button" onClick={onCheck}>
          <Icon>verified</Icon>
          {t("admin.checkTwilio")}
        </button>
        <button
          type="button"
          className="primary-button"
          onClick={() => onSave({ accountSid, authToken, fromNumber, publicBaseUrl, byocTrunkSid, byocCountries, byocFromNumber }, () => {
            setAccountSid("");
            setAuthToken("");
          })}
        >
          <Icon>phone_enabled</Icon>
          {t("admin.saveTwilio")}
        </button>
      </div>
    </AdminCard>
  );
}
