import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { CopyField } from "./McpConnectPanel.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { formatBalance } from "../utils/format.js";

// The amounts in the sentence are drawn bold: they are marked while translating, then split out.
const MARK = "";
const mark = value => `${MARK}${value}${MARK}`;
function withBold(text) {
  return text.split(MARK).map((part, index) => index % 2 ? <strong key={index} className="invite-amount">{part}</strong> : part);
}

// "Invite a friend": a personal link. When the friend first tops up with real money, both get money on their balance.
// A visitor without an account sees the same offer with "Log in" in place of the link: an advert for signing up.
export function InvitePanel({ onCopy, authenticated = true, onLogin }) {
  const { t } = useI18n();
  const [stats, setStats] = useState(null);

  useEffect(() => {
    (authenticated ? apiClient.referral() : apiClient.referralTerms()).then(setStats).catch(() => setStats(null));
  }, [authenticated]);

  if (!stats || (authenticated && !stats.code)) return null;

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
          <span>{withBold(t("invite.about", { friend: mark(formatBalance(friend)), you: mark(formatBalance(you)) }))}</span>
        </div>
      </div>

      <div className="invite-bonuses" aria-hidden="true">
        <div className="invite-bonus">
          <span>{t("invite.friendGets")}</span>
          <strong>+{formatBalance(friend)}</strong>
        </div>
        <div className="invite-bonus you">
          <span>{t("invite.youGet")}</span>
          <strong>+{formatBalance(you)}</strong>
        </div>
      </div>

      {!authenticated ? (
        <div className="mcp-actions invite-actions">
          <button type="button" className="acct-primary" onClick={() => onLogin?.()}>
            <Icon>login</Icon>
            {t("invite.loginToInvite")}
          </button>
        </div>
      ) : null}

      {authenticated ? (
      <>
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
      </>
      ) : null}
    </section>
  );
}
