import { useEffect, useRef } from "react";
import { Icon } from "./Dialog.jsx";
import { agentPhase, callStatusMeta, isLive, liveHint, pendingQuestion, pendingSecret, statusName } from "../utils/callState.js";
import { formatDuration } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// One line that answers "what is happening on the call right now", instead of several small hints.
export function LiveStatusBar({ call, elapsedSeconds }) {
  const { t } = useI18n();
  const live = isLive(call);
  const question = live ? pendingQuestion(call) : "";
  const secret = live ? pendingSecret(call) : "";
  const needsUser = !!(question || secret);
  const wasNeeded = useRef(false);

  // A short chime when the assistant starts waiting for the user, so a call in the background is not missed.
  useEffect(() => {
    if (needsUser && !wasNeeded.current) {
      chime();
    }
    wasNeeded.current = needsUser;
  }, [needsUser]);

  if (!live) return null;

  const status = statusName(call.status);
  const phase = agentPhase(call);
  const meta = callStatusMeta(call, t);
  const transcript = call.transcript || [];
  const latest = transcript.length ? transcript[transcript.length - 1] : null;
  // elapsedSeconds ticks every second and keeps the hold timer current.
  const holdSeconds = phase === "OnHold" && call.agent?.phaseSince && elapsedSeconds >= 0
    ? Math.max(0, (Date.now() - new Date(call.agent.phaseSince).getTime()) / 1000)
    : null;

  let tone = "talk";
  let icon = "graphic_eq";
  let title = meta.text;
  let hint = liveHint(call, latest, t);
  if (needsUser) {
    tone = "ask";
    icon = secret ? "password" : "contact_support";
    title = secret ? t("liveBar.needCode") : t("liveBar.needAnswer");
    hint = secret ? t("liveBar.needCodeHint") : t("liveBar.needAnswerHint");
  } else if (status !== "InProgress") {
    tone = "dial";
    icon = status === "Ringing" ? "ring_volume" : "call";
  } else if (phase === "OnHold") {
    tone = "hold";
    icon = "hourglass_top";
    title = `${meta.text} · ${formatDuration(holdSeconds) || "0:00"}`;
  } else if (phase === "Menu") {
    tone = "menu";
    icon = "dialpad";
  } else if (phase === "Voicemail") {
    tone = "hold";
    icon = "voicemail";
  } else if (call.agent?.remoteName) {
    title = t("liveBar.talkingWith", { name: call.agent.remoteName });
  }

  const step = status !== "InProgress" ? 0 : (phase === "Talking" ? 2 : 1);
  const steps = [t("liveBar.stepDial"), t("liveBar.stepLine"), t("liveBar.stepTalk")];

  return (
    <div className={`live-bar tone-${tone}`} role="status">
      <span className="live-bar-icon"><Icon>{icon}</Icon></span>
      <div className="live-bar-text">
        <strong>{title}</strong>
        <span>{hint}</span>
      </div>
      <ol className="live-bar-steps" aria-hidden="true">
        {steps.map((label, index) => (
          <li key={label} className={index < step ? "done" : index === step ? "current" : ""}>
            <i />
            <span>{label}</span>
          </li>
        ))}
      </ol>
    </div>
  );
}

function chime() {
  try {
    const AudioContextClass = window.AudioContext || window.webkitAudioContext;
    if (!AudioContextClass) return;
    const context = new AudioContextClass();
    [660, 880].forEach((frequency, index) => {
      const oscillator = context.createOscillator();
      const gain = context.createGain();
      const start = context.currentTime + index * 0.16;
      oscillator.frequency.value = frequency;
      gain.gain.setValueAtTime(0.0001, start);
      gain.gain.exponentialRampToValueAtTime(0.12, start + 0.02);
      gain.gain.exponentialRampToValueAtTime(0.0001, start + 0.3);
      oscillator.connect(gain).connect(context.destination);
      oscillator.start(start);
      oscillator.stop(start + 0.32);
    });
    setTimeout(() => context.close(), 900);
  } catch {
    // Sound is a nicety; browsers may block it before the first tap.
  }
}
