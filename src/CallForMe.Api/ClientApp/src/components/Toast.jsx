import { createContext, useContext, useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { useToastHost } from "../hooks/toastHost.js";

const icons = { info: "info", success: "check_circle", error: "error" };
const ToastContext = createContext({ message: "", type: "info" });

function useShown(message, type) {
  // Keep the last text while the notification slides away, so it does not empty out mid-animation.
  const [shown, setShown] = useState({ message: "", type });
  useEffect(() => {
    if (message) setShown({ message, type });
  }, [message, type]);
  return shown;
}

export function ToastProvider({ message, type = "info", children }) {
  return <ToastContext.Provider value={{ message, type }}>{children}</ToastContext.Provider>;
}

export function useToastState() {
  const { message, type } = useContext(ToastContext);
  const shown = useShown(message, type);
  return { message, shown, icon: icons[shown.type] || icons.info };
}

// The floating pill, for when no brand row is on screen to show the notification.
export function Toast({ message, type = "info" }) {
  const host = useToastHost();
  const shown = useShown(message, type);
  const visible = Boolean(message) && host === null;

  return (
    <div className={`toast toast-${shown.type} ${visible ? "visible" : ""}`} role={host === null ? "status" : undefined} aria-live={host === null ? "polite" : undefined}>
      <Icon>{icons[shown.type] || icons.info}</Icon>
      <span>{shown.message}</span>
    </div>
  );
}
