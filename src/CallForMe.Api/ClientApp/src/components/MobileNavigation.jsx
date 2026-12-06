import { useRef } from "react";
import { Icon } from "./Dialog.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";

export function MobileNavigation({ view, isAdmin, ready, onChangeView, onNewCall, onFindCall }) {
  const { t } = useI18n();
  const items = [
    ["history", "call", t("navigation.history")],
    // Not a screen: opens the "find places and call them" window.
    ["find", "travel_explore", t("navigation.find")],
    ["wallet", "account_balance_wallet", t("navigation.wallet")],
    ["account", "account_circle", t("navigation.account")]
  ];

  // The pill behind the open tab slides between tabs; on a screen without a tab it fades out where it was.
  const index = items.findIndex(([id]) => id === view);
  const lastIndex = useRef(Math.max(index, 0));
  if (index >= 0) lastIndex.current = index;

  return (
    <>
      <nav
        className={`mobile-nav ${index >= 0 ? "has-active" : ""}`.trim()}
        style={{ "--nav-index": lastIndex.current }}
        aria-label={t("navigation.main")}
      >
        {items.map(([id, icon, label]) => (
          <button
            key={id}
            type="button"
            className={`mobile-nav-button ${view === id ? "active" : ""}`}
            onClick={() => (id === "find" ? onFindCall() : onChangeView(id))}
          >
            <Icon>{icon}</Icon>
            <span>{label}</span>
          </button>
        ))}
      </nav>
      <button
        type="button"
        className="mobile-nav-action"
        aria-label={t("sidebar.newCall")}
        onClick={onNewCall}
        disabled={!ready}
      >
        <Icon>add_call</Icon>
      </button>
    </>
  );
}
