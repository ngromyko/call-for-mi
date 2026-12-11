import { useCallback } from "react";
import { apiClient, errorText } from "../api/client.js";
import { demoCall } from "../data/demoCall.js";
import { callPrice, ownFreeCall } from "../utils/callMetrics.js";
import { formatBalance } from "../utils/format.js";
import { isDemoCall, isLive } from "../utils/callState.js";
import { hangUpBrowserCall, prepareBrowserCall } from "../utils/browserCall.js";

export function useCallActions({
  activeCallRef,
  auth,
  balance,
  config,
  isAdmin,
  loadBalance,
  mergeCall,
  openAuth,
  setActiveCall,
  setCalls,
  setMobileView,
  setNewCallMode,
  setNewCallOpen,
  setNewCallSubmitting,
  showToast,
  summaryRequestsRef,
  subscribeActiveCall,
  t
}) {
  const openCallDialog = useCallback(mode => {
    if (!auth.authenticated) {
      // A guest may write the call first; signing in comes with the "Call" button, and the draft is kept.
      if (mode === "single") {
        setNewCallMode(mode);
        setNewCallOpen(true);
      } else {
        // "Find places" needs an account; the search opens once it is there.
        openAuth(null, "find");
      }
      return;
    }

    const price = callPrice(config);
    // One number opens anyway: a trial run is free, and the dialog itself sends a real call to the top-up.
    // The free first call needs nothing on the balance.
    if (mode !== "single" && Number(balance?.balance || 0) < price && !ownFreeCall(balance)) {
      // Take the person straight to the top-up instead of only telling them where it is.
      setMobileView("wallet");
      showToast(t("call.oneMinuteCostProfile", { price: formatBalance(price) }));
      return;
    }

    if (!config.readyForRealCalls) {
      showToast(isAdmin ? (config.setupReason || t("setup.finishBeforeCall")) : t("setup.adminOnly"));
      return;
    }

    setNewCallMode(mode);
    setNewCallOpen(true);
  }, [auth.authenticated, balance, config, isAdmin, openAuth, setMobileView, setNewCallMode, setNewCallOpen, showToast, t]);

  // Two ways in: one number the user types, or "find the places and call them all".
  const openNewCall = useCallback(() => openCallDialog("single"), [openCallDialog]);
  const openFindCall = useCallback(() => openCallDialog("batch"), [openCallDialog]);

  const submitNewCall = useCallback(async payload => {
    setNewCallSubmitting(true);
    try {
      let call;
      try {
        call = await apiClient.createCall(payload);
      } catch (error) {
        // The dialog shows error.message: out of balance, that is said in the visitor's language.
        error.message = errorText(error, t) || error.message;
        throw error;
      }
      mergeCall(call);
      setActiveCall(call);
      setMobileView("call");
      await subscribeActiveCall(call.id);
      await loadBalance().catch(() => {});
      showToast(t("call.realStarted"));
    } finally {
      setNewCallSubmitting(false);
    }
  }, [loadBalance, mergeCall, setActiveCall, setMobileView, setNewCallSubmitting, showToast, subscribeActiveCall, t]);

  // A free trial run: typed (the user writes the other side's lines) or a call into this browser.
  const submitTrial = useCallback(async (payload, mode) => {
    setNewCallSubmitting(true);
    try {
      if (mode === "voice") {
        // The tab must be listening before Twilio rings it.
        await prepareBrowserCall();
      }

      let call;
      try {
        call = await apiClient.createTrialCall({ ...payload, mode });
      } catch (error) {
        hangUpBrowserCall();
        throw error;
      }

      mergeCall(call);
      setActiveCall(call);
      setMobileView("call");
      await subscribeActiveCall(call.id);
      showToast(t("trial.started"));
    } finally {
      setNewCallSubmitting(false);
    }
  }, [mergeCall, setActiveCall, setMobileView, setNewCallSubmitting, showToast, subscribeActiveCall, t]);

  // The other side's line in a typed trial; typing = true only says someone is still writing.
  const sendTrialLine = useCallback(async (text, typing = false) => {
    const current = activeCallRef.current;
    if (!current?.id || current.testMode !== "text") return;
    try {
      await apiClient.trialLine(current.id, { text, typing });
    } catch (error) {
      if (!typing) showToast(error.message || t("trial.ended"), "error");
    }
  }, [activeCallRef, showToast, t]);

  // A round of calls to the places the user kept from a search: every call starts at once and runs on autopilot.
  const submitBatch = useCallback(async payloads => {
    let started = 0;
    let error = "";
    for (const payload of payloads) {
      try {
        mergeCall(await apiClient.createCall(payload));
        started += 1;
      } catch (failure) {
        error = errorText(failure, t);
        // Out of credits: the rest would fail the same way.
        if (failure.status === 402) break;
      }
    }

    await loadBalance().catch(() => {});
    if (started > 0) {
      setMobileView("history");
      showToast(started < payloads.length
        ? t("batch.startedSome", { started, total: payloads.length })
        : t("batch.started", { count: started }));
    }
    return { started, error };
  }, [loadBalance, mergeCall, setMobileView, showToast, t]);

  const selectCall = useCallback(async id => {
    if (isDemoCall(id)) {
      setActiveCall(demoCall);
      setMobileView("call");
      return;
    }

    try {
      const call = await apiClient.call(id);
      mergeCall(call);
      setActiveCall(call);
      setMobileView("call");
      await subscribeActiveCall(call.id);
    } catch {
      showToast(t("call.openFailed"), "error");
    }
  }, [mergeCall, setActiveCall, setMobileView, showToast, subscribeActiveCall, t]);

  const hideCall = useCallback(async id => {
    try {
      await apiClient.hideCall(id);
      setCalls(current => current.filter(call => call.id !== id));
      setActiveCall(current => current?.id === id ? demoCall : current);
      showToast(t("call.hidden"));
    } catch (error) {
      showToast(error.message || t("call.hideFailed"), "error");
    }
  }, [setActiveCall, setCalls, showToast, t]);

  const sendMessage = useCallback(async (text, spokenText = null) => {
    const current = activeCallRef.current;
    if (!current?.id || isDemoCall(current)) {
      showToast(t("conversation.demoToast"));
      return;
    }

    try {
      const call = await apiClient.sendMessage(current.id, { text, spokenText });
      mergeCall(call);
      setActiveCall(call);
    } catch (error) {
      showToast(error.message || t("conversation.sendFailed"), "error");
    }
  }, [activeCallRef, mergeCall, setActiveCall, showToast, t]);

  const toggleAutoPilot = useCallback(async enabled => {
    const current = activeCallRef.current;
    if (!current?.id || isDemoCall(current)) {
      showToast(t("call.startFirst"));
      return;
    }

    try {
      const call = await apiClient.setAutoPilot(current.id, enabled);
      mergeCall(call);
      setActiveCall(call);
      showToast(enabled ? t("conversation.autopilotOn") : t("conversation.autopilotOff"));
    } catch {
      showToast(t("conversation.autopilotFailed"), "error");
    }
  }, [activeCallRef, mergeCall, setActiveCall, showToast, t]);

  const endCall = useCallback(async () => {
    const current = activeCallRef.current;
    if (!current?.id || isDemoCall(current)) {
      showToast(t("call.noCall"));
      return;
    }

    try {
      const call = await apiClient.endCall(current.id);
      if (current.testMode === "voice") hangUpBrowserCall();
      mergeCall(call);
      setActiveCall(call);
      showToast(t("call.ended"));
    } catch (error) {
      try {
        const call = await apiClient.call(current.id);
        mergeCall(call);
        setActiveCall(call);
        if (!isLive(call)) {
          showToast(t("call.alreadyEnded"));
          return;
        }
      } catch {
      }
      showToast(error.message || t("call.endFailed"), "error");
    }
  }, [activeCallRef, mergeCall, setActiveCall, showToast, t]);

  const ensureSummary = useCallback(async call => {
    if (!call?.id || isDemoCall(call) || isLive(call) || call.summary || !(call.transcript || []).length || summaryRequestsRef.current.has(call.id)) {
      return;
    }

    summaryRequestsRef.current.add(call.id);
    try {
      const nextCall = await apiClient.summarizeCall(call.id);
      mergeCall(nextCall);
      setActiveCall(nextCall);
    } catch (error) {
      showToast(error.message || t("conversation.summarizeFailed"), "error");
    } finally {
      summaryRequestsRef.current.delete(call.id);
    }
  }, [mergeCall, setActiveCall, showToast, summaryRequestsRef, t]);

  return {
    endCall,
    ensureSummary,
    hideCall,
    openFindCall,
    openNewCall,
    selectCall,
    sendMessage,
    submitNewCall,
    submitTrial,
    sendTrialLine,
    submitBatch,
    toggleAutoPilot
  };
}
