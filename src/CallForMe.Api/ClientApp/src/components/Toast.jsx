import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";

const icons = { info: "info", success: "check_circle", error: "error" };

export function Toast({ message, type = "info" }) {
  // Keep the last text while the pill slides away, so it does not empty out mid-animation.
  const [shown, setShown] = useState({ message: "", type });
  useEffect(() => {
    if (message) setShown({ message, type });
  }, [message, type]);

  return (
    <div className={`toast toast-${shown.type} ${message ? "visible" : ""}`} role="status" aria-live="polite">
      <Icon>{icons[shown.type] || icons.info}</Icon>
      <span>{shown.message}</span>
    </div>
  );
}
