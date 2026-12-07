import { useEffect, useRef } from "react";
import { useI18n } from "../i18n/I18nContext.jsx";
import { registerBrand, useToastHost } from "../hooks/toastHost.js";
import { useToastState } from "./Toast.jsx";

// The logo row. A notification slides in here in place of the name, next to the logo.
export function Brand({ className = "" }) {
  const { t } = useI18n();
  const ref = useRef(null);
  const host = useToastHost();
  const { message, shown, icon } = useToastState();
  const mine = host !== null && host === ref.current;
  const notifying = mine && Boolean(message);

  useEffect(() => registerBrand(ref.current), []);

  return (
    <div ref={ref} className={`brand ${notifying ? "notifying" : ""} ${className}`.trim()}>
      <img className="brand-mark" src="/brand-mark.webp?v=1" alt="" width="54" height="54" />
      <div className="brand-text">
        <div className="brand-label" aria-hidden={notifying || undefined}>
          <strong>CallForMe</strong>
          <span>{t("app.assistant")}</span>
        </div>
        {mine ? (
          <div className={`brand-note toast-${shown.type}`} role="status" aria-live="polite">
            <i className="material-symbols-rounded">{icon}</i>
            <div>{shown.message}</div>
          </div>
        ) : null}
      </div>
    </div>
  );
}
