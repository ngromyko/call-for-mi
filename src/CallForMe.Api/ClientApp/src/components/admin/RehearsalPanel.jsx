import { useCallback, useEffect, useState } from "react";
import { api } from "../../api/client.js";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

const whoIcon = { agent: "support_agent", callee: "person", heard: "hearing", event: "info", note: "sticky_note_2" };

// Bot-to-bot test calls: our Gemini agent against a Gemini playing the other side (menu, hold, cutting in).
// No phone call is placed; only Gemini tokens are spent.
export function RehearsalPanel({ active }) {
  const { t } = useI18n();
  const [data, setData] = useState({ scenarios: [], reports: [] });
  const [error, setError] = useState("");
  const [starting, setStarting] = useState(false);

  const load = useCallback(async () => {
    try {
      setData(await api("/api/admin/rehearsals"));
      setError("");
    } catch (exception) {
      setError(exception.message);
    }
  }, []);

  const running = data.reports.some(report => report.status === "running");
  useEffect(() => {
    if (!active) return undefined;
    load();
    if (!running) return undefined;
    const timer = setInterval(load, 2000);
    return () => clearInterval(timer);
  }, [active, running, load]);

  const start = async scenario => {
    setStarting(true);
    try {
      await api(`/api/admin/rehearsals?scenario=${encodeURIComponent(scenario)}`, { method: "POST" });
      await load();
    } catch (exception) {
      setError(exception.message);
    } finally {
      setStarting(false);
    }
  };

  return (
    <div className="rehearsals">
      <section className="admin-card">
        <header className="admin-card-head">
          <span className="admin-card-icon" aria-hidden="true"><Icon>science</Icon></span>
          <div>
            <h3>{t("admin.rehearsalTitle")}</h3>
            <p className="admin-card-status">{t("admin.rehearsalHelp")}</p>
          </div>
        </header>
        <div className="rehearsal-buttons">
          <button type="button" className="primary-button" disabled={starting || running} onClick={() => start("all")}>
            <Icon>play_arrow</Icon>
            {t("admin.rehearsalRunAll")}
          </button>
          {data.scenarios.map(scenario => (
            <button key={scenario.id} type="button" className="secondary-button" disabled={starting || running} onClick={() => start(scenario.id)}>
              {scenario.title}
            </button>
          ))}
        </div>
        {error ? <p className="admin-card-status error">{error}</p> : null}
      </section>

      {data.reports.map(report => <RehearsalReport key={report.id} report={report} />)}
    </div>
  );
}

function RehearsalReport({ report }) {
  const { t } = useI18n();
  const state = report.status === "running" ? "running" : report.passed ? "ok" : "bad";
  const label = state === "running" ? t("admin.rehearsalRunning") : state === "ok" ? t("admin.rehearsalPassed") : t("admin.rehearsalFailed");

  return (
    <section className={`admin-card rehearsal-report ${state}`}>
      <header className="rehearsal-head">
        <div>
          <h3>{report.title}</h3>
          <p>{report.model} · {report.agentVoice} · {new Date(report.startedAt).toLocaleTimeString()}</p>
        </div>
        <span className={`rehearsal-badge ${state}`}>{label}</span>
      </header>

      <div className="rehearsal-metrics">
        <span>{t("admin.rehearsalFirstAudio")}: <b>{report.firstAgentAudioSeconds ?? "—"} с</b></span>
        <span>{t("admin.rehearsalAvgReply")}: <b>{report.averageReplySeconds ?? "—"} с</b></span>
        <span>{t("admin.rehearsalLength")}: <b>{report.seconds || "…"} с</b></span>
        {report.digitsHeardOnLine ? <span>{t("admin.rehearsalDigits")}: <b>{report.digitsHeardOnLine}</b></span> : null}
        {report.interruptions ? <span>{t("admin.rehearsalInterruptions")}: <b>{report.interruptions}</b></span> : null}
      </div>

      {report.checks?.length ? (
        <ul className="rehearsal-checks">
          {report.checks.map(check => (
            <li key={check.name} className={check.ok ? "ok" : "bad"}>
              <Icon>{check.ok ? "check_circle" : "cancel"}</Icon>
              <span>{check.name}{check.detail ? <small> · {check.detail}</small> : null}</span>
            </li>
          ))}
        </ul>
      ) : null}
      {report.error ? <p className="admin-card-status error">{report.error}</p> : null}
      {report.hasRecording ? <audio controls preload="none" src={`/api/admin/rehearsals/${report.id}/audio`} /> : null}

      <details className="rehearsal-timeline" open={state === "running"}>
        <summary>{t("admin.rehearsalTranscript")} ({report.timeline.length})</summary>
        <ol>
          {report.timeline.map((line, index) => (
            <li key={index} className={`who-${line.who}`}>
              <time>{line.t.toFixed(1)}</time>
              <Icon>{whoIcon[line.who] || "info"}</Icon>
              <span>{line.text}</span>
            </li>
          ))}
        </ol>
      </details>
    </section>
  );
}
