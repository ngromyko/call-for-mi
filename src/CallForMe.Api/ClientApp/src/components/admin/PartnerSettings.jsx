import { useCallback, useEffect, useState } from "react";
import { api } from "../../api/client.js";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";
import { formatShortDate } from "../../utils/format.js";

const usd = value => `${Number(value) < 0 ? "−" : ""}$${Math.abs(Number(value || 0)).toFixed(2)}`;
const errorText = exception => exception?.problem?.error || exception?.message || "";

function copy(text, done) {
  navigator.clipboard?.writeText(text).then(done, () => {});
}

// Partners (sales): each has an invite link; we count what their clients pay with real money and what we owe.
// Nothing is credited automatically: payouts are made outside the app and recorded here.
export function PartnerSettings({ active }) {
  const { t } = useI18n();
  const [partners, setPartners] = useState([]);
  const [error, setError] = useState("");
  const [name, setName] = useState("");
  const [code, setCode] = useState("");
  const [percent, setPercent] = useState(50);
  const [open, setOpen] = useState(null);
  const [payout, setPayout] = useState({ amount: "", note: "" });
  const [copied, setCopied] = useState("");

  const load = useCallback(async () => {
    try {
      setPartners(await api("/api/admin/partners"));
      setError("");
    } catch (exception) {
      setError(errorText(exception));
    }
  }, []);

  useEffect(() => {
    if (active) load();
  }, [active, load]);

  const replace = updated => setPartners(list => list.map(item => (item.id === updated.id ? updated : item)));

  const create = async () => {
    try {
      const created = await api("/api/admin/partners", {
        method: "POST",
        body: JSON.stringify({ name, code, percent: Number(percent) })
      });
      setPartners(list => [created, ...list]);
      setName("");
      setCode("");
      setOpen(created.id);
      setError("");
    } catch (exception) {
      setError(errorText(exception));
    }
  };

  const update = async (id, patch) => {
    try {
      replace(await api(`/api/admin/partners/${id}`, { method: "PATCH", body: JSON.stringify(patch) }));
    } catch (exception) {
      setError(errorText(exception));
    }
  };

  const addPayout = async id => {
    try {
      replace(await api(`/api/admin/partners/${id}/payouts`, {
        method: "POST",
        body: JSON.stringify({ amount: Number(payout.amount), note: payout.note })
      }));
      setPayout({ amount: "", note: "" });
      setError("");
    } catch (exception) {
      setError(errorText(exception));
    }
  };

  const origin = window.location.origin;
  const flash = key => () => {
    setCopied(key);
    setTimeout(() => setCopied(current => (current === key ? "" : current)), 1500);
  };

  return (
    <div className="settings-section partner-settings">
      <h3>{t("admin.partnersTitle")}</h3>
      <p className="partner-help">{t("admin.partnersHelp")}</p>
      <div className="settings-form partner-admin-form">
        <label>
          <span>{t("admin.partnerName")}</span>
          <input type="text" placeholder="Alex" value={name} onChange={event => setName(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.partnerCode")}</span>
          <input
            type="text"
            placeholder="VASYA"
            autoComplete="off"
            value={code}
            onChange={event => setCode(event.target.value.toUpperCase().replace(/[^A-Z0-9]/g, "").slice(0, 16))}
          />
        </label>
        <label>
          <span>{t("admin.partnerPercent")}</span>
          <input type="number" min="1" max="100" step="1" value={percent} onChange={event => setPercent(event.target.value)} />
        </label>
        <button type="button" className="primary-button" disabled={!name.trim() || code.length < 4} onClick={create}>
          <Icon>add</Icon>
          {t("admin.partnerCreate")}
        </button>
      </div>
      {error ? <p className="partner-error" role="alert">{error}</p> : null}

      <div className="promo-admin-list">
        {partners.length ? partners.map(partner => {
          const link = `${origin}/?invite=${partner.code}`;
          const page = `${origin}/partner/${partner.token}`;
          const expanded = open === partner.id;
          return (
            <article key={partner.id} className={`partner-admin-item ${partner.active ? "" : "disabled"}`}>
              <button type="button" className="partner-admin-head" aria-expanded={expanded} onClick={() => setOpen(expanded ? null : partner.id)}>
                <div>
                  <strong>{partner.name} · {partner.code} · {partner.percent}%</strong>
                  <span>
                    {t("admin.partnerSummary", {
                      signedUp: partner.signedUp,
                      paying: partner.paying,
                      paid: usd(partner.paid),
                      spent: usd(partner.spent),
                      earned: usd(partner.earned)
                    })}
                  </span>
                </div>
                <div className="partner-due">
                  <small>{t("admin.partnerDue")}</small>
                  <strong>{usd(partner.due)}</strong>
                </div>
                <Icon>{expanded ? "expand_less" : "expand_more"}</Icon>
              </button>

              {expanded ? (
                <div className="partner-admin-body">
                  <div className="partner-links">
                    <button type="button" className="secondary-button" onClick={() => copy(link, flash(`l${partner.id}`))}>
                      <Icon>{copied === `l${partner.id}` ? "check" : "link"}</Icon>
                      {t("admin.partnerCopyLink")}
                    </button>
                    <button type="button" className="secondary-button" onClick={() => copy(page, flash(`p${partner.id}`))}>
                      <Icon>{copied === `p${partner.id}` ? "check" : "monitoring"}</Icon>
                      {t("admin.partnerCopyPage")}
                    </button>
                    <a className="secondary-button" href={page} target="_blank" rel="noreferrer">
                      <Icon>open_in_new</Icon>
                      {t("admin.partnerOpenPage")}
                    </a>
                    <button type="button" className="secondary-button" onClick={() => update(partner.id, { active: !partner.active })}>
                      <Icon>{partner.active ? "block" : "check_circle"}</Icon>
                      {partner.active ? t("admin.partnerDisable") : t("admin.partnerEnable")}
                    </button>
                  </div>
                  <code className="partner-link-text">{link}</code>

                  <div className="partner-figures">
                    <span>{t("admin.partnerPaidOut")}: <strong>{usd(partner.paidOut)}</strong></span>
                    <span>{t("admin.partnerOurMargin")}: <strong>{usd(partner.ourMargin)}</strong></span>
                    <span>{t("admin.partnerCounted")}: <strong>{usd(partner.counted)}</strong></span>
                  </div>

                  <div className="settings-form partner-payout-form">
                    <label>
                      <span>{t("admin.partnerPayoutAmount")}</span>
                      <input type="number" step="0.01" value={payout.amount} onChange={event => setPayout(value => ({ ...value, amount: event.target.value }))} />
                    </label>
                    <label>
                      <span>{t("admin.partnerPayoutNote")}</span>
                      <input type="text" value={payout.note} onChange={event => setPayout(value => ({ ...value, note: event.target.value }))} />
                    </label>
                    <button type="button" className="primary-button" disabled={!Number(payout.amount)} onClick={() => addPayout(partner.id)}>
                      <Icon>payments</Icon>
                      {t("admin.partnerPayoutAdd")}
                    </button>
                  </div>

                  <div className="promo-redemption-list">
                    {partner.clients.length ? [...partner.clients].reverse().map((client, index) => (
                      <span key={`${client.label}-${index}`} className="promo-redemption-item">
                        <strong>{client.label}</strong>
                        <small>
                          {formatShortDate(client.joinedAt)} · {t("admin.partnerClientPaid", { paid: usd(client.paid), spent: usd(client.spent), calls: client.calls })} · {t("admin.partnerOurMargin")} {usd(client.ourMargin)} · {t("admin.partnerShare")} {usd(client.share)}
                        </small>
                      </span>
                    )) : <small className="promo-redemption-empty">{t("admin.partnerNoClients")}</small>}
                  </div>

                  {partner.payouts.length ? (
                    <div className="promo-redemption-list">
                      {partner.payouts.map(item => (
                        <span key={item.id} className="promo-redemption-item">
                          <strong>{usd(item.amount)}{item.note ? ` · ${item.note}` : ""}</strong>
                          <small>{formatShortDate(item.createdAt)}</small>
                        </span>
                      ))}
                    </div>
                  ) : null}
                </div>
              ) : null}
            </article>
          );
        }) : <div className="empty-history">{t("admin.partnersEmpty")}</div>}
      </div>
    </div>
  );
}
