import { useEffect, useMemo, useRef, useState } from "react";
import { CallSummary } from "./CallSummary.jsx";
import { callStatusMeta, isDemoCall, isLive, shouldShowTranslation, speakerName, statusName, systemMessage } from "../utils/callState.js";
import { formatTime } from "../utils/format.js";
import { useLivePartial } from "../utils/livePartial.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// Speech-to-text delivers the other side one sentence at a time; shown as separate bubbles it reads like a chat
// flood. Consecutive lines of the other side (nothing said or done in between) are shown as one bubble.
function groupRemoteLines(transcript) {
  const groups = [];
  for (const entry of transcript) {
    const last = groups[groups.length - 1];
    if (last && speakerName(entry) === "Remote" && speakerName(last) === "Remote" &&
        (last.speakerName || "") === (entry.speakerName || "")) {
      groups[groups.length - 1] = {
        ...last,
        text: `${last.text} ${entry.text}`,
        translation: last.translation || entry.translation
          ? `${last.translation || last.text} ${entry.translation || entry.text}`
          : last.translation
      };
    } else {
      groups.push(entry);
    }
  }
  return groups;
}

export function Conversation({ call, config, isAdmin, onEnsureSummary, onRedial }) {
  const { t } = useI18n();
  const ref = useRef(null);
  const rawTranscript = call?.transcript || [];
  const transcript = useMemo(() => groupRemoteLines(rawTranscript), [rawTranscript]);
  const livePartial = useLivePartial(isLive(call) ? call?.id : null);
  const terminalStatus = call && !isLive(call) ? callStatusMeta(call, t) : null;
  // A finished call leads with its result; the conversation itself opens on demand.
  // The example call stays open: it is there to show what a conversation looks like.
  const finished = !!call && !isLive(call);
  const collapsible = finished && rawTranscript.length > 0 && !isDemoCall(call);
  const [openFor, setOpenFor] = useState(null);
  const transcriptOpen = !collapsible || openFor === call?.id;

  useEffect(() => {
    if (ref.current) {
      ref.current.scrollTop = ref.current.scrollHeight;
    }
  }, [rawTranscript.length, call?.id, livePartial]);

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
        <CallSummary
          call={call}
          transcriptOpen={transcriptOpen}
          onToggleTranscript={collapsible ? () => setOpenFor(transcriptOpen ? null : call.id) : null}
          onRedial={onRedial}
        />
      </div>
      <div
        className={`conversation ${transcript.length ? "has-messages" : ""}`}
        ref={ref}
        aria-live="polite"
        hidden={!transcriptOpen}
      >
        {transcript.length ? transcript.map(entry => (
          <Message key={entry.id || `${entry.timestamp}-${entry.text}`} entry={entry} call={call} />
        )) : livePartial ? null : (
          <div className="empty-state">
            <div>
              <span className="material-symbols-rounded">phone_in_talk</span>
              <strong>{emptyTitle}</strong>
              <span>{emptyText}</span>
            </div>
          </div>
        )}
        {livePartial ? (
          <div className="message-row remote live-partial">
            <span className="speaker-avatar material-symbols-rounded">person</span>
            <div className="message-wrap">
              <div className="message-meta"><span>{call?.agent?.remoteName || t("conversation.speakerRemote")}</span></div>
              <div className="message-bubble">
                <div className="message-original">{livePartial}<span className="live-caret" aria-hidden="true" /></div>
              </div>
            </div>
          </div>
        ) : null}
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
    <div className={`message-row ${assistant ? "assistant" : "remote"} ${entry.source === "operator" ? "operator" : ""}`}>
      {!assistant ? <span className="speaker-avatar material-symbols-rounded">person</span> : null}
      <div className="message-wrap">
        <div className="message-meta">
          <span>{assistant
            ? (entry.source === "operator" ? t("conversation.speakerYou") : t("conversation.speakerAssistant"))
            : (entry.speakerName || t("conversation.speakerRemote"))}</span>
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
