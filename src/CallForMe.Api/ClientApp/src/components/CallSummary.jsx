import { Icon } from "./Dialog.jsx";
import { callDurationSeconds, callStatusMeta, isDemoCall, isLive, statusName } from "../utils/callState.js";
import { formatDuration } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const verdicts = {
  achieved: { icon: "check_circle", key: "summary.achieved" },
  partial: { icon: "adjust", key: "summary.partial" },
  failed: { icon: "cancel", key: "summary.failed" }
};

// The result of a finished call: did it work, what was learned, what to do next.
export function CallSummary({ call, transcriptOpen, onToggleTranscript, onRedial }) {
  const { t } = useI18n();
  if (!call || isLive(call)) return null;

  const transcript = call.transcript || [];
  const normalizedStatus = statusName(call.status);
  const redial = onRedial && !isDemoCall(call) ? (
    <button type="button" className="result-action primary" onClick={() => onRedial(call)}>
      <Icon>call</Icon>
      {t("summary.redial")}
    </button>
  ) : null;

  if (!transcript.length && normalizedStatus !== "Completed") {
    const status = callStatusMeta(call, t);
    return (
      <section className="result-card verdict-failed">
        <div className="result-verdict">
          <Icon>{status.icon}</Icon>
          <span>{status.text}</span>
        </div>
        <p className="result-point">
          {normalizedStatus === "NoAnswer" ? t("conversation.emptyNoAnswer") : call.error || t("conversation.emptyNoConversation")}
        </p>
        {redial ? <div className="result-actions">{redial}</div> : null}
      </section>
    );
  }

  if (!transcript.length) return null;

  const summary = call.summary;
  if (!summary) {
    return (
      <section className="result-card loading">
        <div className="result-verdict">
          <Icon>auto_awesome</Icon>
          <span>{t("conversation.summaryLoadingTitle")}</span>
        </div>
        <p className="result-point">{t("conversation.summaryLoadingText")}</p>
      </section>
    );
  }

  const verdict = verdicts[summary.result];
  const duration = callDurationSeconds(call);
  return (
    <section className={`result-card verdict-${verdict ? summary.result : "neutral"}`}>
      <div className="result-verdict">
        <Icon>{verdict ? verdict.icon : "summarize"}</Icon>
        <span>{verdict ? t(verdict.key) : t("conversation.summaryTitle")}</span>
        {duration > 0 ? <time>{formatDuration(duration)}</time> : null}
      </div>
      <h2>{summary.outcome || t("conversation.summaryFallbackOutcome")}</h2>
      {summary.keyPoint ? <p className="result-point">{summary.keyPoint}</p> : null}
      {summary.nextStep ? (
        <div className="result-next">
          <Icon>arrow_forward</Icon>
          <div>
            <span>{t("summary.nextStep")}</span>
            <strong>{summary.nextStep}</strong>
          </div>
        </div>
      ) : null}
      <div className="result-actions">
        {redial}
        {onToggleTranscript ? (
          <button type="button" className="result-action" onClick={onToggleTranscript} aria-expanded={transcriptOpen}>
            <Icon>{transcriptOpen ? "expand_less" : "forum"}</Icon>
            {transcriptOpen ? t("summary.hideTranscript") : t("summary.showTranscript")}
          </button>
        ) : null}
      </div>
    </section>
  );
}
