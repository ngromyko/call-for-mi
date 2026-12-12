import { useCallback, useEffect, useState } from "react";
import { api } from "../../api/client.js";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { getDisplayLocale } from "../../utils/format.js";

const usd = (value, digits = 2) => {
  const number = Number(value || 0);
  return `${number < 0 ? "−" : ""}$${Math.abs(number).toFixed(digits)}`;
};

// Profit in parts that do not mix (customers' money, promo and trials, phone numbers, the admin's own calls),
// each paying customer apart, every figure marked by where it comes from, and Twilio's whole bill to check against.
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
  const p = r?.profit;
  const customers = r?.customers || [];
  const feeNotes = p ? [
    t("admin.ecoFeesNote"),
    p.feesPending ? t("admin.ecoFeesPending", { count: p.feesPending }) : null,
    p.feesNoData ? t("admin.ecoFeesNoData", { count: p.feesNoData }) : null
  ].filter(Boolean).join("; ") : "";
  // Profit for the period, line by line: customers' money first, then what is spent apart from it.
  const ledger = p ? [
    { group: t("admin.ecoGroupCustomers") },
    { label: t("admin.ecoReceived"), amount: p.received, note: t("admin.ecoReceivedNote", { count: p.payments }), info: true },
    { label: t("admin.ecoFees"), amount: p.fees, note: feeNotes, info: true },
    { label: t("admin.ecoUsed"), amount: p.used, note: t("admin.ecoUsedNote", { count: p.paidCalls }) },
    { label: t("admin.ecoUsedCost"), amount: -p.usedCost, note: t("admin.ecoUsedCostNote") },
    { label: t("admin.ecoFeeOnUsed"), amount: -p.feeOnUsed, note: t("admin.ecoFeeOnUsedNote") },
    { label: t("admin.ecoEarned"), amount: p.earned, note: t("admin.ecoEarnedNote"), total: true },
    {
      label: t("admin.ecoOwed"), amount: p.stillOwed, info: true,
      note: [t("admin.ecoOwedNote"), Math.abs(p.stillOwed - p.stillOwedPaid) >= 0.005 ? t("admin.ecoOwedSplit", { paid: usd(p.stillOwedPaid), bonus: usd(p.stillOwed - p.stillOwedPaid) }) : null].filter(Boolean).join("; ")
    },
    { group: t("admin.ecoGroupOther") },
    { label: t("admin.ecoPromoCost"), amount: -p.promoCost, note: t("admin.ecoPromoCostNote", { count: p.promoCalls }) },
    { label: t("admin.ecoNumbers"), amount: -(p.phoneNumbers ?? 0), note: p.phoneNumbers == null ? t("admin.ecoNumbersNone") : t("admin.ecoNumbersNote"), missing: p.phoneNumbers == null },
    {
      label: t("admin.ecoAdminCost"), amount: -p.adminCost,
      note: [t("admin.ecoAdminCostNote", { count: p.adminCalls }), r.adminPaid ? t("admin.ecoAdminPaid", { amount: usd(r.adminPaid) }) : null].filter(Boolean).join("; ")
    },
    { label: t("admin.ecoOtherAi"), amount: -p.otherAi, note: t("admin.ecoOtherAiNote") },
    { label: t("admin.ecoProfit"), amount: p.profit, note: t("admin.ecoProfitNote"), total: true, sign: true }
  ] : [];
  const sum = key => customers.reduce((total, customer) => total + (customer[key] ?? 0), 0);
  const paidOn = value => new Intl.DateTimeFormat(getDisplayLocale(), { day: "numeric", month: "short", year: "numeric" }).format(new Date(value));
  const feeCell = payment => payment.fee != null
    ? usd(payment.fee, 3)
    : payment.method === "card" ? t("admin.ecoFeePending") : t("admin.ecoNoData");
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
            <div><span>{t("admin.ecoReceived")}</span><strong>{usd(p.received)}</strong><small>{t("admin.ecoTileReceived", { count: p.payments })}</small></div>
            <div className={p.earned >= 0 ? "good" : "bad"}><span>{t("admin.ecoEarned")}</span><strong>{usd(p.earned)}</strong><small>{t("admin.ecoTileEarned", { used: usd(p.used) })}</small></div>
            <div><span>{t("admin.ecoOwed")}</span><strong>{usd(p.stillOwed)}</strong><small>{t("admin.ecoTileOwed")}</small></div>
            <div className={p.profit >= 0 ? "good" : "bad"}><span>{t("admin.ecoProfit")}</span><strong>{usd(p.profit)}</strong><small>{t("admin.ecoTileProfit")}</small></div>
          </div>

          <h4 className="economics-subtitle">{t("admin.ecoProfitTitle")}</h4>
          <table className="economics-table economics-ledger">
            <thead><tr><th>{t("admin.ecoItem")}</th><th>{t("admin.ecoAmount")}</th><th>{t("admin.ecoSource")}</th></tr></thead>
            <tbody>
              {ledger.map((line, index) => line.group
                ? <tr key={`g${index}`} className="economics-group"><td colSpan={3}>{line.group}</td></tr>
                : (
                  <tr key={line.label} className={[line.total ? "economics-total" : "", line.info ? "economics-info" : "", line.sign ? (line.amount >= 0 ? "good" : "bad") : ""].filter(Boolean).join(" ") || undefined}>
                    <td>{line.label}</td>
                    <td>{line.missing ? t("admin.ecoNoData") : usd(line.amount)}</td>
                    <td>{line.note}</td>
                  </tr>
                ))}
            </tbody>
          </table>

          <h4 className="economics-subtitle">{t("admin.ecoCustomersTitle")}</h4>
          <p className="admin-card-status">{t("admin.ecoCustomersHelp")}</p>
          {customers.length === 0 ? <p>{t("admin.ecoNoCustomers")}</p> : (
            <div className="economics-scroll">
              <table className="economics-table economics-customers">
                <thead>
                  <tr>
                    <th>{t("admin.ecoCustomer")}</th><th>{t("admin.ecoPaid")}</th><th>{t("admin.ecoFee")}</th><th>{t("admin.ecoSpent")}</th>
                    <th>{t("admin.ecoCost")}</th><th>{t("admin.ecoFeeShare")}</th><th>{t("admin.ecoEarnedShort")}</th><th>{t("admin.ecoOwedShort")}</th>
                  </tr>
                </thead>
                <tbody>
                  {customers.map(customer => (
                    <tr key={customer.clientId}>
                      <td>{customer.label}</td>
                      <td>
                        {customer.payments.map(payment => (
                          <small key={payment.id}>
                            {paidOn(payment.at)} · {payment.method === "card" ? t("admin.ecoCard") : t("admin.ecoCrypto")}{" "}
                            {payment.amount != null ? `${Number(payment.amount).toLocaleString(undefined, { maximumFractionDigits: 4 })} ${payment.currency}`.trim() : ""} → {usd(payment.credits)}
                          </small>
                        ))}
                        {customer.payments.length > 1 ? <strong>{usd(customer.received)}</strong> : null}
                      </td>
                      <td>{customer.payments.map(payment => <small key={payment.id}>{feeCell(payment)}</small>)}</td>
                      <td>{usd(customer.used)}<small>{t("admin.ecoCallsCount", { count: customer.paidCalls })}</small></td>
                      <td>{usd(customer.usedCost, 3)}{customer.estimatedCalls ? <small>{t("admin.ecoEstimated", { count: customer.estimatedCalls })}</small> : null}</td>
                      <td>{usd(customer.feeOnUsed, 3)}{customer.feesPending || customer.feesNoData ? <small>{t("admin.ecoFeeIncomplete")}</small> : null}</td>
                      <td className={customer.earned >= 0 ? "good" : "bad"}>{usd(customer.earned, 3)}</td>
                      <td>
                        {customer.balance == null ? t("admin.ecoNoData") : usd(customer.balance)}
                        {customer.balance != null && Math.abs(customer.balance - customer.paidLeft) >= 0.005 ? <small>{t("admin.ecoOwedPaid", { amount: usd(customer.paidLeft) })}</small> : null}
                      </td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr className="economics-total">
                    <td>{t("admin.ecoTotal")}</td>
                    <td>{usd(sum("received"))}</td>
                    <td>{usd(sum("fees"), 3)}</td>
                    <td>{usd(sum("used"))}</td>
                    <td>{usd(sum("usedCost"), 3)}</td>
                    <td>{usd(sum("feeOnUsed"), 3)}</td>
                    <td>{usd(sum("earned"), 3)}</td>
                    <td>{usd(sum("balance"))}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
          )}

          <h4 className="economics-subtitle">{t("admin.ecoCostsTitle")}</h4>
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
                  ours: usd(r.twilioVoice + r.twilioRelay + (admin ? admin.twilioVoice + admin.twilioRelay : 0), 3),
                  admin: usd(admin ? admin.twilioVoice + admin.twilioRelay : 0, 3),
                  numbers: usd(r.twilioBilledNumbers ?? 0),
                  other: usd(r.twilioBilled - (r.twilioBilledCalls ?? 0) - (r.twilioBilledNumbers ?? 0), 3),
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
