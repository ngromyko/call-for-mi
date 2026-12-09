import { useCallback, useEffect, useState } from "react";
import { api } from "../../api/client.js";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

const usd = (value, digits = 2) => {
  const number = Number(value || 0);
  return `${number < 0 ? "−" : ""}$${Math.abs(number).toFixed(digits)}`;
};

// Money in, money out and what is left, with each cost marked by where its figure comes from,
// and Twilio's own bill next to our per-call figures to check them against.
export function EconomicsPanel({ active }) {
  const { t } = useI18n();
  const [days, setDays] = useState(30);
  const [report, setReport] = useState(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      setReport(await api(`/api/admin/economics?days=${days}`));
      setError("");
    } catch (exception) {
      setError(exception.message);
    }
  }, [days]);

  useEffect(() => {
    if (active) load();
  }, [active, load]);

  const refresh = async () => {
    setBusy(true);
    try {
      await api("/api/admin/economics/refresh", { method: "POST" });
      await load();
    } catch (exception) {
      setError(exception.message);
    } finally {
      setBusy(false);
    }
  };

  const r = report;
  const admin = r?.admin;
  const cashOut = r
    ? r.stripeFees + (r.twilioBilled ?? r.twilioVoice + r.twilioRelay + (admin ? admin.twilioVoice + admin.twilioRelay : 0)) +
      r.gemini + r.textAi + r.otherAi + (admin ? admin.gemini + admin.textAi : 0)
    : 0;
  const rows = r ? [
    { label: t("admin.ecoTwilioVoice"), amount: r.twilioVoice, note: r.callsWithTariffVoice ? t("admin.ecoTariffNote", { count: r.callsWithTariffVoice, amount: usd(r.twilioVoiceTariff) }) : t("admin.ecoActual") },
    { label: t("admin.ecoRelay"), amount: r.twilioRelay, note: t("admin.ecoRelayNote", { rate: usd(r.prices.relayPerMinute), stream: usd(r.prices.mediaStreamPerMinute, 3) }) },
    { label: t("admin.ecoGemini"), amount: r.gemini, note: r.callsWithGeminiEstimate ? t("admin.ecoGeminiEstimate", { count: r.callsWithGeminiEstimate }) : t("admin.ecoTokens") },
    { label: t("admin.ecoTextAi"), amount: r.textAi, note: t("admin.ecoTokens") },
    { label: t("admin.ecoOtherAi"), amount: r.otherAi, note: t("admin.ecoOtherAiNote") }
  ] : [];

  return (
    <div className="settings-section economics-panel">
      <div className="settings-section-heading">
        <div>
          <h3>{t("admin.ecoTitle")}</h3>
          <p className="admin-card-status">{t("admin.ecoHelp")}</p>
        </div>
        <div className="economics-actions">
          <select value={days} onChange={event => setDays(Number(event.target.value))} aria-label={t("admin.ecoPeriod")}>
            {[7, 30, 90].map(value => <option key={value} value={value}>{t("admin.ecoDays", { count: value })}</option>)}
          </select>
          <button type="button" className="secondary-button" disabled={busy} onClick={refresh}>
            <Icon>refresh</Icon>
            {t("admin.ecoRefresh")}
          </button>
        </div>
      </div>
      {error ? <p className="partner-error" role="alert">{error}</p> : null}

      {r ? (
        <>
          <div className="economics-tiles">
            <div><span>{t("admin.ecoRevenue")}</span><strong>{usd(r.revenue)}</strong><small>{t("admin.ecoPayments", { count: r.payments })}</small></div>
            <div><span>{t("admin.ecoStripeFees")}</span><strong>{usd(r.stripeFees)}</strong>{r.paymentsWithoutFee ? <small>{t("admin.ecoFeesPending", { count: r.paymentsWithoutFee })}</small> : null}</div>
            <div><span>{t("admin.ecoCharged")}</span><strong>{usd(r.charged)}</strong><small>{t("admin.ecoChargedSplit", { paid: usd(r.chargedPaid), bonus: usd(r.chargedBonus) })}</small><small>{t("admin.ecoCalls", { count: r.calls, trial: r.trialCalls })}</small></div>
            <div><span>{t("admin.ecoCallCost")}</span><strong>{usd(r.callCost)}</strong></div>
            <div className={r.callMarginPaid >= 0 ? "good" : "bad"}><span>{t("admin.ecoCallMargin")}</span><strong>{usd(r.callMarginPaid)}</strong><small>{t("admin.ecoCallMarginNote")}</small></div>
            <div><span>{t("admin.ecoPromo")}</span><strong>{usd(r.promoCost)}</strong><small>{t("admin.ecoPromoNote")}</small></div>
            {admin?.calls ? <div><span>{t("admin.ecoAdmin")}</span><strong>{usd(admin.cost)}</strong><small>{t("admin.ecoAdminNote", { count: admin.calls, charged: usd(admin.charged) })}</small>{r.adminPaid ? <small>{t("admin.ecoAdminPaid", { amount: usd(r.adminPaid) })}</small> : null}</div> : null}
            <div className={r.revenue - cashOut >= 0 ? "good" : "bad"}><span>{t("admin.ecoCash")}</span><strong>{usd(r.revenue - cashOut)}</strong><small>{t("admin.ecoCashNote")}</small></div>
          </div>

          <table className="economics-table">
            <thead><tr><th>{t("admin.ecoItem")}</th><th>{t("admin.ecoAmount")}</th><th>{t("admin.ecoSource")}</th></tr></thead>
            <tbody>
              {rows.map(row => <tr key={row.label}><td>{row.label}</td><td>{usd(row.amount, 4)}</td><td>{row.note}</td></tr>)}
            </tbody>
          </table>

          <h4 className="economics-subtitle">{t("admin.ecoTwilioCheck")}</h4>
          {r.twilioBilled == null ? <p>{t("admin.ecoTwilioNone")}</p> : (
            <>
              <p>
                {t("admin.ecoTwilioCompare", {
                  billed: usd(r.twilioBilledCalls ?? 0, 3),
                  ours: usd(r.twilioVoice + r.twilioRelay, 3),
                  numbers: usd(r.twilioBilledNumbers ?? 0),
                  total: usd(r.twilioBilled)
                })}
              </p>
              <table className="economics-table">
                <tbody>
                  {r.twilioCategories.map(item => (
                    <tr key={item.category}><td>{item.category}</td><td>{Number(item.usage).toLocaleString()} {item.unit || ""}</td><td>{usd(item.amount, 3)}</td></tr>
                  ))}
                </tbody>
              </table>
            </>
          )}

          <h4 className="economics-subtitle">{t("admin.ecoByDay")}</h4>
          <div className="economics-scroll">
            <table className="economics-table">
              <thead>
                <tr>
                  <th>{t("admin.ecoDay")}</th><th>{t("admin.ecoRevenue")}</th><th>{t("admin.ecoCharged")}</th>
                  <th>Twilio*</th><th>Gemini</th><th>AI</th><th>{t("admin.ecoTwilioBilled")}</th>
                </tr>
              </thead>
              <tbody>
                {[...r.days].reverse().filter(day => day.calls || day.revenue || day.twilioBilled || day.otherAi).map(day => (
                  <tr key={day.day}>
                    <td>{day.day}</td>
                    <td>{usd(day.revenue)}</td>
                    <td>{usd(day.charged)} ({day.calls})</td>
                    <td>{usd(day.twilioVoice + day.twilioRelay, 3)}</td>
                    <td>{usd(day.gemini, 3)}</td>
                    <td>{usd(day.textAi + day.otherAi, 3)}</td>
                    <td>{day.twilioBilled == null ? "—" : usd(day.twilioBilled, 3)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="economics-footnote">{t("admin.ecoFootnote")}</p>
        </>
      ) : null}
    </div>
  );
}
