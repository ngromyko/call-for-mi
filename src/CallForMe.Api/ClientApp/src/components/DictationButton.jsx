import { useEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { MAX_SECONDS, startRecording, transcribe } from "../utils/dictation.js";
import { defaultUserLanguage } from "../data/languages.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const BARS = 32;
const Recognition = typeof window !== "undefined" ? window.SpeechRecognition || window.webkitSpeechRecognition : null;

// A microphone in the corner of a text field: tap, speak, tap again. While it records, live sound waves run
// along the bottom of the field, and where the browser can recognise speech (Chrome, Safari) the words appear
// as they are said: each finished phrase goes into the field at once, the phrase still being said shows above
// the waves. Where it cannot, or it heard nothing, the recording is written down by Gemini after the stop.
export function DictationButton({ onText, disabled, language }) {
  const { t, locale } = useI18n();
  const [state, setState] = useState("idle"); // idle | recording | working
  const [error, setError] = useState("");
  const [levels, setLevels] = useState(() => new Array(BARS).fill(0));
  const [live, setLive] = useState("");
  const recorder = useRef(null);
  const recognition = useRef(null);
  const heard = useRef(false);
  const liveRef = useRef("");
  const frame = useRef(0);
  const began = useRef(0);
  const onTextRef = useRef(onText);
  onTextRef.current = onText;

  const supported = typeof navigator !== "undefined" && !!navigator.mediaDevices?.getUserMedia;

  const stopRecognition = () => {
    const current = recognition.current;
    recognition.current = null;
    if (!current) return;
    current.onend = null;
    try { current.stop(); } catch { /* already stopped */ }
  };

  useEffect(() => () => {
    cancelAnimationFrame(frame.current);
    stopRecognition();
    recorder.current?.cancel();
  }, []);

  const startRecognition = () => {
    if (!Recognition) return;
    const speech = new Recognition();
    speech.lang = language || defaultUserLanguage(locale);
    speech.continuous = true;
    speech.interimResults = true;
    speech.onresult = event => {
      let pending = "";
      for (let index = event.resultIndex; index < event.results.length; index += 1) {
        const result = event.results[index];
        const text = result[0].transcript.trim();
        if (!text) continue;
        if (result.isFinal) {
          heard.current = true;
          onTextRef.current(text);
        } else {
          pending += `${text} `;
        }
      }
      liveRef.current = pending.trim();
      setLive(liveRef.current);
    };
    // Chrome ends a session after a pause: keep listening until the button is tapped again.
    speech.onend = () => {
      if (recognition.current !== speech) return;
      try { speech.start(); } catch { recognition.current = null; }
    };
    speech.onerror = event => {
      if (event.error === "not-allowed" || event.error === "service-not-allowed" || event.error === "audio-capture") {
        recognition.current = null;
      }
    };
    recognition.current = speech;
    try { speech.start(); } catch { recognition.current = null; }
  };

  const finish = async () => {
    cancelAnimationFrame(frame.current);
    const current = recorder.current;
    recorder.current = null;
    const pending = liveRef.current;
    liveRef.current = "";
    stopRecognition();
    setLive("");
    if (!current) return;
    // The words already came in live: nothing more to wait for.
    if (heard.current || pending) {
      if (pending) onTextRef.current(pending);
      current.cancel();
      setState("idle");
      setLevels(new Array(BARS).fill(0));
      return;
    }
    setState("working");
    try {
      const text = await transcribe(await current.stop());
      if (text) onTextRef.current(text);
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
    setLive("");
    liveRef.current = "";
    heard.current = false;
    try {
      recorder.current = await startRecording();
    } catch {
      setError(t("dictation.micDenied"));
      return;
    }
    setState("recording");
    startRecognition();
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
      {state === "recording" && live ? <div className="voice-live" aria-live="polite">{live.length > 90 ? `…${live.slice(-90)}` : live}</div> : null}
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
