import { useEffect, useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { formatDuration } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// Listening back to a voice trial: one quiet row in the result card (play, a thin bar to scrub, the time).
// It stays hidden until the file is there, so a trial without sound shows nothing.
export function RecordingPlayer({ callId }) {
  const { t } = useI18n();
  const audio = useRef(null);
  const [ready, setReady] = useState(false);
  const [playing, setPlaying] = useState(false);
  const [time, setTime] = useState(0);
  const [length, setLength] = useState(0);

  useEffect(() => {
    setReady(false);
    setPlaying(false);
    setTime(0);
  }, [callId]);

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
        preload="metadata"
        src={`/api/calls/${callId}/recording`}
        onLoadedMetadata={event => {
          setLength(event.currentTarget.duration || 0);
          setReady(true);
        }}
        onError={() => setReady(false)}
        onPlay={() => setPlaying(true)}
        onPause={() => setPlaying(false)}
        onEnded={() => setPlaying(false)}
        onTimeUpdate={event => setTime(event.currentTarget.currentTime)}
      />
      <button type="button" className="recording-toggle" onClick={toggle} aria-label={playing ? t("recording.pause") : t("recording.play")}>
        <Icon>{playing ? "pause" : "play_arrow"}</Icon>
      </button>
      <div className="recording-body">
        <span className="recording-label">{t("recording.title")}</span>
        <div className="recording-track" onClick={seek} role="presentation">
          <i style={{ width: `${share}%` }} />
        </div>
      </div>
      <time className="recording-time">{formatDuration(Math.round(playing || time ? time : length)) || "0:00"}</time>
    </div>
  );
}
