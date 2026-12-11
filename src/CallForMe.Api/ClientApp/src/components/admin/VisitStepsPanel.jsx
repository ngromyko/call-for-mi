import { useCallback, useEffect, useState } from "react";
import { api } from "../../api/client.js";
import { AdminCard } from "./AdminCard.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";

const SOURCE_NAMES = { meta: "Meta", google: "Google", tiktok: "TikTok", telegram: "Telegram" };

// How many times new visitors reached each step, over a few days, and which ads the landing's visitors came from.
export function VisitStepsPanel({ active }) {
  const { t } = useI18n();
  const [days, setDays] = useState(7);
  const [report, setReport] = useState(null);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      setReport(await api(`/api/admin/steps?days=${days}`));
      setError("");
    } catch (exception) {
      setError(exception.message);
    }
  }, [days]);

  useEffect(() => {
    if (active) load();
  }, [active, load]);

  const sum = (key, value) => (report?.totals || []).filter(item => item[key] === value).reduce((total, item) => total + item.count, 0);
  const sources = {};
  for (const item of report?.totals || []) {
    if (item.step === "landing_open") sources[item.source] = (sources[item.source] || 0) + item.count;
  }

  return (
    <AdminCard icon="monitoring" title={t("admin.stepsTitle")} status={error} tone={error ? "warn" : ""} help={t("admin.stepsHelp")}>
      <label className="visit-steps-days">
        <span>{t("admin.stepsDays")}</span>
        <select value={days} onChange={event => setDays(Number(event.target.value))}>
          {[1, 7, 30].map(value => <option key={value} value={value}>{value}</option>)}
        </select>
      </label>
      <dl className="visit-steps">
        {(report?.steps || []).map(step => (
          <div key={step}><dt>{t(`admin.steps_${step}`)}</dt><dd>{sum("step", step)}</dd></div>
        ))}
      </dl>
      {Object.keys(sources).length ? (
        <p className="admin-card-note">
          {t("admin.stepsSources")} {Object.entries(sources).sort((a, b) => b[1] - a[1])
            .map(([name, count]) => `${SOURCE_NAMES[name] || t(name ? "admin.stepsOther" : "admin.stepsDirect")} ${count}`).join(", ")}
        </p>
      ) : null}
    </AdminCard>
  );
}
