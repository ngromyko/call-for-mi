import { useCallback, useEffect, useRef, useState } from "react";
import { apiClient } from "../api/client.js";
import { defaultAuth } from "../data/defaults.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { isLive } from "../utils/callState.js";
import { isAdminPath, onHistoryView, showView, startHistory } from "../utils/routing.js";
import { syncPush } from "../utils/device.js";
import { useAdminActions } from "./useAdminActions.js";
import { useAppData } from "./useAppData.js";
import { useAuthActions } from "./useAuthActions.js";
import { useBodyClasses } from "./useBodyClasses.js";
import { useCallActions } from "./useCallActions.js";
import { usePaymentActions } from "./usePaymentActions.js";
import { useRealtimeCalls } from "./useRealtimeCalls.js";
import { useServiceWorker } from "./useServiceWorker.js";
import { useToast } from "./useToast.js";

const storedViewKey = "callforme_selected_view";
const mobileViews = new Set(["history", "call", "wallet", "account"]);

function storedMobileView() {
  try {
    const view = localStorage.getItem(storedViewKey);
    return mobileViews.has(view) ? view : "history";
  } catch {
    return "history";
  }
}

function saveMobileView(view) {
  if (!mobileViews.has(view)) return;
  try {
    localStorage.setItem(storedViewKey, view);
  } catch {
  }
}

