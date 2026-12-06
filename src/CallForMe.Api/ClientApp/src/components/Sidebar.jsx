import { Brand } from "./Brand.jsx";
import { Icon } from "./Dialog.jsx";
import { HistoryPanel } from "./HistoryPanel.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";

export function Sidebar({
  calls,
  realCallsCount,
  activeCall,
  config,
  isAdmin,
  view,
  desktop,
  profile,
  onNewCall,
  onFindCall,
  onRefreshCalls,
  onSelectCall,
  onHideCall,
  onOpenSettings,
  onOpenHelp
}) {
  const { t } = useI18n();
  // On desktop Account and Wallet open in the main column, and the sidebar keeps showing the calls.
  const profileVisible = !desktop && (view === "account" || view === "wallet");
  const ready = !!config.readyForRealCalls;
  const setupReason = config.setupReason || t("setup.checkBeforeCall");

  return (
    <aside className="sidebar">
      <Brand />

      {!profileVisible ? (
        <div className="start-card">
          <h2>{t("start.title")}</h2>
          <p>{t("start.text")}</p>
          <ul>
            <li><Icon>dialpad</Icon>{t("start.pointMenu")}</li>
            <li><Icon>hourglass_top</Icon>{t("start.pointHold")}</li>
            <li><Icon>translate</Icon>{t("start.pointTranslate")}</li>
          </ul>
          <button type="button" className="primary-button" onClick={onNewCall}>
            <Icon>add_call</Icon>
            <span>{t("sidebar.newCall")}</span>
          </button>
          <button type="button" className="secondary-button find-call-button" onClick={onFindCall}>
            <Icon>travel_explore</Icon>
            <span>{t("sidebar.findCall")}</span>
          </button>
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
