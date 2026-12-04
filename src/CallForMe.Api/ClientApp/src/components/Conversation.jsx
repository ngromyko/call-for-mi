import { useEffect, useRef } from "react";
import { CallSummary } from "./CallSummary.jsx";
import { callStatusMeta, isLive, shouldShowTranslation, speakerName, statusName, systemMessage } from "../utils/callState.js";
import { formatTime } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";

export function Conversation({ call, config, isAdmin, onEnsureSummary }) {
  const { t } = useI18n();
  const ref = useRef(null);
  const transcript = call?.transcript || [];
  const terminalStatus = call && !isLive(call) ? callStatusMeta(call, t) : null;

  useEffect(() => {
    if (ref.current) {
      ref.current.scrollTop = ref.current.scrollHeight;
    }
  }, [transcript.length, call?.id]);

  useEffect(() => {
    if (call && !isLive(call) && transcript.length && !call.summary) {
      onEnsureSummary(call);
    }
  }, [call, onEnsureSummary, transcript.length]);

  const emptyTitle = terminalStatus ? terminalStatus.text : (config.readyForRealCalls ? t("conversation.emptyReadyTitle") : t("conversation.emptySetupTitle"));
  const emptyText = terminalStatus
    ? (statusName(call.status) === "NoAnswer" ? t("conversation.emptyNoAnswer") : call.error || t("conversation.emptyNoConversation"))
    : config.readyForRealCalls
      ? t("conversation.emptyReadyText")
      : isAdmin
        ? `${config.setupReason || t("setup.checkBeforeCall")} ${t("sidebar.openSettings")}.`
        : `${config.setupReason || t("setup.adminOnly")}`;

  return (
    <>
      <div className="pinned-summary" hidden={!call || isLive(call)}>
        <CallSummary call={call} />
      </div>
      <div className={`conversation ${transcript.length ? "has-messages" : ""}`} ref={ref} aria-live="polite">
        {transcript.length ? transcript.map(entry => (
          <Message key={entry.id || `${entry.timestamp}-${entry.text}`} entry={entry} call={call} />
        )) : (
          <div className="empty-state">
            <div>
              <span className="material-symbols-rounded">phone_in_talk</span>
              <strong>{emptyTitle}</strong>
              <span>{emptyText}</span>
            </div>
          </div>
        )}
      </div>
    </>
  );
}

function Message({ entry, call }) {
  const { t } = useI18n();
  const speaker = speakerName(entry);
  if (speaker === "System") {
    const system = systemMessage(entry, t);
    return (
      <div className={`system-message source-${entry.source || "info"}`}>
        <span className="material-symbols-rounded" aria-hidden="true">{system.icon}</span>
        <span>{system.text}</span>
      </div>
    );
  }

  const assistant = speaker === "Assistant";
  return (
    <div className={`message-row ${assistant ? "assistant" : "remote"}`}>
      {!assistant ? <span className="speaker-avatar material-symbols-rounded">person</span> : null}
      <div className="message-wrap">
        <div className="message-meta">
          <span>{assistant
            ? (entry.source === "operator" ? t("conversation.speakerYou") : t("conversation.speakerAssistant"))
            : t("conversation.speakerRemote")}</span>
          <time>{formatTime(entry.timestamp)}</time>
        </div>
        <div className="message-bubble">
          {shouldShowTranslation(entry, call) ? (
            <>
              <div className="message-original">{entry.translation}</div>
              <div className="message-translation">{entry.text}</div>
            </>
          ) : (
            <div className="message-original">{entry.text}</div>
          )}
        </div>
        {entry.interrupted ? (
          <div className="message-note">
            <span className="material-symbols-rounded" aria-hidden="true">front_hand</span>
            <span>{entry.heardText
              ? t("conversation.interruptedHeard", { text: entry.heardText })
              : t("conversation.interrupted")}</span>
          </div>
        ) : null}
      </div>
    </div>
  );
}
