import { useLayoutEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { agentPhase, isLive, liveHint, pendingQuestion, pendingSecret } from "../utils/callState.js";
import { apiClient } from "../api/client.js";
import { callLanguageName } from "../data/languages.js";
import { useI18n } from "../i18n/I18nContext.jsx";

export function ReplyArea({ call, onSendMessage, onToggleAutoPilot, onEndCall, draft, onDraftChange }) {
  const { t } = useI18n();
  const [sending, setSending] = useState(false);
  const fieldRef = useRef(null);
  const live = isLive(call);
  const transcript = call?.transcript || [];
  const latest = transcript.length ? transcript[transcript.length - 1] : null;
  const suggestions = Array.isArray(call?.suggestions) ? call.suggestions : [];
  const placeholder = call
    ? (live
      ? t("conversation.messagePlaceholderLive", { language: callLanguageName(call.userLanguage, t("languages.autoShort")) })
      : t("conversation.messagePlaceholderDone"))
    : t("conversation.messagePlaceholderIdle");

  async function submit(text, spokenText = null) {
    const value = text.trim();
    if (!value || sending) return;
    setSending(true);
    try {
      await onSendMessage(value, spokenText);
      onDraftChange("");
    } finally {
      setSending(false);
    }
  }

  const question = live ? pendingQuestion(call) : "";
  const answerOptions = question && Array.isArray(call?.agent?.questionOptions) ? call.agent.questionOptions : [];

  // The field grows with what is typed (up to a few lines) instead of scrolling inside a one-line box.
  useLayoutEffect(() => {
    const field = fieldRef.current;
    if (!field) return;
    field.style.height = "auto";
    field.style.height = `${Math.min(field.scrollHeight + 2, 160)}px`;
  }, [draft, question, live]);

  if (!live) return null;

  const phase = agentPhase(call);

  return (
    <div className="reply-area">
      {pendingSecret(call) ? <SecretCodeForm call={call} label={pendingSecret(call)} /> : null}

      {answerOptions.length > 0 ? (
        // Likely answers to the assistant's question: one tap sends it to the assistant, like typing it.
        <div className="answer-options" aria-label={t("conversation.answerOptions")}>
          {answerOptions.map(option => (
            <button key={option} type="button" className="answer-option" disabled={sending} onClick={() => submit(option)}>
              {option}
            </button>
          ))}
        </div>
      ) : null}

      <div className="suggestions" hidden={!live || answerOptions.length > 0}>
        {suggestions.map((item, index) => {
          const suggestion = typeof item === "string" ? { text: item, spokenText: item } : item;
          const icon = ["calendar_month", "schedule", "event_available"][index] || "chat";
          return (
            <button
              className="suggestion-button"
              key={`${suggestion.text}-${index}`}
              type="button"
              onClick={() => submit(suggestion.text, suggestion.spokenText)}
            >
              <Icon>{icon}</Icon>
              <span>{suggestion.text}</span>
            </button>
          );
        })}
      </div>

      <form
        className="composer"
        hidden={!live}
        onSubmit={event => {
          event.preventDefault();
          submit(draft);
        }}
      >
        <div className="composer-field">
          <textarea
            ref={fieldRef}
            rows="1"
            placeholder={question ? t("conversation.questionPlaceholder") : placeholder}
            aria-label={t("conversation.messageAria")}
            value={draft}
            disabled={!call || !live || sending}
            onChange={event => onDraftChange(event.target.value)}
            onKeyDown={event => {
              // Enter sends; Shift+Enter makes a new line. Ignore Enter while an input method is composing.
              if (event.key === "Enter" && !event.shiftKey && !event.nativeEvent.isComposing) {
                event.preventDefault();
                submit(draft);
              }
            }}
          />
          <button type="submit" className="send-button" aria-label={t("conversation.send")} disabled={!draft.trim() || sending}>
            <Icon>send</Icon>
          </button>
        </div>
        <label className="autopilot-control">
          <input
            type="checkbox"
            checked={!!call?.autoPilot}
            disabled={!call || !live}
            onChange={event => onToggleAutoPilot(event.target.checked)}
          />
          <span className="toggle-visual"><span /></span>
          <span>
            <strong>{t("conversation.autopilotTitle")}</strong>
            <small>{t("conversation.autopilotHelp")}</small>
          </span>
        </label>
        <button type="button" className="end-call-button" disabled={!call || !live} onClick={onEndCall}>
          <Icon>call_end</Icon>
          {t("conversation.end")}
        </button>
      </form>
    </div>
  );
}

// The code is typed here, sent once as keypad tones and forgotten: it never reaches the transcript or the AI.
function SecretCodeForm({ call, label }) {
  const { t } = useI18n();
  const [digits, setDigits] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const send = async event => {
    event.preventDefault();
    if (!digits.trim() || busy) return;
    setBusy(true);
    setError("");
    try {
      await apiClient.sendSecretDigits(call.id, digits.trim());
      setDigits("");
    } catch (failure) {
      setError(failure.message || t("conversation.secretFailed"));
    } finally {
      setBusy(false);
    }
  };

  return (
    <form className="agent-question secret-code" role="alert" onSubmit={send}>
      <Icon>password</Icon>
      <div>
        <strong>{t("conversation.secretTitle", { label })}</strong>
        <span>{t("conversation.secretHelp")}</span>
        <div className="secret-code-row">
          <input
            type="password"
            inputMode="numeric"
            autoComplete="off"
            pattern="[0-9*#]*"
            maxLength={32}
            placeholder="••••••"
            aria-label={label}
            value={digits}
            onChange={event => setDigits(event.target.value.replace(/[^0-9*#]/g, ""))}
          />
          <button type="submit" className="primary-button" disabled={!digits || busy}>
            <Icon>dialpad</Icon>
            {t("conversation.secretSend")}
          </button>
        </div>
        {error ? <small className="secret-code-error">{error}</small> : null}
      </div>
    </form>
  );
}
