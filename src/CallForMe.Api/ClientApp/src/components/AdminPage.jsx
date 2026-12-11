import { AdminUsers } from "./admin/AdminUsers.jsx";
import { VisitStepsPanel } from "./admin/VisitStepsPanel.jsx";
import { AdminPayments } from "./admin/AdminPayments.jsx";
import { RehearsalPanel } from "./admin/RehearsalPanel.jsx";
import { MissingBox } from "./admin/MissingBox.jsx";
import { OpenAiSettings } from "./admin/OpenAiSettings.jsx";
import { PromoSettings } from "./admin/PromoSettings.jsx";
import { PartnerSettings } from "./admin/PartnerSettings.jsx";
import { EconomicsPanel } from "./admin/EconomicsPanel.jsx";
import { SettingsStatus } from "./admin/SettingsStatus.jsx";
import { StripeSettings } from "./admin/StripeSettings.jsx";
import { TonSettings } from "./admin/TonSettings.jsx";
import { TwilioSettings } from "./admin/TwilioSettings.jsx";
import { TelegramBotSettings } from "./admin/TelegramBotSettings.jsx";
import { CallVoiceSettings } from "./admin/CallVoiceSettings.jsx";
import { AdminGroup } from "./admin/AdminCard.jsx";
import { GoogleSettings } from "./admin/GoogleSettings.jsx";
import { FacebookSettings } from "./admin/FacebookSettings.jsx";
import { MetaConversionsSettings } from "./admin/MetaConversionsSettings.jsx";
import { UsdtSettings } from "./admin/UsdtSettings.jsx";
import { Brand } from "./Brand.jsx";
import { Icon } from "./Dialog.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";
import { useState } from "react";

const setupCommandTemplate = `dotnet user-secrets init --project src/CallForMe.Api
dotnet user-secrets set "Twilio:Enabled" "true" --project src/CallForMe.Api
dotnet user-secrets set "Twilio:AccountSid" "ACxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx" --project src/CallForMe.Api
dotnet user-secrets set "Twilio:AuthToken" "your_twilio_auth_token" --project src/CallForMe.Api
dotnet user-secrets set "Twilio:FromNumber" "+1234567890" --project src/CallForMe.Api
dotnet user-secrets set "Twilio:PublicBaseUrl" "https://your-public-url.example" --project src/CallForMe.Api
dotnet user-secrets set "AI:Enabled" "true" --project src/CallForMe.Api
dotnet user-secrets set "AI:ApiKey" "sk-..." --project src/CallForMe.Api`;

