import { useEffect, useRef } from "react";
import { Icon } from "./Dialog.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";
import { registerBrand, useToastHost } from "../hooks/toastHost.js";
import { useToastState } from "./Toast.jsx";

// The logo row. A notification slides in here in place of the name, next to the logo.
// onHome: a click on the row goes back to the start screen (desktop sidebar).
export function Brand({ className = "", onHome }) {
  const { t } = useI18n();
  const ref = useRef(null);
  const slot = useToastSlot(ref);
  const homeProps = onHome
    ? {
        role: "link",
        tabIndex: 0,
        title: t("navigation.history"),
        onClick: onHome,
        onKeyDown: event => {
          if (event.key === "Enter" || event.key === " ") {
            event.preventDefault();
            onHome();
          }
        }
      }
    : {};

  return (
    <div ref={ref} className={`brand ${onHome ? "brand-home" : ""} ${slot.notifying ? "notifying" : ""} ${className}`.trim()} {...homeProps}>
      <img className="brand-mark" src="/brand-mark.webp?v=1" alt="" width="54" height="54" />
      <div className="brand-text">
        <div className="brand-label" aria-hidden={slot.notifying || undefined}>
          <strong>CallForMe</strong>
          <span>{t("app.assistant")}</span>
        </div>
        {slot.note}
      </div>
    </div>
  );
}

// Any row can show the notification the same way: the note slides in from the right over the row's text.
// fallback: used only when no logo row is on screen.
export function useToastSlot(ref, { fallback = false } = {}) {
  const host = useToastHost();
  const { message, shown, icon } = useToastState();
  const mine = host !== null && host === ref.current;
  useEffect(() => registerBrand(ref.current, { fallback }), [fallback]);
  return {
    notifying: mine && Boolean(message),
    note: mine ? (
      <div className={`brand-note toast-${shown.type}`} role="status" aria-live="polite">
        <Icon>{icon}</Icon>
        <div>{shown.message}</div>
      </div>
    ) : null
  };
}
