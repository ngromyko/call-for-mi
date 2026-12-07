import { Fragment, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { callDurationSeconds, callStatusMeta, contactName, isDemoCall, isLive } from "../utils/callState.js";
import { formatCallTime, formatDuration, formatPhone, getDisplayLocale, callLine } from "../utils/format.js";
import { useI18n } from "../i18n/I18nContext.jsx";

const verdictIcons = { achieved: "check_circle", partial: "adjust", failed: "cancel" };

// A finished call is listed by what came of it; until there is a result, by its status.
function rowState(call, status, live, t) {
  const verdict = !live && call.summary && verdictIcons[call.summary.result] ? call.summary.result : null;
  if (verdict) {
    return { tone: verdict, icon: verdictIcons[verdict], label: t(`summary.${verdict}`), text: call.summary.outcome || call.prompt };
  }
  return {
    tone: live ? "live" : status.className,
    icon: live ? "phone_in_talk" : status.className === "failed" ? "phone_missed" : "call",
    label: status.text,
    text: call.prompt
  };
}

const pageSize = 8;

// "Today", "Yesterday", then the date: the heading a row sits under.
function dayLabel(value, t) {
  const date = new Date(value);
  const today = new Date();
  const yesterday = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 1);
  if (date.toDateString() === today.toDateString()) return t("sidebar.historyToday");
  if (date.toDateString() === yesterday.toDateString()) return t("sidebar.historyYesterday");
  return new Intl.DateTimeFormat(getDisplayLocale(), {
    day: "numeric",
    month: "long",
    ...(date.getFullYear() === today.getFullYear() ? {} : { year: "numeric" })
  }).format(date);
}

export function HistoryPanel({ calls, activeCall, realCallsCount, onRefresh, onSelect, onHide }) {
  const { t } = useI18n();
  const [openMenuId, setOpenMenuId] = useState(null);
  const [limit, setLimit] = useState(pageSize);
  let lastLabel = null;

  return (
    <>
      <div className="history-heading">
        <span>{t("sidebar.history")}</span>
        <button className="icon-button" type="button" onClick={onRefresh} aria-label={t("sidebar.refreshHistory")}>
          <Icon>refresh</Icon>
        </button>
      </div>
      <nav className="call-history" aria-label={t("sidebar.history")}>
        {calls.slice(0, limit).map(call => {
          const live = isLive(call);
          const active = call.id === activeCall?.id;
          const status = callStatusMeta(call, t);
          const duration = formatDuration(callDurationSeconds(call));
          const row = rowState(call, status, live, t);
          const label = realCallsCount ? dayLabel(call.createdAt, t) : t("sidebar.historyDemo");
          const heading = label === lastLabel ? null : label;
          lastLabel = label;

          return (
            <Fragment key={call.id}>
            {heading ? <div className="history-group-label">{heading}</div> : null}
            <article className={`history-item ${active ? "active" : ""}`} data-call-id={call.id}>
              <button className="history-main" type="button" onClick={() => onSelect(call.id)}>
                <span className={`history-icon tone-${row.tone} material-symbols-rounded`}>{row.icon}</span>
                <span className="history-details">
                  <strong>{contactName(call, t)}</strong>
                  {/* The result as a small coloured chip on its own line, next to the number: it never wraps. */}
                  <span className="history-sub">
                    <span className={`history-status tone-${row.tone} ${status.className}`}>{row.label}</span>
                    <span className="history-phone">{callLine(call, t)}</span>
                  </span>
                  <span className="history-outcome">{row.text}</span>
                </span>
                <span className="history-meta">
                  <span className="history-time">{formatCallTime(call.createdAt)}</span>
                  {duration ? <span className="history-duration">{duration}</span> : null}
                </span>
              </button>

              {!isDemoCall(call) ? (
                <>
                  <button
                    className="history-menu-button material-symbols-rounded"
                    type="button"
                    aria-label={t("call.menu")}
                    aria-expanded={openMenuId === call.id}
                    onClick={event => {
                      event.stopPropagation();
                      setOpenMenuId(openMenuId === call.id ? null : call.id);
                    }}
                  >
                    more_vert
                  </button>
                  <div className="history-menu" hidden={openMenuId !== call.id}>
                    <button
                      type="button"
                      onClick={() => {
                        setOpenMenuId(null);
                        onHide(call.id);
                      }}
                    >
                      <Icon>visibility_off</Icon>
                      {t("call.hide")}
                    </button>
                  </div>
                </>
              ) : null}
            </article>
            </Fragment>
          );
        })}
        {calls.length > limit ? (
          <button type="button" className="history-more" onClick={() => setLimit(limit + pageSize)}>
            {t("sidebar.historyMore")}
          </button>
        ) : null}
      </nav>
    </>
  );
}
