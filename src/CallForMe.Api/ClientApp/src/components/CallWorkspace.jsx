import { Brand } from "./Brand.jsx";
import { CallHeader } from "./CallHeader.jsx";
import { CallStatusBanner } from "./CallStatusBanner.jsx";
import { Conversation } from "./Conversation.jsx";
import { HistoryPanel } from "./HistoryPanel.jsx";
import { LiveStatusBar } from "./LiveStatusBar.jsx";
import { ReplyArea } from "./ReplyArea.jsx";
import { TrialBar } from "./TrialBar.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";

export function CallWorkspace({
  call,
  calls,
  realCallsCount,
  config,
  balance,
  isAdmin,
  elapsedSeconds,
  draft,
  onDraftChange,
  onRefreshCalls,
  onSelectCall,
  onHideCall,
  onSendMessage,
  onTrialLine,
  onToggleAutoPilot,
  onEndCall,
  onEnsureSummary,
  onRedial,
  onTopUp,
  onBack
}) {
  const { t } = useI18n();
  return (
    <main className="main">
      <Brand className="screen-brand" />
      <CallHeader call={call} config={config} elapsedSeconds={elapsedSeconds} onBack={onBack} />
      <section className="mobile-home-history" aria-label={t("sidebar.history")}>
        <HistoryPanel
          calls={calls}
          activeCall={call}
          realCallsCount={realCallsCount}
          onRefresh={onRefreshCalls}
          onSelect={onSelectCall}
          onHide={onHideCall}
        />
      </section>
      <section className="conversation-card">
        <LiveStatusBar call={call} elapsedSeconds={elapsedSeconds} />
        <CallStatusBanner call={call} />
        <Conversation call={call} config={config} balance={balance} isAdmin={isAdmin} onEnsureSummary={onEnsureSummary} onRedial={onRedial} onTopUp={onTopUp} />
        <TrialBar call={call} onTrialLine={onTrialLine} />
        <ReplyArea
          call={call}
          draft={draft}
          onDraftChange={onDraftChange}
          onSendMessage={onSendMessage}
          onToggleAutoPilot={onToggleAutoPilot}
          onEndCall={onEndCall}
        />
      </section>
    </main>
  );
}
