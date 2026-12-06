import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { CopyField } from "./McpConnectPanel.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// "Invite a friend": a personal link. When the friend first tops up with real money, both get credits.
export function InvitePanel({ onCopy }) {
  const { t } = useI18n();
  const [stats, setStats] = useState(null);

  useEffect(() => {
    apiClient.referral().then(setStats).catch(() => setStats(null));
  }, []);

  if (!stats?.code) return null;

  const link = `${window.location.origin}/?invite=${stats.code}`;
  const canShare = typeof navigator.share === "function";
  const share = () => navigator.share({ title: "Call for me", text: t("invite.shareText"), url: link }).catch(() => {});

  return (
    <section className="acct-card mcp-card invite-card">
      <div className="mcp-head">
        <span className="mcp-icon invite-icon"><Icon>redeem</Icon></span>
        <div>
          <div className="mcp-title"><strong>{t("invite.title")}</strong></div>
          <span>{t("invite.about", { friend: Number(stats.inviteeCredits), you: Number(stats.referrerCredits) })}</span>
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
