import { lazy, Suspense } from "react";
import { Toast } from "./Toast.jsx";
import { CookieConsent } from "./CookieConsent.jsx";

// Only admins open it, so it is not part of everyone's download.
const AdminPage = lazy(() => import("./AdminPage.jsx").then(module => ({ default: module.AdminPage })));
import { setRedial } from "../utils/redial.js";
import { AuthDialog } from "./AuthDialog.jsx";
import { CallWorkspace } from "./CallWorkspace.jsx";
import { HelpDialog } from "./HelpDialog.jsx";
import { MobileNavigation } from "./MobileNavigation.jsx";
import { NewCallDialog } from "./NewCallDialog.jsx";
import { ProfileView } from "./ProfileView.jsx";
import { Sidebar } from "./Sidebar.jsx";
import { useIsDesktop } from "../hooks/useIsDesktop.js";
import { useProcessingPayments } from "../hooks/useProcessingPayments.js";
import { localizeDemoCall } from "../data/demoCall.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { setUserAvatar } from "../utils/userAvatar.js";
import { useEffect, useState } from "react";

export function AppView({ app }) {
  const desktop = useIsDesktop();
  const { locale } = useI18n();
  // The profile photo from Google, Facebook or Telegram sign-in, if the server saved one.
  const userId = app.auth?.authenticated ? app.auth.user?.id : null;
  useEffect(() => {
    setUserAvatar(userId ? `/api/account/avatar?u=${userId}` : null);
  }, [userId]);
  // The sample call speaks the site language, like the rest of the interface: a real recorded call in that
  // language when the server has one, the written sample until then.
  const [recordedDemo, setRecordedDemo] = useState(null);
  const showsDemo = app.activeCall?.isDemo || app.visibleCalls.some(call => call?.isDemo);
  useEffect(() => {
    if (!showsDemo) return undefined;
    let current = true;
    setRecordedDemo(null);
    fetch(`/api/demo-call?locale=${encodeURIComponent(locale)}`)
      .then(response => (response.ok ? response.json() : null))
      .then(data => { if (current && data?.transcript?.length) setRecordedDemo({ ...data, locale }); })
      .catch(() => {});
    return () => { current = false; };
  }, [locale, showsDemo]);
  const activeCall = localizeDemoCall(app.activeCall, locale, recordedDemo);
  const visibleCalls = app.visibleCalls.map(call => localizeDemoCall(call, locale, recordedDemo));
  const payments = useProcessingPayments(!!app.auth?.authenticated, app.tonPayments, app.paymentActions.refreshTonDeposits);
  const profileView = app.mobileView === "account" || app.mobileView === "wallet";
  const profile = (
    <ProfileView
      view={app.mobileView}
      auth={app.auth}
      balance={app.balance}
      config={app.config}
      isAdmin={app.isAdmin}
      money={app.money}
      tonPayments={app.tonPayments}
      processingPayments={payments.processing}
      checkingPayments={payments.checking}
      onOpenAuth={app.openAuth}
      onLogout={app.logout}
      onOpenSettings={app.openSettings}
      onOpenTopup={() => app.setMobileView("wallet")}
      onRedeemPromo={app.paymentActions.redeemPromo}
      onRefreshPayments={payments.refresh}
      onCopyAddress={app.paymentActions.copyPaymentAddress}
      onCopyComment={app.paymentActions.copyPaymentComment}
    />
  );

  if (app.mobileView === "admin") {
    return (
      <>
        <Suspense fallback={null}>
        <AdminPage
          open
          auth={app.auth}
          config={app.config}
          isAdmin={app.isAdmin}
          users={app.admin.users}
          promoCodes={app.admin.promoCodes}
          tonPayments={app.admin.tonPayments}
          onClose={app.closeAdminPanel}
          onOpenAuth={app.openAuth}
          onRefreshConfig={app.admin.actions.refreshConfig}
          onRefreshUsers={app.admin.actions.refreshAdminUsers}
          onSaveOpenAi={app.admin.actions.saveOpenAi}
          onSaveTwilio={app.admin.actions.saveTwilio}
          onCheckTwilio={app.admin.actions.checkTwilio}
          onSaveTon={app.admin.actions.saveTon}
          onSaveUsdt={app.admin.actions.saveUsdt}
          onSaveStripe={app.admin.actions.saveStripe}
          onSaveVoice={app.admin.actions.saveVoice}
          onSaveGoogle={app.admin.actions.saveGoogle}
          onSaveFacebook={app.admin.actions.saveFacebook}
          onSaveMetaConversions={app.admin.actions.saveMetaConversions}
          onSaveTelegramBot={app.admin.actions.saveTelegramBot}
          onSaveCallEngine={app.admin.actions.saveCallEngine}
          onCreatePromo={app.admin.actions.createPromo}
          onTogglePromo={app.admin.actions.togglePromo}
        />
        </Suspense>
        <AuthDialog
          open={app.authDialog.open}
          mode={app.authDialog.mode}
          config={app.config}
          submitting={app.authSubmitting}
          onModeChange={mode => app.setAuthDialog(current => ({ ...current, mode }))}
          onClose={app.closeAuth}
          onSubmit={app.submitAuth}
          onTelegramSubmit={app.submitTelegramAuth}
          onGoogleSubmit={app.submitGoogleAuth}
          onFacebookSubmit={app.submitFacebookAuth}
        />
        <Toast message={app.toast} type={app.toastType} />
      </>
    );
  }

  return (
    <>
      <div className="app-shell">
        <Sidebar
          calls={visibleCalls}
          realCallsCount={app.calls.length}
          activeCall={activeCall}
          config={app.config}
          isAdmin={app.isAdmin}
          view={app.mobileView}
          desktop={desktop}
          profile={profile}
          guest={app.authChecked && !app.auth?.authenticated}
          onTryFree={() => app.openAuth("login", "try")}
          onNewCall={app.callActions.openNewCall}
          onFindCall={app.callActions.openFindCall}
          onRefreshCalls={app.onRefreshCalls}
          onSelectCall={app.callActions.selectCall}
          onHideCall={app.callActions.hideCall}
          onOpenSettings={app.openSettings}
          onOpenHelp={() => app.setHelpOpen(true)}
          onHome={() => {
            app.setNewCallOpen(false);
            app.setMobileView("history");
          }}
        />
        {desktop && profileView ? <main className="main profile-main">{profile}</main> : null}
        <CallWorkspace
          call={activeCall}
          calls={visibleCalls}
          realCallsCount={app.calls.length}
          config={app.config}
          balance={app.balance}
          isAdmin={app.isAdmin}
          elapsedSeconds={app.elapsedSeconds}
          draft={app.draft}
          onDraftChange={app.setDraft}
          onRefreshCalls={app.onRefreshCalls}
          onSelectCall={app.callActions.selectCall}
          onHideCall={app.callActions.hideCall}
          onSendMessage={app.callActions.sendMessage}
          onTrialLine={app.callActions.sendTrialLine}
          onToggleAutoPilot={app.callActions.toggleAutoPilot}
          onEndCall={app.callActions.endCall}
          onEnsureSummary={app.callActions.ensureSummary}
          onBack={() => app.setMobileView("history")}
          onRedial={call => {
            setRedial(call);
            app.callActions.openNewCall();
          }}
          onTopUp={() => app.setMobileView("wallet")}
        />
      </div>

      <MobileNavigation
        view={app.newCallOpen && app.newCallMode === "batch" ? "find" : app.mobileView}
        isAdmin={app.isAdmin}
        ready={app.ready}
        onChangeView={view => {
          // Find stays open under the navigation; another tab closes it.
          app.setNewCallOpen(false);
          app.setMobileView(view);
        }}
        onNewCall={app.callActions.openNewCall}
        onFindCall={app.callActions.openFindCall}
      />

      <NewCallDialog
        open={app.newCallOpen}
        mode={app.newCallMode}
        config={app.config}
        balance={app.balance}
        isAdmin={app.isAdmin}
        guest={!app.auth?.authenticated}
        calls={app.calls}
        submitting={app.newCallSubmitting}
        onClose={() => app.setNewCallOpen(false)}
        onSubmit={app.callActions.submitNewCall}
        onTrial={app.callActions.submitTrial}
        onTopUp={() => app.setMobileView("wallet")}
        onSubmitBatch={app.callActions.submitBatch}
        onSignIn={() => { app.setNewCallOpen(false); app.openAuth(null, "call"); }}
      />
      <AuthDialog
        open={app.authDialog.open}
        mode={app.authDialog.mode}
        config={app.config}
        submitting={app.authSubmitting}
        onModeChange={mode => app.setAuthDialog(current => ({ ...current, mode }))}
        onClose={app.closeAuth}
        onSubmit={app.submitAuth}
        onTelegramSubmit={app.submitTelegramAuth}
          onGoogleSubmit={app.submitGoogleAuth}
          onFacebookSubmit={app.submitFacebookAuth}
      />
      <HelpDialog open={app.helpOpen} onClose={() => app.setHelpOpen(false)} />
      <Toast message={app.toast} type={app.toastType} />
      <CookieConsent />
    </>
  );
}
