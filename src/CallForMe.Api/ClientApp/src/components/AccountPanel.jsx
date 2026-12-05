import { Icon } from "./Dialog.jsx";
import { McpConnectPanel } from "./McpConnectPanel.jsx";
import { Segmented } from "./Segmented.jsx";
import { callPrice } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// The account tab: who is signed in, the balance, a few settings, and the assistant connection.
export function AccountPanel({ auth, balance, config, isAdmin, onOpenAuth, onLogout, onOpenSettings, onOpenTopup, onCopy }) {
  const { locale, locales, setLocale, t } = useI18n();
  const authenticated = !!auth?.authenticated;
  const name = authenticated ? (auth.user.displayName || auth.user.username) : t("sidebar.guest");
  const price = callPrice(config);
  const credits = Number(balance?.balance || 0);
  const minutes = price > 0 ? Math.floor(credits / price) : 0;

  return (
    <div className="acct">
      <section className="acct-card acct-profile">
        <span className="acct-avatar" aria-hidden="true">{authenticated ? name.slice(0, 1).toUpperCase() : <Icon>person</Icon>}</span>
        <div className="acct-who">
          <strong>{name}</strong>
          <span>{t("sidebar.account")}</span>
        </div>
        {authenticated ? (
          <button type="button" className="acct-quiet" onClick={onLogout}>
            <Icon>logout</Icon>
            {t("sidebar.logout")}
          </button>
        ) : (
          <button type="button" className="acct-primary" onClick={() => onOpenAuth("login")}>
            <Icon>login</Icon>
            {t("sidebar.login")}
          </button>
        )}
      </section>

      {authenticated ? (
        <section className="acct-card acct-balance" aria-label={t("sidebar.credits")}>
          <div>
            <span>{t("sidebar.credits")}</span>
            <strong>{formatBalance(balance?.balance)}</strong>
            <small>
              {minutes > 0 ? t("account.minutesLeft", { minutes }) : t("call.pricePerMinute", { price: formatBalance(price) })}
            </small>
          </div>
          <button type="button" className="acct-primary" onClick={onOpenTopup}>
            <Icon>account_balance_wallet</Icon>
            {t("account.topup")}
          </button>
        </section>
      ) : null}

      <section className="acct-card acct-list">
        <div className="acct-row">
          <Icon>language</Icon>
          <span>{t("languages.uiLanguage")}</span>
          <Segmented
            label={t("languages.uiLanguage")}
            value={locale}
            options={locales.map(item => ({ value: item.code, label: item.name }))}
            onChange={setLocale}
          />
        </div>
        {isAdmin ? (
          <button type="button" className="acct-row acct-row-link" onClick={onOpenSettings}>
            <Icon>tune</Icon>
            <span>{t("navigation.admin")}</span>
            <Icon>chevron_right</Icon>
          </button>
        ) : null}
      </section>

      {authenticated ? <McpConnectPanel onCopy={onCopy} /> : null}
    </div>
  );
}
