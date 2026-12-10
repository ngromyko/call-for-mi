import { useRef } from "react";
import { Icon } from "./Dialog.jsx";
import { useToastSlot } from "./Brand.jsx";
import { agentPhase, callDurationSeconds, callErrorText, callStatusMeta, contactName, isFailedCall, isLive } from "../utils/callState.js";
import { callPrice, freeMinutes } from "../utils/callMetrics.js";
import { formatBalance, formatDuration, formatPhone, callLine } from "../utils/format.js";
import { callLanguageName } from "../data/languages.js";
import { useI18n } from "../i18n/I18nContext.jsx";

function callCostCredits(call, config, duration) {
  // A trial run is free.
  if (call?.testMode) return 0;
  if (!call) return null;
  const pricePerMinute = callPrice(config, call.phoneNumber);
  if (!Number.isFinite(pricePerMinute) || pricePerMinute <= 0) return null;

  // Billed per second, rounded up to the cent (CallPricing.ChargeForSeconds on the server).
  // The free first call costs nothing for its free seconds.
  const seconds = Math.max(0, (Number(duration) || 0) - (Number(call.freeSeconds) || 0));
  return Math.ceil(seconds * pricePerMinute / 60 * 100) / 100;
}

export function CallHeader({ call, config, elapsedSeconds, onBack }) {
  const { t } = useI18n();
  // On a phone the call screen has no logo row: notifications slide in here, over the name, as they do there.
  const slotRef = useRef(null);
  const slot = useToastSlot(slotRef, { fallback: true });
  const live = isLive(call);
  const status = callStatusMeta(call, t);
  const duration = live ? elapsedSeconds : callDurationSeconds(call);
  const timer = live ? formatDuration(duration) || "00:00" : (duration && duration > 0 ? formatDuration(duration) : "");
  const cost = callCostCredits(call, config, duration);
  // elapsedSeconds ticks every second, so the hold timer below stays current.
  const holdSince = live && agentPhase(call) === "OnHold" && call?.agent?.phaseSince
    ? Math.max(0, Math.floor((Date.now() - new Date(call.agent.phaseSince).getTime()) / 1000))
    : null;
  const statusText = holdSince !== null ? `${status.text} · ${formatDuration(holdSince) || "0:00"}` : status.text;
  const goal = isFailedCall(call)
    ? callErrorText(call.error, t)
    : call?.prompt || (config.readyForRealCalls ? t("call.selectNumberGoal") : (config.setupReason || t("setup.finishBeforeCall")));

  return (
    <header className="call-header">
      {/* Phones only: the call opens over the history list, this goes back to it. */}
      <button type="button" className="call-back" onClick={onBack} aria-label={t("sidebar.history")}>
        <Icon>arrow_back</Icon>
      </button>
      <div className="contact-avatar">
        <span className="avatar-orbit orbit-one" />
        <span className="avatar-orbit orbit-two" />
        <Icon id="contactAvatarIcon">{call ? "phone_in_talk" : "add_box"}</Icon>
      </div>
      <div ref={slotRef} className={`contact-main toast-slot ${slot.notifying ? "notifying" : ""}`}>
        <h1>{call ? contactName(call, t) : t("call.ready")}</h1>
        <span>
          {call?.phoneNumber || call?.testMode
            ? [
              callLine(call, t),
              callLanguageName(call.language, t("languages.autoShort")),
              live ? call.agent?.remoteName : null
            ].filter(Boolean).join(" · ")
            : t("call.tapNewCall")}
        </span>
        {slot.note}
      </div>
      <div className="header-divider" />
      <div className="call-goal">
        <span className="eyebrow">{t("call.goal")}</span>
        <p title={goal}>{goal}</p>
      </div>
      <div className="header-divider" />
      <div className="call-state">
        {/* During a live call the status line below the header says what is happening. */}
        {/* Once the result card gives its verdict, the header does not repeat it. */}
        {live || call?.summary?.result ? null : <span className="live-label"><i /><span>{call ? statusText : t("call.waiting")}</span></span>}
        <strong className="call-timer"><Icon>schedule</Icon>{timer}</strong>
        {cost ? <small className="call-cost"><Icon>toll</Icon>{t("call.costCredits", { amount: formatBalance(cost) })}</small> : null}
        {/* The free first call, while it has cost nothing: said where the cost would be. */}
        {!cost && call?.freeSeconds > 0 && (live || call.answeredAt) ? (
          <small className="call-cost free"><Icon>redeem</Icon>{t("free.callTag", { minutes: freeMinutes(call.freeSeconds) })}</small>
        ) : null}
      </div>
    </header>
  );
}
