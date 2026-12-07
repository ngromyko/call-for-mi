import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { CopyField } from "./McpConnectPanel.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// The amounts in the sentence are drawn bold: they are marked while translating, then split out.
const MARK = "";
const mark = value => `${MARK}${value}${MARK}`;
function withBold(text) {
  return text.split(MARK).map((part, index) => index % 2 ? <strong key={index} className="invite-amount">{part}</strong> : part);
}

// "Invite a friend": a personal link. When the friend first tops up with real money, both get credits.
export function InvitePanel({ onCopy }) {
  const { t } = useI18n();
  const [stats, setStats] = useState(null);

  useEffect(() => {
    apiClient.referral().then(setStats).catch(() => setStats(null));
  }, []);

  if (!stats?.code) return null;

  const friend = Number(stats.inviteeCredits);
  const you = Number(stats.referrerCredits);
  const link = `${window.location.origin}/?invite=${stats.code}`;
  const canShare = typeof navigator.share === "function";
  const share = () => navigator.share({ title: "CallForMe", text: t("invite.shareText"), url: link }).catch(() => {});

  return (
    <section className="acct-card mcp-card invite-card">
      <div className="mcp-head">
        <span className="mcp-icon invite-icon"><Icon>redeem</Icon></span>
        <div>
          <div className="mcp-title"><strong>{t("invite.title")}</strong></div>
          <span>{withBold(t("invite.about", { friend: mark(friend), you: mark(you) }))}</span>
        </div>
      </div>

      <div className="invite-bonuses" aria-hidden="true">
        <div className="invite-bonus">
          <span>{t("invite.friendGets")}</span>
          <strong>+{friend}</strong>
          <small>{t("invite.creditsUnit")}</small>
        </div>
        <div className="invite-bonus you">
          <span>{t("invite.youGet")}</span>
          <strong>+{you}</strong>
          <small>{t("invite.creditsUnit")}</small>
        </div>
      </div>

      <CopyField label={t("invite.link")} value={link} onCopy={onCopy} copyLabel={t("mcp.copy")} />

      <div className="mcp-actions invite-actions">
        {canShare ? (
          <button type="button" className="acct-primary" onClick={share}>
            <Icon>ios_share</Icon>
            {t("invite.share")}
          </button>
        ) : null}
        {stats.invited > 0 ? (
          <span className="invite-stats">{t("invite.stats", { invited: stats.invited, paid: stats.paid })}</span>
        ) : null}
      </div>
    </section>
  );
}
