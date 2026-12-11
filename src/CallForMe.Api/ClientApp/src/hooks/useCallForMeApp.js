import { useCallback, useEffect, useRef, useState } from "react";
import { apiClient } from "../api/client.js";
import { defaultAuth } from "../data/defaults.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { useMoney } from "./useMoney.js";
import { isAdminPath, onHistoryView, showView, openedByLanding, startHistory } from "../utils/routing.js";
import { syncPush } from "../utils/device.js";
import { isInAppBrowser } from "../utils/inAppBrowser.js";
import { startFacebookRedirect, takeFacebookRedirect } from "../utils/facebookLogin.js";
import { startGoogleRedirect, takeGoogleRedirect } from "../utils/googleRedirect.js";
import { startTelegramRedirect, takeTelegramRedirect, telegramRedirectUri } from "../utils/telegramRedirect.js";
import { applyTelegramStartParam, telegramInitData } from "../utils/telegramMiniApp.js";
import { useAdminActions } from "./useAdminActions.js";
import { useAppData } from "./useAppData.js";
import { useAuthActions } from "./useAuthActions.js";
import { useBodyClasses } from "./useBodyClasses.js";
import { useCallActions } from "./useCallActions.js";
import { draftIsComplete, hasDraft, setCallAfterSignUp, wantsCallAfterSignUp } from "../utils/redial.js";
import { rememberApp } from "../utils/address.js";
import { countStep } from "../utils/steps.js";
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

// Remembers that someone has signed in on this device (the sign-in window then skips the free-call pitch).
const knownUserKey = "cfm-known-user";

// The username form starts on "Log in", so the browser offers the saved password; "Create one" is a link below.
function defaultAuthMode() {
  return "login";
}

function rememberKnownUser() {
  try {
    localStorage.setItem(knownUserKey, "1");
  } catch {
  }
}

function saveMobileView(view) {
  if (!mobileViews.has(view)) return;
  try {
    localStorage.setItem(storedViewKey, view);
  } catch {
  }
}

// What opens after the sign-in: the search for "Find places", otherwise the form for one number (a typed task wins).
function callModeAfterSignUp() {
  return !hasDraft() && wantsCallAfterSignUp() === "batch" ? "batch" : "single";
}

