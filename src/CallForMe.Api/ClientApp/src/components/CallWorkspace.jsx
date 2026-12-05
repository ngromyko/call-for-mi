import { Brand } from "./Brand.jsx";
import { CallHeader } from "./CallHeader.jsx";
import { CallStatusBanner } from "./CallStatusBanner.jsx";
import { Conversation } from "./Conversation.jsx";
import { HistoryPanel } from "./HistoryPanel.jsx";
import { LiveStatusBar } from "./LiveStatusBar.jsx";
import { ReplyArea } from "./ReplyArea.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";

export function CallWorkspace({
  call,
  calls,
  realCallsCount,
  config,
  isAdmin,
  elapsedSeconds,
  draft,
  onDraftChange,
  onRefreshCalls,
  onSelectCall,
  onHideCall,
  onSendMessage,
  onToggleAutoPilot,
  onEndCall,
  onEnsureSummary,
  onRedial
}) {
  const { t } = useI18n();
  return (
    <main className="main">
      <Brand className="screen-brand" />
      <CallHeader call={call} config={config} elapsedSeconds={elapsedSeconds} />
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
        <div className="call-energy" aria-hidden="true">
          <span /><span /><span /><span /><span />
          <span /><span /><span /><span /><span />
          <span /><span /><span /><span /><span />
        </div>
        <LiveStatusBar call={call} elapsedSeconds={elapsedSeconds} />
        <CallStatusBanner call={call} />
        <Conversation call={call} config={config} isAdmin={isAdmin} onEnsureSummary={onEnsureSummary} onRedial={onRedial} />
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
