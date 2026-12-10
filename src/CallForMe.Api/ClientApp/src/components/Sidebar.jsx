import { Brand } from "./Brand.jsx";
import { Icon } from "./Dialog.jsx";
import { HistoryPanel } from "./HistoryPanel.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";
import { setPrefill } from "../utils/redial.js";
import { callPrice, freeCallOffer, freeMinutes } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";

const startExamples = [
  { key: "bank", icon: "account_balance" },
  { key: "salon", icon: "content_cut" },
  { key: "doctor", icon: "stethoscope" },
  { key: "restaurant", icon: "restaurant" },
  { key: "parcel", icon: "package_2" },
  { key: "repair", icon: "handyman" }
];

export function Sidebar({
  calls,
  realCallsCount,
  activeCall,
  config,
  isAdmin,
  view,
  desktop,
  profile,
  guest = false,
  onTryFree,
  onNewCall,
  onFindCall,
  onRefreshCalls,
  onSelectCall,
  onHideCall,
  onOpenSettings,
  onOpenHelp,
  onHome
}) {
  const { t } = useI18n();
  // On desktop Account and Wallet open in the main column, and the sidebar keeps showing the calls.
  const profileVisible = !desktop && (view === "account" || view === "wallet");
  const ready = !!config.readyForRealCalls;
  const setupReason = config.setupReason || t("setup.checkBeforeCall");
  // A visitor without an account is told about the free first call, and gets one button straight to
  // signing up. Only when the server really gives it (see freeCallOffer).
  const freeSeconds = guest ? freeCallOffer(config) : 0;
  const offer = freeSeconds > 0;
  const freeBadge = offer ? <span className="free-badge"><Icon>redeem</Icon>{t("free.badge")}</span> : null;
  const freeButton = offer ? (
    <button type="button" className="primary-button free-button" data-try-free onClick={onTryFree}>
      <span>{t("free.cta")}</span>
      <Icon>arrow_forward</Icon>
    </button>
  ) : null;
  // The price stays in sight, after the free minutes.
  const freeTerms = offer ? (
    <p className="free-terms">
      <Icon>timer</Icon>
      <span>{t("free.terms", { minutes: freeMinutes(freeSeconds) })} <span>{t("free.then", { price: formatBalance(callPrice(config)) })}</span></span>
    </p>
  ) : null;

  return (
    <aside className="sidebar">
      {/* Desktop: the logo goes back to the start screen, as on any site. Phones have the Calls tab for that. */}
      <Brand onHome={desktop ? onHome : undefined} />

      {!profileVisible ? (
        <div className={offer ? "start-card has-offer" : "start-card"}>
          {freeBadge}
          <h2>{t("start.title")}</h2>
          <p>{t("start.text")}</p>
          {/* A guest's main button comes first, above the fold of a short in-app screen. */}
          {offer ? <div className="free-cta">{freeButton}{freeTerms}</div> : null}
          <ul>
            <li><Icon>dialpad</Icon>{t("start.pointMenu")}</li>
            <li><Icon>hourglass_top</Icon>{t("start.pointHold")}</li>
            <li><Icon>translate</Icon>{t("start.pointTranslate")}</li>
          </ul>
          {/* What people call about: a tap opens a new call with that goal written in. */}
          <div className="start-examples">
            <span className="start-examples-title">{t("start.examplesTitle")}</span>
            <div className="start-chips">
              {startExamples.map(example => (
                <button
                  key={example.key}
                  type="button"
                  className="start-chip"
                  onClick={() => {
                    setPrefill(t(`start.examples.${example.key}.prompt`));
                    onNewCall();
                  }}
                >
                  <Icon>{example.icon}</Icon>
                  <span>{t(`start.examples.${example.key}.label`)}</span>
                </button>
              ))}
            </div>
          </div>
          <button type="button" className={offer ? "secondary-button start-new-call" : "primary-button"} onClick={onNewCall}>
            <Icon>add_call</Icon>
            <span>{t("sidebar.newCall")}</span>
          </button>
          <button type="button" className="secondary-button find-call-button" onClick={onFindCall}>
            <Icon>travel_explore</Icon>
            <span>{t("sidebar.findCall")}</span>
          </button>
          {/* Phones: the history sits below the fold, under the navigation; this says it is there and goes to it. */}
          {realCallsCount > 0 ? (
            <button
              type="button"
              className="history-jump"
              onClick={() => document.querySelector(".sidebar .history-heading")?.scrollIntoView({ behavior: "smooth", block: "start" })}
            >
              <Icon>history</Icon>
              <span>{t("sidebar.historyJump", { count: realCallsCount })}</span>
              <Icon>expand_more</Icon>
            </button>
          ) : null}
        </div>
      ) : null}

      {/* Desktop: the same offer, above the call buttons (phones have it in the start card). */}
      {offer && !profileVisible ? (
        <div className="free-offer">
          {freeBadge}
          {freeTerms}
          {freeButton}
        </div>
      ) : null}

      {!profileVisible ? (
        <div className="call-actions">
          <button
            className="new-call-button"
            type="button"
            onClick={onNewCall}
            disabled={!ready}
            title={ready ? "" : setupReason}
          >
            <Icon>call</Icon>
            {t("sidebar.newCall")}
          </button>
          <button
            className="secondary-button find-call-button"
            type="button"
            onClick={onFindCall}
            disabled={!ready}
            title={ready ? "" : setupReason}
          >
            <Icon>travel_explore</Icon>
            {t("sidebar.findCall")}
          </button>
        </div>
      ) : null}

      {profileVisible ? profile : null}

      {isAdmin && !ready ? (
        <div className="setup-warning">
          <Icon>settings_alert</Icon>
          <div>
            <strong>{t("sidebar.setupTitle")}</strong>
            <p>{setupReason || t("sidebar.setupText")}</p>
            <button className="setup-link" type="button" onClick={onOpenSettings}>{t("sidebar.openSettings")}</button>
          </div>
        </div>
      ) : null}

      {!profileVisible ? (
        <HistoryPanel
          calls={calls}
          activeCall={activeCall}
          realCallsCount={realCallsCount}
          onRefresh={onRefreshCalls}
          onSelect={onSelectCall}
          onHide={onHideCall}
        />
      ) : null}

      <div className="sidebar-bottom">
        <button className="help-button" type="button" onClick={onOpenHelp}>
          <Icon>help</Icon>
          {t("sidebar.help")}
        </button>
      </div>
    </aside>
  );
}
