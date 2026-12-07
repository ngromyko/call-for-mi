import { useCallback, useEffect, useRef, useState } from "react";
import { pickToastHost } from "./toastHost.js";

// One short message at a time. type: "info" (default), "success" or "error".
export function useToast() {
  const [toast, setToast] = useState("");
  const [toastType, setToastType] = useState("info");
  const timerRef = useRef(null);

  const showToast = useCallback((message, type = "info") => {
    clearTimeout(timerRef.current);
    // A moment's wait: the action that shows a notification often closes a window too (signing in),
    // and the window is still open until React has drawn that. Then the notification slides out next to
    // the logo instead of dropping over the page.
    timerRef.current = setTimeout(() => {
      pickToastHost();
      setToast(message);
      setToastType(type);
      timerRef.current = setTimeout(() => setToast(""), type === "error" ? 6000 : 3600);
    }, 60);
  }, []);

  useEffect(() => () => clearTimeout(timerRef.current), []);

  return { toast, toastType, showToast };
}
