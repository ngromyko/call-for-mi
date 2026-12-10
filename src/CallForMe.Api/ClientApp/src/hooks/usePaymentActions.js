import { trackPurchase } from "../utils/adsTracking.js";
import { useCallback } from "react";
import { apiClient, errorText } from "../api/client.js";
import { wait } from "../utils/callMetrics.js";
import { formatBalance, getClientId } from "../utils/format.js";

export function usePaymentActions({
  authRef,
  balance,
  setBalance,
  setTonPayments,
  showToast,
  t
}) {
  const redeemPromo = useCallback(async (code, afterSuccess) => {
    const trimmed = code.trim();
    if (!trimmed) {
      showToast(t("promo.enter"));
      return;
    }

    try {
      const clientId = getClientId(authRef.current);
      const nextBalance = await apiClient.redeemPromoCode({ clientId, code: trimmed });
      setBalance(nextBalance);
      afterSuccess?.();
      showToast(t("promo.applied"));
    } catch (error) {
      showToast(errorText(error, t) || t("promo.failed"), "error");
    }
  }, [authRef, setBalance, showToast, t]);

  const refreshTonDeposits = useCallback(async () => {
    try {
      const result = await apiClient.refreshTonDeposits();
      setBalance(result.balance || balance);
      setTonPayments(result.deposits || []);
      showToast(t("topup.checked"));
    } catch (error) {
      showToast(error.message || t("topup.checkFailed"), "error");
    }
  }, [balance, setBalance, setTonPayments, showToast, t]);

  // Back from the card payment page. The server asks Stripe whether the page was really paid;
  // the address we returned to is not proof. A few tries cover a payment that is still settling.
  const finishCardPayment = useCallback(async reference => {
    if (!reference) return;
    try {
      for (let attempt = 0; attempt < 4; attempt += 1) {
        const result = await apiClient.stripeCheck(reference);
        if (result.balance) setBalance(result.balance);
        if (String(result.status || "").toLowerCase() === "confirmed") {
          trackPurchase({ value: result.amount, currency: result.currency, transactionId: reference });
          showToast(t("topup.cardPaid", { credits: formatBalance(result.credits) }), "success");
          return;
        }
        await wait(2500);
      }
      showToast(t("topup.cardPending"));
    } catch (error) {
      showToast(error.message || t("topup.checkFailed"), "error");
    }
  }, [setBalance, showToast, t]);

  const copyPaymentAddress = useCallback(async address => {
    if (!address) return;
    await navigator.clipboard?.writeText(address);
    showToast(t("topup.copied"), "success");
  }, [showToast, t]);

  const copyPaymentComment = useCallback(async comment => {
    if (!comment) return;
    await navigator.clipboard?.writeText(comment);
    showToast(t("topup.commentCopied"), "success");
  }, [showToast, t]);

  return { copyPaymentAddress, copyPaymentComment, finishCardPayment, redeemPromo, refreshTonDeposits };
}
