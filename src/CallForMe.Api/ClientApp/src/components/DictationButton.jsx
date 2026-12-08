import { useEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { MAX_SECONDS, startRecording, transcribe } from "../utils/dictation.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const BARS = 32;

// A microphone in the corner of a text field (the same one as in Find and call): tap, speak, tap again, and the
// words are added to the field. While it records, live sound waves run along the bottom of the field.
export function DictationButton({ onText, disabled }) {
  const { t } = useI18n();
  const [state, setState] = useState("idle"); // idle | recording | working
  const [error, setError] = useState("");
  const [levels, setLevels] = useState(() => new Array(BARS).fill(0));
  const recorder = useRef(null);
  const frame = useRef(0);
  const began = useRef(0);

  const supported = typeof navigator !== "undefined" && !!navigator.mediaDevices?.getUserMedia;

  useEffect(() => () => {
    cancelAnimationFrame(frame.current);
    recorder.current?.cancel();
  }, []);

  const finish = async () => {
    cancelAnimationFrame(frame.current);
    const current = recorder.current;
    recorder.current = null;
    if (!current) return;
    setState("working");
    try {
      const text = await transcribe(await current.stop());
      if (text) onText(text);
      else setError(t("dictation.nothing"));
    } catch {
      setError(t("dictation.failed"));
    } finally {
      setState("idle");
      setLevels(new Array(BARS).fill(0));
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
    setState("recording");
    began.current = Date.now();
    let last = 0;
    const tick = now => {
      if (!recorder.current) return;
      if (Date.now() - began.current >= MAX_SECONDS * 1000) {
        finish();
        return;
      }
      // A new bar about 16 times a second; the newest is on the right.
      if (now - last > 60) {
        last = now;
        const level = Math.min(1, Math.sqrt(recorder.current.level() * 12));
        setLevels(current => [...current.slice(1), level]);
      }
      frame.current = requestAnimationFrame(tick);
    };
    frame.current = requestAnimationFrame(tick);
  };

  if (!supported) return null;

  const label = state === "recording" ? t("dictation.stop") : t("dictation.start");
  return (
    <>
      {state !== "idle" ? (
        <div className={`voice-wave ${state}`} aria-hidden="true">
          {levels.map((level, index) => (
            <i key={index} style={{ transform: `scaleY(${Math.max(0.08, level)})` }} />
          ))}
        </div>
      ) : null}
      <button
        type="button"
        className={`voice-button ${state === "recording" ? "listening" : ""}`}
        onClick={state === "recording" ? finish : start}
        disabled={disabled || state === "working"}
        aria-pressed={state === "recording"}
        aria-label={label}
        title={label}
      >
        {state === "working" ? <span className="voice-spinner" /> : <Icon>{state === "recording" ? "stop" : "mic"}</Icon>}
      </button>
      {error && state === "idle" ? <small className="voice-error" role="status">{error}</small> : null}
    </>
  );
}
