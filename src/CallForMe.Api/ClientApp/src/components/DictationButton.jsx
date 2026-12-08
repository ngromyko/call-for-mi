import { useEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { MAX_SECONDS, startRecording, transcribe } from "../utils/dictation.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const BARS = 32;
// A bar this high counts as voice; this much quiet after a phrase sends it off to be written down.
const VOICE = 0.35;
const PAUSE_MS = 650;
const MIN_PHRASE_MS = 1200;
const MAX_PHRASE_MS = 8000;

// A microphone in the corner of a text field: tap, speak, tap again. While it records, live sound waves run
// along the bottom of the field, and every phrase is written down as soon as you pause (Gemini, on the server),
// so the words appear in the field while you keep talking, in every browser, Safari on iPhone included.
export function DictationButton({ onText, disabled }) {
  const { t } = useI18n();
  const [state, setState] = useState("idle"); // idle | recording | working
  const [writing, setWriting] = useState(0);
  const [error, setError] = useState("");
  const [levels, setLevels] = useState(() => new Array(BARS).fill(0));
  const recorder = useRef(null);
  const frame = useRef(0);
  const button = useRef(null);
  const queue = useRef(Promise.resolve());
  const said = useRef(false);
  const onTextRef = useRef(onText);
  onTextRef.current = onText;

  const supported = typeof navigator !== "undefined" && !!navigator.mediaDevices?.getUserMedia;

  useEffect(() => () => {
    cancelAnimationFrame(frame.current);
    recorder.current?.cancel();
  }, []);

  // Phrases are written down side by side but land in the field in the order they were said.
  const send = wav => {
    setWriting(count => count + 1);
    const text = transcribe(wav).catch(() => null);
    queue.current = queue.current.then(async () => {
      const words = await text;
      setWriting(count => count - 1);
      if (words === null) {
        setError(t("dictation.failed"));
        return;
      }
      if (!words) return;
      said.current = true;
      onTextRef.current(words);
      // Keep the newest words in view above the waves.
      requestAnimationFrame(() => {
        const field = button.current?.closest(".voice-field")?.querySelector("textarea");
        if (field) field.scrollTop = field.scrollHeight;
      });
    });
  };

  const finish = async () => {
    cancelAnimationFrame(frame.current);
    const current = recorder.current;
    recorder.current = null;
    if (!current) return;
    setState("working");
    if (phrase.current.voiced) send(current.segment());
    current.cancel();
    await queue.current;
    if (!said.current) setError(t("dictation.nothing"));
    setState("idle");
    setLevels(new Array(BARS).fill(0));
  };

  // The phrase being said: when it began, whether it had any voice, when the voice was last heard.
  const phrase = useRef({ began: 0, voiced: false, lastVoice: 0 });

  const start = async () => {
    setError("");
    said.current = false;
    try {
      recorder.current = await startRecording();
    } catch {
      setError(t("dictation.micDenied"));
      return;
    }
    setState("recording");
    const began = Date.now();
    phrase.current = { began, voiced: false, lastVoice: began };
    let last = 0;
    const tick = now => {
      const current = recorder.current;
      if (!current) return;
      const clock = Date.now();
      if (clock - began >= MAX_SECONDS * 1000) {
        finish();
        return;
      }
      // A new bar about 16 times a second; the newest is on the right.
      if (now - last > 60) {
        last = now;
        const level = Math.min(1, Math.sqrt(current.level() * 12));
        setLevels(bars => [...bars.slice(1), level]);
        const p = phrase.current;
        if (level >= VOICE) {
          p.voiced = true;
          p.lastVoice = clock;
        }
        const length = clock - p.began;
        const paused = p.voiced && clock - p.lastVoice >= PAUSE_MS && length >= MIN_PHRASE_MS;
        if (paused || length >= MAX_PHRASE_MS) {
          const wav = current.segment();
          if (p.voiced) send(wav);
          phrase.current = { began: clock, voiced: false, lastVoice: clock };
        }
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
        <div className={`voice-wave ${state} ${writing > 0 ? "writing" : ""}`} aria-hidden="true">
          {levels.map((level, index) => (
            <i key={index} style={{ transform: `scaleY(${Math.max(0.08, level)})` }} />
          ))}
        </div>
      ) : null}
      <button
        ref={button}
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
