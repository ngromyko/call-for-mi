import { useI18n } from "../../i18n/I18nContext.jsx";
import { formatCredits, formatTon, formatUsdt } from "../../utils/format.js";

function paymentAmountText(payment) {
  const currency = String(payment.currency || "TON").toUpperCase();
  return currency === "USDT"
    ? `${formatUsdt(payment.tonAmount)} USDT`
    : `${formatTon(payment.tonAmount)} GRAM`;
}

// The latest crypto payments that were credited: money that came in, on the everyday Money tab.
export function AdminPayments({ payments }) {
  const { t } = useI18n();
  return (
    <div className="settings-section">
      <h3>{t("admin.receivedPayments")}</h3>
      <div className="ton-admin-list">
        {(payments || []).length ? payments.slice(0, 10).map(payment => (
          <article key={payment.id} className="ton-admin-item confirmed">
            <div>
              <strong>{paymentAmountText(payment)} {"->"} {formatCredits(payment.creditsAmount)}</strong>
              <span>{t("admin.credited")} · {payment.comment}</span>
              <small>{payment.clientId}</small>
            </div>
          </article>
        )) : <div className="empty-history">{t("admin.emptyTonPayments")}</div>}
      </div>
    </div>
  );
}