export function useCallForMeApp() {
  const { t, locale } = useI18n();
  const { toast, toastType, showToast } = useToast();
  const [mobileView, setMobileView] = useState(() => {
    const view = isAdminPath() ? "admin" : openedByLanding() ? "history" : storedMobileView();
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
  // False until the server has said who this is: nobody is offered a sign-up while their session is still loading.
  const [authChecked, setAuthChecked] = useState(false);
  const bootedRef = useRef(false);
  const summaryRequestsRef = useRef(new Set());

  const data = useAppData({ showToast, t });
  // Prices in the visitor's currency; set before anything below renders a sum.
  const money = useMoney(data.config, locale);
  const realtime = useRealtimeCalls({
    activeCall: data.activeCall,
    activeCallRef: data.activeCallRef,
    auth: data.auth,
    authRef: data.authRef,
    loadBalance: data.loadBalance,
    mergeCall: data.mergeCall,
    setActiveCall: data.setActiveCall,
    onBalanceChanged: balance => {
      data.setBalance(current => ({ ...current, ...balance }));
      // A top-up shows up in the payment list at the same moment.
      apiClient.tonDeposits().then(data.setTonPayments).catch(() => {});
    },
    onReconnected: async () => {
      data.setCalls(await apiClient.calls().catch(() => data.calls));
      data.loadBalance().catch(() => {});
    }
  });

  useServiceWorker();
  useBodyClasses({ activeCall: data.activeCall, mobileView });

  useEffect(() => {
    if (!isAdminPath()) {
      saveMobileView(mobileView);
    }
  }, [mobileView]);

  // No mode given: "New account" for a first-time visitor, "Log in" on a device that has signed in before.
  // reason "call": the guest pressed Call in the new call form, which comes back when the window closes.
  // reason "try": "Try it free" on the start screen; the new call form opens once the account is there.
  // reason "find": "Find places"; the search opens once the account is there.
  const openAuth = useCallback((mode = null, reason = null) => {
    setAuthDialog({ open: true, mode: mode === "login" || mode === "register" ? mode : defaultAuthMode(), reason });
    if (reason === "try") setCallAfterSignUp("single");
    if (reason === "find") setCallAfterSignUp("batch");
    if (!data.authRef.current?.authenticated) countStep("sign_in_open");
    // Without the settings the Google, Facebook and Telegram buttons have nothing to start: fetch them now.
    if (!data.config?.googleAuth?.clientId && !data.config?.facebookAuth?.appId && !data.config?.telegramAuth?.clientId) {
      data.loadConfig().catch(() => {});
    }
  }, [data]);

  // Sign-in opened from a guest's Call button: closing it goes back to the call form, with what was typed.
  // Also after signing in through any other way in while a typed call waits: the form opens only now that the
  // sign-in has finished loading the account and closed, not on top of it.
  const closeAuth = useCallback(() => {
    // "Try it free" ends here either way: with an account the form opens, without one the visitor changed their mind.
    const callNext = hasDraft() || wantsCallAfterSignUp();
    const callMode = callModeAfterSignUp();
    setCallAfterSignUp(false);
    setAuthDialog(current => {
      if (current.open && (current.reason === "call" || (data.authRef.current?.authenticated && callNext))) {
        setNewCallMode(callMode);
        setNewCallOpen(true);
      }
      return { ...current, open: false, reason: null };
    });
  }, [data.authRef]);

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

  const authActionsRef = useRef(authActions);
  authActionsRef.current = authActions;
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
    if (signedIn) {
      syncPush();
      rememberKnownUser();
      rememberApp(true);
    }
    // Signed in to place the call they had typed as a guest: back to that form, filled in. The same after
    // "Try it free" came back from Google, Facebook or Telegram with an account: the empty form opens. While the
    // sign-in dialog is still open (it is loading the account), closing it opens the form instead (closeAuth).
    if (signedIn && !authDialog.open && (hasDraft() || wantsCallAfterSignUp())) {
      setNewCallMode(callModeAfterSignUp());
      setCallAfterSignUp(false);
      setNewCallOpen(true);
    }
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

    // The settings decide what the page offers (sign-in with Google and Telegram among them). Right after a
    // release the server restarts for a few seconds: try again instead of giving up on the whole start.
    async function loadConfigPatiently() {
      for (let attempt = 0; attempt < 6; attempt += 1) {
        try {
          return await data.loadConfig();
        } catch {
          await new Promise(resolve => setTimeout(resolve, 1000 + attempt * 1500));
        }
      }
      return null;
    }

    async function boot() {
      try {
        const bootConfig = await loadConfigPatiently();
        if (!bootConfig) {
          showToast(t("boot.configFailed"), "error");
          // Keep trying quietly; everything else still loads.
          const retry = setInterval(() => data.loadConfig().then(() => clearInterval(retry)).catch(() => {}), 5000);
        }
        const nextAuth = await apiClient.currentUser().catch(() => defaultAuth);
        data.setAuth(nextAuth);
        data.authRef.current = nextAuth;
        setAuthChecked(true);
        if (!nextAuth?.authenticated) countStep("app_open");

        // Sent here from Instagram or Facebook to sign in with Google: go straight to Google's account chooser
        // (?signin=google), Facebook's or Telegram's sign-in page (?signin=facebook, ?signin=telegram), or at least
        // open the sign-in window (?signin=1).
        const signInQuery = new URLSearchParams(window.location.search);
        if (signInQuery.has("signin")) {
          const target = signInQuery.get("signin");
          signInQuery.delete("signin");
          const rest = signInQuery.toString();
          window.history.replaceState(window.history.state, "", window.location.pathname + (rest ? `?${rest}` : "") + window.location.hash);
          if (!nextAuth?.authenticated && !isInAppBrowser()) {
            const googleClientId = bootConfig?.googleAuth?.enabled ? bootConfig.googleAuth.clientId : "";
            const telegramClientId = bootConfig?.telegramAuth?.enabled && bootConfig.telegramAuth.redirect ? bootConfig.telegramAuth.clientId : "";
            if (target === "google" && googleClientId) {
              startGoogleRedirect(googleClientId);
              return;
            }
            const facebookAppId = bootConfig?.facebookAuth?.enabled ? bootConfig.facebookAuth.appId : "";
            if (target === "facebook" && facebookAppId) {
              startFacebookRedirect(facebookAppId);
              return;
            }
            if (target === "telegram" && telegramClientId) {
              await startTelegramRedirect(telegramClientId);
              return;
            }
            openAuth();
          } else if (!nextAuth?.authenticated) {
            // Still inside the app's own browser (reloaded, or Android had no other browser): the sign-in window at least.
            openAuth();
          }
        }

        await data.loadBalance(nextAuth).catch(() => {});
        await data.loadTonDepositInfo().catch(() => {});
        await data.loadCalls();
        if (isAdminPath()) {
          await openSettings({ fromRoute: true });
        }

        // Opened as a Telegram Mini App: sign in with the Telegram account at once (the same account as Telegram
        // Login). An invite in the launch link goes into the cookie first, so a new account is linked to it.
        const miniAppData = telegramInitData();
        if (miniAppData && !nextAuth.authenticated) {
          applyTelegramStartParam();
          await authActionsRef.current.submitTelegramMiniApp(miniAppData)
            .catch(error => showToast(error.message || t("auth.telegramFailed"), "error"));
        }

        // Back from Facebook's login page (the way in when its popup could not open): finish signing in.
        const facebook = takeFacebookRedirect();
        if (facebook.token) {
          await authActionsRef.current.submitFacebookAuth({ accessToken: facebook.token })
            .catch(error => showToast(error.message || t("auth.facebookFailed"), "error"));
        } else if (facebook.error) {
          showToast(t("auth.facebookFailed"), "error");
        }

        // Back from Google's own page (the way in from Instagram and Facebook): finish signing in.
        const google = takeGoogleRedirect();
        if (google.token) {
          await authActionsRef.current.submitGoogleAuth({ accessToken: google.token })
            .catch(error => showToast(error.message || t("auth.googleFailed"), "error"));
        } else if (google.error) {
          showToast(t("auth.googleFailed"), "error");
        }

        // Back from Telegram's sign-in page (the way in on phones): the server trades the code for the id_token.
        const telegram = takeTelegramRedirect();
        if (telegram.code) {
          await authActionsRef.current.submitTelegramAuth({ code: telegram.code, code_verifier: telegram.verifier, redirect_uri: telegramRedirectUri() })
            .catch(error => showToast(error.message || t("auth.telegramFailed"), "error"));
        } else if (telegram.error) {
          showToast(t("auth.telegramFailed"), "error");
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
          // From the landing page with the number and the task written: only signing in is left. Closing that
          // window shows the filled form.
          if (!data.authRef.current?.authenticated && draftIsComplete()) openAuth(null, "call");
          else linkActionsRef.current.openNewCall();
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
    money,
    admin: {
      actions: adminActions,
      tonPayments: data.adminTonPayments,
      users: data.adminUsers,
      promoCodes: data.promoCodes
    },
    auth: data.auth,
    authChecked,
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
    submitFacebookAuth: authActions.submitFacebookAuth,
    logout: authActions.logout,
    activeCall: data.activeCall
  };
}
