import { useCallback, useEffect, useRef, useState } from "react";

// One short message at a time. type: "info" (default), "success" or "error".
export function useToast() {
  const [toast, setToast] = useState("");
  const [toastType, setToastType] = useState("info");
  const timerRef = useRef(null);

  const showToast = useCallback((message, type = "info") => {
    setToast(message);
    setToastType(type);
    clearTimeout(timerRef.current);
    timerRef.current = setTimeout(() => setToast(""), type === "error" ? 6000 : 3600);
  }, []);

  useEffect(() => () => clearTimeout(timerRef.current), []);

  return { toast, toastType, showToast };
}
