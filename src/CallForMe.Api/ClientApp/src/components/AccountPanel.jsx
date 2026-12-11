import { DISPLAY_CURRENCIES } from "../utils/money.js";
import { useState } from "react";
import { Dialog, Icon } from "./Dialog.jsx";
import { InvitePanel } from "./InvitePanel.jsx";
import { UserPhoto } from "../utils/userAvatar.js";
import { McpConnectPanel } from "./McpConnectPanel.jsx";
import { VoicePicker } from "./VoicePicker.jsx";
import { callPrice, freeMinutes, ownFreeCall } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { useDevice } from "../hooks/useDevice.js";
import { isTelegramMiniApp } from "../utils/telegramMiniApp.js";

// The account tab: who is signed in, the balance, a few settings, and the assistant connection.
export function AccountPanel({ money, auth, balance, config, isAdmin, onOpenAuth, onLogout, onOpenSettings, onOpenTopup, onCopy }) {
  const { locale, locales, setLocale, t } = useI18n();
  const authenticated = !!auth?.authenticated;
  const name = authenticated ? (auth.user.displayName || auth.user.username) : t("sidebar.guest");
  const price = callPrice(config);
  const credits = Number(balance?.balance || 0);
  const minutes = price > 0 ? Math.floor(credits / price) : 0;
  // The free first call still waiting on this account: said under the balance, which may well be zero.
  const freeSeconds = authenticated ? ownFreeCall(balance) : 0;
  const device = useDevice(authenticated);
  // Telegram's webview can neither install the site nor get web push (and its service worker is removed):
  // inside the Mini App both rows would only lead nowhere.
  const miniApp = isTelegramMiniApp();
  const showPush = authenticated && !miniApp && (device.push !== "unsupported" || device.iosHint);
  const showInstall = !miniApp && (device.installable || device.iosHint || device.menuHint);
  const [installGuide, setInstallGuide] = useState(false);
  // Chrome's own install window when it offers one; otherwise the two taps that do the same.
  const installApp = async () => {
    if (device.installable) await device.install();
    else setInstallGuide(true);
  };

  return (
    <div className="acct">
      <section className="acct-card acct-profile">
        <span className="acct-avatar" aria-hidden="true">
          {authenticated ? <UserPhoto className="user-photo" fallback={name.slice(0, 1).toUpperCase()} /> : <Icon>person</Icon>}
        </span>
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
          <button type="button" className="acct-primary" onClick={() => onOpenAuth()}>
            <Icon>login</Icon>
            {t("sidebar.login")}
          </button>
        )}
      </section>

      {/* Not logged in yet: the invite bonus right under "Log in", as a reason to make an account. */}
      {!authenticated ? <InvitePanel authenticated={false} onLogin={() => onOpenAuth()} /> : null}

      {authenticated ? (
        <section className="acct-card acct-balance" aria-label={t("sidebar.credits")}>
          <div>
            <span>{t("sidebar.credits")}</span>
            <strong>{formatBalance(balance?.balance)}</strong>
            {freeSeconds > 0 ? (
              <small className="free-note"><Icon>redeem</Icon>{t("free.balanceNote", { minutes: freeMinutes(freeSeconds) })}</small>
            ) : (
              <small>
                {minutes > 0 ? t("account.minutesLeft", { minutes }) : t("call.pricePerMinute", { price: formatBalance(price) })}
              </small>
            )}
          </div>
          <button type="button" className="acct-primary" onClick={onOpenTopup}>
            <Icon>account_balance_wallet</Icon>
            {t("account.topup")}
          </button>
        </section>
      ) : null}

      <section className="acct-card acct-list">
        <label className="acct-row">
          <Icon>language</Icon>
          <span>{t("languages.uiLanguage")}</span>
          <select className="acct-select" value={locale} onChange={event => setLocale(event.target.value)}>
            {locales.map(item => (
              <option key={item.code} value={item.code} lang={item.code}>{item.name}</option>
            ))}
          </select>
        </label>
        {money ? (
          <label className="acct-row">
            <Icon>payments</Icon>
            <span>{t("account.currency")}</span>
            <select className="acct-select" value={money.chosenCurrency} onChange={event => money.chooseCurrency(event.target.value)}>
              <option value="">{t("account.currencyAuto", { currency: money.autoCurrency })}</option>
              {DISPLAY_CURRENCIES.map(code => <option key={code} value={code}>{code}</option>)}
            </select>
          </label>
        ) : null}
        {authenticated && config.voices?.length ? <VoicePicker voices={config.voices} preview={Boolean(config.voicePreview)} /> : null}
        {showPush ? (
          <div className="acct-row">
            <Icon>notifications</Icon>
            <span>
              {t("account.push")}
              <small>
                {device.push === "unsupported" ? t("account.pushIos")
                  : device.push === "blocked" ? t("account.pushBlocked")
                  : t("account.pushHint")}
              </small>
            </span>
            {device.push === "on" || device.push === "off" ? (
              <button type="button" className={device.push === "on" ? "acct-quiet" : "acct-primary"} disabled={device.busy} onClick={device.togglePush}>
                {t(device.push === "on" ? "account.pushOff" : "account.pushOn")}
              </button>
            ) : null}
          </div>
        ) : null}
        {showInstall ? (
          <div className="acct-row">
            <Icon>install_mobile</Icon>
            <span>
              {t("account.install")}
              <small>{t("account.installHint")}</small>
            </span>
            <button type="button" className="acct-primary" onClick={installApp}>
              {t("account.installAction")}
            </button>
          </div>
        ) : null}
        {isAdmin ? (
          <button type="button" className="acct-row acct-row-link" onClick={onOpenSettings}>
            <Icon>tune</Icon>
            <span>{t("navigation.admin")}</span>
            <Icon>chevron_right</Icon>
          </button>
        ) : null}
      </section>

      {authenticated ? <InvitePanel onCopy={onCopy} /> : null}
      {authenticated ? <McpConnectPanel onCopy={onCopy} /> : null}

      <nav className="acct-legal" aria-label={t("account.legal")}>
        <a href="/terms/" target="_blank" rel="noopener">{t("account.terms")}</a>
        <a href="/privacy/" target="_blank" rel="noopener">{t("account.privacy")}</a>
      </nav>

      <Dialog open={installGuide} className="modal small-modal" onCancel={() => setInstallGuide(false)}>
        <div className="modal-card install-guide">
          <div className="modal-header">
            <div>
              <h2>{t("account.installGuideTitle")}</h2>
              <p>{t("account.installHint")}</p>
            </div>
            <button type="button" className="icon-button" onClick={() => setInstallGuide(false)} aria-label={t("dialogs.close")}>
              <Icon>close</Icon>
            </button>
          </div>
          <ol className="install-steps">
            {device.iosHint ? (
              <>
                <li><Icon>ios_share</Icon>{t("account.installIosStep1")}</li>
                <li><Icon>add_box</Icon>{t("account.installIosStep2")}</li>
              </>
            ) : (
              <>
                <li><Icon>more_vert</Icon>{t("account.installMenuStep1")}</li>
                <li><Icon>install_mobile</Icon>{t("account.installMenuStep2")}</li>
              </>
            )}
          </ol>
          <button type="button" className="primary-button" onClick={() => setInstallGuide(false)}>{t("account.installGuideDone")}</button>
        </div>
      </Dialog>
    </div>
  );
}
