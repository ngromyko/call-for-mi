import { ConversationCats } from "./ConversationCats.jsx";
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { CallSummary, resultKind } from "./CallSummary.jsx";
import { callErrorText, callStatusMeta, isLive, shouldShowTranslation, speakerName, statusName, systemMessage, TRANSLATION_WAIT_MS, translationPending } from "../utils/callState.js";
import { formatDuration, formatTime } from "../utils/format.js";
import { useLivePartial } from "../utils/livePartial.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { UserPhoto } from "../utils/userAvatar.js";
import { callLanguageName } from "../data/languages.js";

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

export function Conversation({ call, config, balance, isAdmin, onEnsureSummary, onRedial, onTopUp }) {
  const { t } = useI18n();
  const ref = useRef(null);
  const rawTranscript = call?.transcript || [];
  const transcript = useMemo(() => groupRemoteLines(rawTranscript), [rawTranscript]);
  const livePartial = useLivePartial(isLive(call) ? call?.id : null);
  const terminalStatus = call && !isLive(call) ? callStatusMeta(call, t) : null;
  // What the call already had when it was opened arrives with the screen; only what comes in while it is watched
  // eases in on its own. Otherwise every line and the result card would animate at once, against the screen's own move.
  const opened = useRef(null);
  if (opened.current?.id !== (call?.id ?? null)) {
    opened.current = { id: call?.id ?? null, lines: transcript.length, result: resultKind(call) };
  }

  // Before paint, so an opened call does not flash its first lines and then jump to the newest.
  useLayoutEffect(() => {
    if (ref.current) {
      ref.current.scrollTop = ref.current.scrollHeight;
    }
  }, [rawTranscript.length, call?.id, livePartial]);

  useEffect(() => {
    if (call && !isLive(call) && transcript.length && !call.summary) {
      onEnsureSummary(call);
    }
  }, [call, onEnsureSummary, transcript.length]);

  // A call that is on but has no words yet (a rehearsal just started): not "no line is open yet".
  const liveStatus = call && isLive(call) ? callStatusMeta(call, t) : null;
  const emptyTitle = terminalStatus ? terminalStatus.text : liveStatus ? liveStatus.text : (config.readyForRealCalls ? t("conversation.emptyReadyTitle") : t("conversation.emptySetupTitle"));
  const emptyText = terminalStatus
    ? (statusName(call.status) === "NoAnswer" ? t("conversation.emptyNoAnswer") : callErrorText(call.error, t) || t("conversation.emptyNoConversation"))
    : liveStatus
      ? t("conversation.emptyLiveText")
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
          config={config}
          balance={balance}
          onRedial={onRedial}
          onTopUp={onTopUp}
          openedWith={opened.current.result}
        />
      </div>
      <div className="conversation-stage">
      <ConversationCats call={call} />
      <div
        className={`conversation ${transcript.length ? "has-messages" : ""}`}
        ref={ref}
        aria-live="polite"
      >
        {transcript.length ? withHoldGaps(transcript).map(({ entry, index, holdSeconds }) => (
          <Message key={entry.id || `${entry.timestamp}-${entry.text}`} entry={entry} call={call} holdSeconds={holdSeconds} settled={index < opened.current.lines} />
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
                {call?.userLanguage && call.language !== call.userLanguage ? (
                  // Same layout the finished line will have, so the words do not jump when it lands.
                  <>
                    <div className="message-original message-translating" aria-label={t("conversation.translating")}>
                      <span className="translating-dots" aria-hidden="true"><i /><i /><i /></span>
                    </div>
                    <div className="message-translation">{livePartial}<span className="live-caret" aria-hidden="true" /></div>
                  </>
                ) : (
                  <div className="message-original">{livePartial}<span className="live-caret" aria-hidden="true" /></div>
                )}
              </div>
            </div>
          </div>
        ) : null}
      </div>
      </div>
    </>
  );
}

