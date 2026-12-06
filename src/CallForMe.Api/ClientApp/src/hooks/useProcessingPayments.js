import { useCallback, useEffect, useMemo, useState } from "react";

// Payments the server has seen but not credited yet; while there are any, ask again every 20 seconds.
export function useProcessingPayments(authenticated, tonPayments, onRefreshTon) {
  const [checking, setChecking] = useState(false);
  const processing = useMemo(
    () => (tonPayments || []).filter(item => String(item.status || "").toLowerCase() === "processing"),
    [tonPayments]);

  const refresh = useCallback(async () => {
    setChecking(true);
    try {
      await onRefreshTon?.();
    } finally {
      setChecking(false);
    }
  }, [onRefreshTon]);

  useEffect(() => {
    if (!authenticated || !processing.length) return undefined;
    const timer = window.setInterval(refresh, 20000);
    return () => window.clearInterval(timer);
  }, [authenticated, processing.length, refresh]);

  return { processing, checking, refresh };
}
