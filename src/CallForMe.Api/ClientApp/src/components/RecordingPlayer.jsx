import { useEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { formatDuration } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// Listening back to a voice trial: one quiet row in the result card (play, a thin bar to scrub, the time).
// It stays hidden until the server says the file is there (Safari on iPhone loads no audio ahead of a tap, so the
// page asks the server instead), and a call without sound shows nothing.
export function RecordingPlayer({ src, title }) {
  const { t } = useI18n();
  const audio = useRef(null);
  const [ready, setReady] = useState(false);
  const [playing, setPlaying] = useState(false);
  const [time, setTime] = useState(0);
  const [length, setLength] = useState(0);

  useEffect(() => {
    let current = true;
    setReady(false);
    setPlaying(false);
    setTime(0);
    setLength(0);
    fetch(src, { method: "HEAD", credentials: "same-origin" })
      .then(response => {
        if (!current || !response.ok) return;
        setLength(Number(response.headers.get("X-Audio-Seconds")) || 0);
        setReady(true);
      })
      .catch(() => {});
    return () => { current = false; };
  }, [src]);

  const toggle = () => {
    const element = audio.current;
    if (!element) return;
    if (element.paused) element.play().catch(() => setPlaying(false));
    else element.pause();
  };

  const seek = event => {
    const element = audio.current;
    if (!element || !length) return;
    const box = event.currentTarget.getBoundingClientRect();
    element.currentTime = Math.max(0, Math.min(1, (event.clientX - box.left) / box.width)) * length;
  };

  const share = length ? Math.min(100, (time / length) * 100) : 0;
  return (
    <div className="recording-player" hidden={!ready}>
      <audio
        ref={audio}
        preload="none"
        src={ready ? src : undefined}
        onLoadedMetadata={event => {
          if (Number.isFinite(event.currentTarget.duration)) setLength(event.currentTarget.duration);
        }}
        onPlay={() => setPlaying(true)}
        onPause={() => setPlaying(false)}
        onEnded={() => setPlaying(false)}
        onTimeUpdate={event => setTime(event.currentTarget.currentTime)}
      />
      <button type="button" className="recording-toggle" onClick={toggle} aria-label={playing ? t("recording.pause") : t("recording.play")}>
        <Icon>{playing ? "pause" : "play_arrow"}</Icon>
      </button>
      <div className="recording-body">
        <span className="recording-label">{title || t("recording.title")}</span>
        <div className="recording-track" onClick={seek} role="presentation">
          <i style={{ width: `${share}%` }} />
        </div>
      </div>
      <time className="recording-time">{formatDuration(Math.round(playing || time ? time : length)) || "0:00"}</time>
    </div>
  );
}
