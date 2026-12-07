import { useEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { isLive } from "../utils/callState.js";
import { browserCallState, onBrowserCallChange, setBrowserCallMuted } from "../utils/browserCall.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// A trial run of a call. Typed: the user writes what the other side says. Voice: the call rings this tab.
export function TrialBar({ call, onTrialLine }) {
  if (!call?.testMode || !isLive(call)) return null;
  return call.testMode === "voice" ? <VoiceTrial /> : <TypedTrial onTrialLine={onTrialLine} />;
}

function TypedTrial({ onTrialLine }) {
  const { t } = useI18n();
  const [text, setText] = useState("");
  const lastPing = useRef(0);

  // While someone is typing, the assistant should wait like it would for a person still talking.
  function change(value) {
    setText(value);
    const now = Date.now();
    if (value.trim() && now - lastPing.current > 2500) {
      lastPing.current = now;
      onTrialLine(value, true);
    }
  }

  function send(event) {
    event?.preventDefault();
    const value = text.trim();
    if (!value) return;
    setText("");
    lastPing.current = 0;
    onTrialLine(value, false);
  }

  return (
    <form className="trial-bar" onSubmit={send}>
      <div className="trial-bar-label">
        <Icon>science</Icon>
        <span>{t("trial.textHint")}</span>
      </div>
      <div className="trial-bar-row">
        <input
          value={text}
          onChange={event => change(event.target.value)}
          placeholder={t("trial.linePlaceholder")}
          aria-label={t("trial.linePlaceholder")}
          enterKeyHint="send"
          autoFocus
        />
        <button type="submit" className="primary-button" disabled={!text.trim()} aria-label={t("trial.say")}>
          <Icon>send</Icon>
        </button>
      </div>
    </form>
  );
}

function VoiceTrial() {
  const { t } = useI18n();
  const [state, setState] = useState(browserCallState);
  useEffect(() => onBrowserCallChange(setState), []);

  const label = state.state === "live" ? t("trial.voiceHint")
    : state.state === "idle" ? t("trial.voiceGone")
    : t("trial.voiceConnecting");

  return (
    <div className="trial-bar">
      <div className="trial-bar-label">
        <Icon>{state.state === "live" ? "mic" : "settings_voice"}</Icon>
        <span>{label}</span>
      </div>
      {state.state === "live" ? (
        <button type="button" className="secondary-button trial-mute" onClick={() => setBrowserCallMuted(!state.muted)}>
          <Icon>{state.muted ? "mic_off" : "mic"}</Icon>
          <span>{state.muted ? t("trial.unmute") : t("trial.mute")}</span>
        </button>
      ) : null}
    </div>
  );
}