export function AdminPage({
  open,
  auth,
  config,
  isAdmin,
  users,
  promoCodes,
  tonPayments,
  onClose,
  onOpenAuth,
  onRefreshUsers,
  onSaveOpenAi,
  onSaveTwilio,
  onCheckTwilio,
  onSaveTon,
  onSaveUsdt,
  onSaveStripe,
  onSaveVoice,
  onSaveGoogle,
  onSaveFacebook,
  onSaveMetaConversions,
  onSaveTelegramBot,
  onSaveCallEngine,
  onCreatePromo,
  onTogglePromo
}) {
  const { t } = useI18n();
  const [activeTab, setActiveTab] = useState("overview");
  const [unlocked, setUnlocked] = useState(false);
  const tabs = [
    ["overview", "dashboard", t("admin.tabOverview")],
    ["payments", "account_balance_wallet", t("admin.tabPayments")],
    ["promo", "sell", t("admin.tabPromo")],
    ["tests", "science", t("admin.tabTests")],
    ["system", unlocked ? "lock_open" : "lock", t("admin.tabSystem")]
  ];
  // The system tab holds what the whole service runs on (keys, engines, sign-in, payment connectors).
  // It opens locked every time, so nothing there gets changed by a stray tap.
  const selectTab = id => {
    setActiveTab(id);
    if (id !== "system") setUnlocked(false);
  };

  return (
    <section className="admin-page" hidden={!open}>
      <div className="admin-page-inner">
        <Brand className="screen-brand" />
        <div className="admin-page-header">
          <div>
            <span className="eyebrow">{t("admin.eyebrow")}</span>
            <h2>{t("admin.title")}</h2>
            <p>{t("admin.help")}</p>
          </div>
          <button type="button" className="icon-button" onClick={onClose} aria-label={t("admin.back")}>
            <Icon>arrow_back</Icon>
          </button>
        </div>

        {isAdmin ? (
          <>
            <div className="admin-tabs" role="tablist" aria-label={t("admin.tabsLabel")}>
              {tabs.map(([id, icon, label]) => (
                <button
                  key={id}
                  type="button"
                  className={activeTab === id ? "active" : ""}
                  role="tab"
                  aria-selected={activeTab === id}
                  aria-controls={`admin-panel-${id}`}
                  id={`admin-tab-${id}`}
                  onClick={() => selectTab(id)}
                >
                  <Icon>{icon}</Icon>
                  <span>{label}</span>
                </button>
              ))}
            </div>

            <div
              id="admin-panel-overview"
              className="admin-tab-panel"
              role="tabpanel"
              aria-labelledby="admin-tab-overview"
              hidden={activeTab !== "overview"}
            >
              <SettingsStatus config={config} onCheckTwilio={onCheckTwilio} />
              <MissingBox config={config} />
              <VisitStepsPanel active={open && activeTab === "overview"} />
              <AdminUsers users={users} onRefresh={onRefreshUsers} />
            </div>

            <div
              id="admin-panel-payments"
              className="admin-tab-panel"
              role="tabpanel"
              aria-labelledby="admin-tab-payments"
              hidden={activeTab !== "payments"}
            >
              <EconomicsPanel active={open && activeTab === "payments"} />
              <AdminPayments payments={tonPayments} />
            </div>

            <div
              id="admin-panel-promo"
              className="admin-tab-panel"
              role="tabpanel"
              aria-labelledby="admin-tab-promo"
              hidden={activeTab !== "promo"}
            >
              <PromoSettings users={users} promoCodes={promoCodes} onCreate={onCreatePromo} onToggle={onTogglePromo} />
              <PartnerSettings active={open && activeTab === "promo"} />
            </div>

            <div
              id="admin-panel-tests"
              className="admin-tab-panel"
              role="tabpanel"
              aria-labelledby="admin-tab-tests"
              hidden={activeTab !== "tests"}
            >
              <RehearsalPanel active={open && activeTab === "tests"} />
            </div>

            <div
              id="admin-panel-system"
              className="admin-tab-panel"
              role="tabpanel"
              aria-labelledby="admin-tab-system"
              hidden={activeTab !== "system"}
            >
              {unlocked ? (
                <>
                  <div className="admin-lock-bar">
                    <Icon>warning</Icon>
                    <span>{t("admin.systemUnlocked")}</span>
                    <button type="button" className="secondary-button" onClick={() => setUnlocked(false)}>
                      <Icon>lock</Icon>
                      {t("admin.systemLock")}
                    </button>
                  </div>
                  <AdminGroup title={t("admin.groupCalls")}>
                    <CallVoiceSettings config={config} onSaveVoice={onSaveVoice} onSaveCallEngine={onSaveCallEngine} />
                  </AdminGroup>
                  <AdminGroup title={t("admin.groupConnections")}>
                    <TwilioSettings config={config} onSave={onSaveTwilio} onCheck={onCheckTwilio} />
                    <OpenAiSettings config={config} onSave={onSaveOpenAi} />
                  </AdminGroup>
                  <AdminGroup title={t("admin.groupSignIn")}>
                    <GoogleSettings config={config} onSave={onSaveGoogle} />
                    <FacebookSettings config={config} onSave={onSaveFacebook} />
                    <TelegramBotSettings config={config} onSave={onSaveTelegramBot} />
                  </AdminGroup>
                  <AdminGroup title={t("admin.groupAds")}>
                    <MetaConversionsSettings config={config} onSave={onSaveMetaConversions} />
                  </AdminGroup>
                  <AdminGroup title={t("admin.groupPaymentConnectors")}>
                    <StripeSettings config={config} onSave={onSaveStripe} />
                    <TonSettings config={config} onSave={onSaveTon} />
                    <UsdtSettings config={config} onSave={onSaveUsdt} />
                  </AdminGroup>
                  <div className="settings-section collapsed-help admin-commands-panel">
                    <details>
                      <summary>{t("admin.commands")}</summary>
                      <pre>{setupCommandTemplate}</pre>
                    </details>
                  </div>
                </>
              ) : (
                <div className="settings-section admin-lock-card">
                  <Icon>lock</Icon>
                  <h3>{t("admin.systemTitle")}</h3>
                  <p>{t("admin.systemHelp")}</p>
                  <button type="button" className="primary-button" onClick={() => setUnlocked(true)}>
                    <Icon>lock_open</Icon>
                    {t("admin.systemUnlock")}
                  </button>
                </div>
              )}
            </div>
          </>
        ) : (
          <AdminAccessGate authenticated={auth?.authenticated} onOpenAuth={onOpenAuth} />
        )}
      </div>
    </section>
  );
}

function AdminAccessGate({ authenticated, onOpenAuth }) {
  const { t } = useI18n();

  return (
    <section className="settings-section">
      <div className="settings-section-heading">
        <div>
          <h3>{t("admin.title")}</h3>
          <p>{authenticated ? t("setup.adminOnlySettings") : t("setup.loginAsAdmin")}</p>
        </div>
        {!authenticated ? (
          <button type="button" className="primary-button" onClick={() => onOpenAuth?.("login")}>
            <Icon>login</Icon>
            {t("auth.login")}
          </button>
        ) : null}
      </div>
    </section>
  );
}
