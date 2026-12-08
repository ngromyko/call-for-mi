import { useEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { MAX_SECONDS, startRecording, transcribe } from "../utils/dictation.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// A microphone inside a text field: tap, speak, tap again; the words are added to the field.
export function DictationButton({ onText, disabled }) {
  const { t } = useI18n();
  const [state, setState] = useState("idle"); // idle | recording | working
  const [seconds, setSeconds] = useState(0);
  const [error, setError] = useState("");
  const recorder = useRef(null);
  const timer = useRef(null);

  const supported = typeof navigator !== "undefined" && !!navigator.mediaDevices?.getUserMedia;

  useEffect(() => () => {
    clearInterval(timer.current);
    recorder.current?.cancel();
  }, []);

  const finish = async () => {
    clearInterval(timer.current);
    const current = recorder.current;
    recorder.current = null;
    if (!current) return;
    setState("working");
    try {
      const wav = await current.stop();
      const text = await transcribe(wav);
      if (text) onText(text);
      else setError(t("dictation.nothing"));
    } catch {
      setError(t("dictation.failed"));
    } finally {
      setState("idle");
    }
  };

  const start = async () => {
    setError("");
    try {
      recorder.current = await startRecording();
    } catch {
      setError(t("dictation.micDenied"));
      return;
    }
    setSeconds(0);
    setState("recording");
    const began = Date.now();
    timer.current = setInterval(() => {
      const elapsed = Math.floor((Date.now() - began) / 1000);
      setSeconds(elapsed);
      if (elapsed >= MAX_SECONDS) finish();
    }, 250);
  };

  if (!supported) return null;

  const label = state === "recording" ? t("dictation.stop") : t("dictation.start");
  return (
    <>
      <button
        type="button"
        className={`dictation-button ${state}`}
        onClick={state === "recording" ? finish : start}
        disabled={disabled || state === "working"}
        aria-label={label}
        title={label}
      >
        {state === "working" ? <span className="dictation-spinner" /> : <Icon>{state === "recording" ? "stop" : "mic"}</Icon>}
        {state === "recording" ? <span className="dictation-time">{`0:${String(seconds).padStart(2, "0")}`}</span> : null}
      </button>
      {state === "recording" ? <small className="dictation-hint">{t("dictation.listening")}</small> : null}
      {state === "working" ? <small className="dictation-hint">{t("dictation.working")}</small> : null}
      {error && state === "idle" ? <small className="dictation-hint dictation-error">{error}</small> : null}
    </>
  );
}
