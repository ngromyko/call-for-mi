import { useCallback, useMemo, useState } from "react";

// Payments the server has seen but not credited yet. The server credits them by itself and the page learns of it
// from the "BalanceChanged" signal; "refresh" is the manual check.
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

  return { processing, checking, refresh };
}