function Message({ entry, call, holdSeconds, settled }) {
  const { t } = useI18n();
  const speaker = speakerName(entry);
  if (speaker === "System") {
    const system = systemMessage(entry, t);
    return (
      <div className={`system-message source-${entry.source || "info"}${settled ? " settled" : ""}`}>
        <span className="material-symbols-rounded" aria-hidden="true">{system.icon}</span>
        <span>{system.text}</span>
        {/* "The wait is over" says how long the hold lasted. */}
        {holdSeconds != null ? (
          <time className="system-duration" aria-label={t("system.holdLasted", { time: formatDuration(holdSeconds) })}>{formatDuration(holdSeconds)}</time>
        ) : null}
      </div>
    );
  }

  const assistant = speaker === "Assistant";
  return (
    <SpokenMessage entry={entry} call={call} assistant={assistant} settled={settled} t={t} />
  );
}

function SpokenMessage({ entry, call, assistant, settled, t }) {
  const pending = useTranslationPending(entry, call);
  return (
    <div className={`message-row ${assistant ? "assistant" : "remote"} ${entry.source === "operator" ? "operator" : ""} ${settled ? "settled" : ""}`}>
      {!assistant ? <span className="speaker-avatar material-symbols-rounded">person</span> : null}
      <div className="message-wrap">
        <div className="message-meta">
          <span>{assistant
            ? (entry.source === "operator" ? t("conversation.speakerYou") : t("conversation.speakerAssistant"))
            : (entry.speakerName || t("conversation.speakerRemote"))}</span>
          <time>{formatTime(entry.timestamp)}</time>
        </div>
        <div className="message-bubble">
          {pending ? (
            <>
              <div className="message-original message-translating" aria-label={t("conversation.translating")}>
                <span className="translating-dots" aria-hidden="true"><i /><i /><i /></span>
              </div>
              <div className="message-translation">{entry.text}</div>
            </>
          ) : shouldShowTranslation(entry, call) ? (
            <>
              {/* Top: the translation for the user. Bottom: the words as they were said on the call. */}
              <div className="message-original">
                {/* The translation is marked with the translate sign and the user's language. */}
                <span className="lang-code is-translation" title={t("conversation.tagTranslation")} aria-label={t("conversation.tagTranslation")}>
                  <span className="material-symbols-rounded" aria-hidden="true">translate</span>
                </span>
                {entry.translation}
              </div>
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
      {/* The user's own words (sent through the assistant) carry their photo, when there is one. */}
      {assistant && entry.source === "operator" ? <UserPhoto className="speaker-avatar user-photo" /> : null}
    </div>
  );
}

// True while a fresh line waits for its translation; turns false by itself when the wait runs out.
function useTranslationPending(entry, call) {
  const [now, setNow] = useState(() => Date.now());
  const pending = translationPending(entry, call, now);
  useEffect(() => {
    if (!pending) return undefined;
    const left = Date.parse(entry.timestamp) + TRANSLATION_WAIT_MS - Date.now();
    const timer = window.setTimeout(() => setNow(Date.now()), Math.max(0, left) + 50);
    return () => window.clearTimeout(timer);
  }, [pending, entry.timestamp]);
  return pending;
}

// Each "the wait is over" line learns how long the hold before it lasted.
function withHoldGaps(transcript) {
  let holdStart = null;
  return transcript.map((entry, index) => {
    let holdSeconds = null;
    if (entry.source === "hold-start") holdStart = entry.timestamp;
    else if (entry.source === "hold-end" && holdStart) {
      const seconds = Math.round((new Date(entry.timestamp) - new Date(holdStart)) / 1000);
      if (seconds > 0) holdSeconds = seconds;
      holdStart = null;
    }
    return { entry, index, holdSeconds };
  });
}

// "As said · Polski"; the language is left out while it is still being detected.
function langTag(label, code) {
  return code && code !== "auto" ? `${label} · ${callLanguageName(code)}` : label;
}

