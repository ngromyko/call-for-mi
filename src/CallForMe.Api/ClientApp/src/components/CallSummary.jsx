import { Icon } from "./Dialog.jsx";
import { RecordingPlayer } from "./RecordingPlayer.jsx";
import { callDurationSeconds, callErrorText, callStatusMeta, isDemoCall, isLive, statusName } from "../utils/callState.js";
import { callPrice, ownFreeCall } from "../utils/callMetrics.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const verdicts = {
  achieved: { icon: "check_circle", key: "summary.achieved" },
  partial: { icon: "adjust", key: "summary.partial" },
  failed: { icon: "cancel", key: "summary.failed" }
};

// Which card a finished call shows: its status (nothing was said), the summary on its way, or the result.
export function resultKind(call) {
  if (!call || isLive(call)) return null;
  if (!(call.transcript || []).length) return statusName(call.status) !== "Completed" ? "status" : null;
  return call.summary ? "result" : "loading";
}

// The result of a finished call: did it work, what was learned, what to do next.
// openedWith is the card the call already had when it was opened: that one comes in with the screen
// instead of rising in on its own.
// With balance left for less than a minute of this number, topping up comes first: calling again would stop there anyway.
export function CallSummary({ call, config, balance, onRedial, onTopUp, openedWith = null }) {
  const { t } = useI18n();
  if (!call || isLive(call)) return null;
  const settled = openedWith && openedWith === resultKind(call) ? " settled" : "";

  const transcript = call.transcript || [];
  const normalizedStatus = statusName(call.status);
  const needsTopUp = !!onTopUp && !isDemoCall(call) && !call.testMode && Number.isFinite(balance?.balance) &&
    balance.balance < callPrice(config, call.phoneNumber) && !ownFreeCall(balance);
  const redial = onRedial && !isDemoCall(call) ? (
    <>
      {needsTopUp ? (
        <button type="button" className="result-action primary" onClick={onTopUp}>
          <Icon>account_balance_wallet</Icon>
          {t("trial.topUp")}
        </button>
      ) : null}
      <button type="button" className={`result-action ${needsTopUp ? "" : "primary"}`} onClick={() => onRedial(call)}>
        <Icon>call</Icon>
        {t("summary.redial")}
      </button>
    </>
  ) : null;

  if (!transcript.length && normalizedStatus !== "Completed") {
    const status = callStatusMeta(call, t);
    return (
      <section className={`result-card verdict-failed${settled}`}>
        <div className="result-verdict">
          <Icon>{status.icon}</Icon>
          <span>{status.text}</span>
        </div>
        <p className="result-point">
          {normalizedStatus === "NoAnswer" ? t("conversation.emptyNoAnswer") : callErrorText(call.error, t) || t("conversation.emptyNoConversation")}
        </p>
        {redial ? <div className="result-actions">{redial}</div> : null}
      </section>
    );
  }

  if (!transcript.length) return null;

  const summary = call.summary;
  if (!summary) {
    return (
      <section key="loading" className={`result-card loading${settled}`}>
        <div className="result-verdict">
          <Icon>auto_awesome</Icon>
          <span>{t("conversation.summaryLoadingTitle")}</span>
        </div>
        <p className="result-point">{t("conversation.summaryLoadingText")}</p>
      </section>
    );
  }

  const verdict = verdicts[summary.result];
  return (
    <section key="result" className={`result-card verdict-${verdict ? summary.result : "neutral"}${settled}`}>
      <div className="result-verdict">
        <Icon>{verdict ? verdict.icon : "summarize"}</Icon>
        <span>{verdict ? t(verdict.key) : t("conversation.summaryTitle")}</span>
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
      {call?.testMode === "voice" ? <RecordingPlayer src={`/api/calls/${call.id}/recording`} /> : null}
      {isDemoCall(call) && call.demoAudio ? <RecordingPlayer src={call.demoAudio} title={t("recording.demoTitle")} /> : null}
      {redial ? <div className="result-actions">{redial}</div> : null}
    </section>
  );
}