export function useCallForMeApp() {
  const { t } = useI18n();
  const { toast, toastType, showToast } = useToast();
  const [mobileView, setMobileView] = useState(() => {
    const view = isAdminPath() ? "admin" : storedMobileView();
    startHistory(view);
    return view;
  });
  // Every move to another screen goes through here, so back returns to the screen before.
  const navigate = useCallback(view => {
    setMobileView(view);
    showView(view);
  }, []);
  const [draft, setDraft] = useState("");
  const [authDialog, setAuthDialog] = useState({ open: false, mode: "login" });
  const [newCallOpen, setNewCallOpen] = useState(false);
  const [newCallMode, setNewCallMode] = useState("single");
  const [helpOpen, setHelpOpen] = useState(false);
  const [newCallSubmitting, setNewCallSubmitting] = useState(false);
  const [authSubmitting, setAuthSubmitting] = useState(false);
  const bootedRef = useRef(false);
  const summaryRequestsRef = useRef(new Set());

  const data = useAppData({ showToast, t });
  const realtime = useRealtimeCalls({
    activeCall: data.activeCall,
    activeCallRef: data.activeCallRef,
    auth: data.auth,
    authRef: data.authRef,
    loadBalance: data.loadBalance,
    mergeCall: data.mergeCall,
    setActiveCall: data.setActiveCall
  });

  useServiceWorker();
  useBodyClasses({ activeCall: data.activeCall, mobileView });

  useEffect(() => {
    if (!isAdminPath()) {
      saveMobileView(mobileView);
    }
  }, [mobileView]);

  const openAuth = useCallback((mode = "login") => {
    setAuthDialog({ open: true, mode });
  }, []);

  const closeAuth = useCallback(() => {
    setAuthDialog(current => ({ ...current, open: false }));
  }, []);

  const openSettings = useCallback(async ({ fromRoute = false } = {}) => {
    if (fromRoute) {
      setMobileView("admin");
    }

    try {
      await data.loadConfig();
      if (data.authRef.current?.authenticated && data.authRef.current.user?.username?.toLowerCase() === "admin") {
        await data.loadAdminData();
        if (fromRoute) setMobileView("admin");
        else navigate("admin");
        return;
      }

      if (!data.authRef.current?.authenticated) {
        openAuth("login");
        showToast(t("setup.loginAsAdmin"));
        return;
      }

      showToast(t("setup.adminOnlySettings"));
    } catch {
      showToast(t("setup.openFailed"), "error");
    }
  }, [data, navigate, openAuth, showToast, t]);

  const closeAdminPanel = useCallback(() => {
    navigate("call");
  }, [navigate]);

  const authActions = useAuthActions({
    authDialogMode: authDialog.mode,
    authRef: data.authRef,
    clearCallState: data.clearCallState,
    loadBalance: data.loadBalance,
    loadCalls: data.loadCalls,
    loadConfig: data.loadConfig,
    loadTonDepositInfo: data.loadTonDepositInfo,
    resetRealtime: realtime.resetRealtime,
    setAuth: data.setAuth,
    setAuthSubmitting,
    setMobileView: navigate,
    showToast,
    t
  });

  // Calls running in the background (a round of calls, or one left for the history) get no live updates:
  // only the open call is subscribed. While any of them is live, the list is refreshed every few seconds.
  const activeCallId = data.activeCall?.id;
  const backgroundLive = data.calls.some(call => isLive(call) && call.id !== activeCallId);
  useEffect(() => {
    if (!backgroundLive) return undefined;
    const interval = setInterval(async () => {
      try {
        data.setCalls(await apiClient.calls());
      } catch {
        // The next tick tries again.
      }
    }, 5000);
    return () => clearInterval(interval);
  }, [backgroundLive, data.setCalls]);

  const callActions = useCallActions({
    activeCallRef: data.activeCallRef,
    auth: data.auth,
    balance: data.balance,
    config: data.config,
    isAdmin: data.isAdmin,
    loadBalance: data.loadBalance,
    mergeCall: data.mergeCall,
    openAuth,
    setActiveCall: data.setActiveCall,
    setCalls: data.setCalls,
    setMobileView: navigate,
    setNewCallMode,
    setNewCallOpen,
    setNewCallSubmitting,
    showToast,
    summaryRequestsRef,
    subscribeActiveCall: realtime.subscribeActiveCall,
    t
  });

  const linkActionsRef = useRef(callActions);
  linkActionsRef.current = callActions;

  // A notification tapped while the site is already open.
  useEffect(() => {
    if (!("serviceWorker" in navigator)) return undefined;
    function onMessage(event) {
      if (event.data?.type === "open-call" && event.data.callId) {
        linkActionsRef.current.selectCall(event.data.callId);
      }
    }

    navigator.serviceWorker.addEventListener("message", onMessage);
    return () => navigator.serviceWorker.removeEventListener("message", onMessage);
  }, []);

  const signedIn = !!data.auth?.authenticated;
  useEffect(() => {
    if (signedIn) syncPush();
  }, [signedIn]);

  const paymentActions = usePaymentActions({
    authRef: data.authRef,
    balance: data.balance,
    setBalance: data.setBalance,
    setTonPayments: data.setTonPayments,
    showToast,
    t
  });

  const adminActions = useAdminActions({
    authRef: data.authRef,
    config: data.config,
    loadAdminData: data.loadAdminData,
    loadConfig: data.loadConfig,
    setAdminUsers: data.setAdminUsers,
    setPromoCodes: data.setPromoCodes,
    showToast,
    t
  });

  useEffect(() => {
    if (bootedRef.current) return;
    bootedRef.current = true;

    async function boot() {
      try {
        await data.loadConfig();
        const nextAuth = await apiClient.currentUser().catch(() => defaultAuth);
        data.setAuth(nextAuth);
        data.authRef.current = nextAuth;
        await data.loadBalance(nextAuth).catch(() => {});
        await data.loadTonDepositInfo().catch(() => {});
        await data.loadCalls();
        if (isAdminPath()) {
          await openSettings({ fromRoute: true });
        }

        // Opened from a notification ("?call=…"), the app icon's "New call" shortcut or a button in an email.
        const query = new URLSearchParams(window.location.search);
        const callId = query.get("call");
        const cardPayment = query.get("payment");
        if (callId || query.has("action") || cardPayment) {
          window.history.replaceState(window.history.state, "", window.location.pathname);
        }
        // Back from the card payment page ("?payment=success&ref=…" or "?payment=cancelled").
        if (cardPayment && nextAuth.authenticated) {
          navigate("wallet");
          if (cardPayment === "success") {
            paymentActions.finishCardPayment(query.get("ref"));
          } else {
            showToast(t("topup.cardCancelled"));
          }
        }
        if (callId && nextAuth.authenticated) {
          await linkActionsRef.current.selectCall(callId);
        } else if (query.get("action") === "new-call") {
          linkActionsRef.current.openNewCall();
        } else if (query.get("action") === "find") {
          linkActionsRef.current.openFindCall();
        } else if (query.get("action") === "wallet") {
          navigate("wallet");
        } else if (query.get("action") === "connect-ai") {
          // The welcome email's "Connect to your AI agent": the account page, scrolled to that card.
          navigate("account");
          setTimeout(() => document.getElementById("connect-ai")?.scrollIntoView({ behavior: "smooth", block: "start" }), 300);
        }
      } catch {
        showToast(t("boot.configFailed"), "error");
      }
    }

    boot();
  }, [data, navigate, openSettings, paymentActions, showToast, t]);

  useEffect(() => {
    return onHistoryView(view => {
      if (view === "admin") {
        openSettings({ fromRoute: true });
      } else {
        setMobileView(view);
      }
    });
  }, [openSettings]);

  const changeMobileView = useCallback(async view => {
    if (view === "admin") {
      openSettings();
      return;
    }
    const nextView = mobileViews.has(view) ? view : "history";
    navigate(nextView);
    if (nextView === "wallet" && data.authRef.current?.authenticated) {
      await data.loadTonDepositInfo().catch(() => {
        showToast(t("topup.notConfigured"));
      });
    }
  }, [data, navigate, openSettings, showToast, t]);

  return {
    admin: {
      actions: adminActions,
      tonPayments: data.adminTonPayments,
      users: data.adminUsers,
      promoCodes: data.promoCodes
    },
    auth: data.auth,
    authDialog,
    authSubmitting,
    balance: data.balance,
    calls: data.calls,
    callActions,
    closeAdminPanel,
    closeAuth,
    config: data.config,
    draft,
    elapsedSeconds: realtime.elapsedSeconds,
    helpOpen,
    isAdmin: data.isAdmin,
    mobileView,
    newCallMode,
    newCallOpen,
    newCallSubmitting,
    openAuth,
    openSettings,
    paymentActions,
    ready: data.ready,
    setAuthDialog,
    setDraft,
    setHelpOpen,
    setNewCallOpen,
    setMobileView: changeMobileView,
    toast,
    toastType,
    tonPayments: data.tonPayments,
    visibleCalls: data.visibleCalls,
    onLoadDepositInfo: async () => {
      await data.loadTonDepositInfo();
      if (!data.config.tonPayments?.enabled && !data.config.usdtPayments?.enabled) {
        showToast(t("topup.notConfigured"));
      }
    },
    onRefreshCalls: () => data.loadCalls(data.activeCall?.id),
    submitAuth: authActions.submitAuth,
    submitTelegramAuth: authActions.submitTelegramAuth,
    submitGoogleAuth: authActions.submitGoogleAuth,
    logout: authActions.logout,
    activeCall: data.activeCall
  };
}
