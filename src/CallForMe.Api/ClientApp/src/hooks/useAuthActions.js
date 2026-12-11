import { trackSignUp as reportSignUp } from "../utils/adsTracking.js";
import { countStep } from "../utils/steps.js";
import { useCallback } from "react";
import { apiClient } from "../api/client.js";
import { disablePush } from "../utils/device.js";
import { defaultAuth } from "../data/defaults.js";
import { formatBalance } from "../utils/format.js";
import { freeMinutes } from "../utils/callMetrics.js";

function trackSignUp(userId) {
  reportSignUp(userId);
  countStep("signed_up");
}

export function useAuthActions({
  authDialogMode,
  authRef,
  clearCallState,
  loadBalance,
  loadCalls,
  loadConfig,
  loadTonDepositInfo,
  resetRealtime,
  setAuth,
  setAuthSubmitting,
  setMobileView,
  showToast,
  t
}) {
  const submitAuth = useCallback(async payload => {
    setAuthSubmitting(true);
    try {
      const nextAuth = authDialogMode === "register"
        ? await apiClient.register(payload)
        : await apiClient.login(payload);
      setAuth(nextAuth);
      authRef.current = nextAuth;
      await loadBalance(nextAuth);
      await loadConfig().catch(() => {});
      await loadTonDepositInfo().catch(() => {});
      await loadCalls();
      if (authDialogMode === "register") trackSignUp(nextAuth?.user?.id);
      showToast(authDialogMode === "register" ? t("auth.registerDone") : t("auth.loginDone"));
    } finally {
      setAuthSubmitting(false);
    }
  }, [authDialogMode, loadBalance, loadCalls, loadConfig, loadTonDepositInfo, setAuth, setAuthSubmitting, showToast, t]);

  // Telegram, Google and Facebook all end in the same session; only the request and the toast differ.
  const signInWith = useCallback(async (request, doneMessage) => {
    setAuthSubmitting(true);
    try {
      const nextAuth = await request();
      setAuth(nextAuth);
      authRef.current = nextAuth;
      await loadBalance(nextAuth);
      await loadConfig().catch(() => {});
      await loadTonDepositInfo().catch(() => {});
      await loadCalls();
      if (nextAuth?.newAccount) trackSignUp(nextAuth?.user?.id);
      // A new Google, Facebook or Telegram account gets a free first call (or, with that offer off, credits).
      showToast(nextAuth?.freeCallSeconds > 0
        ? t("free.welcome", { minutes: freeMinutes(nextAuth.freeCallSeconds) })
        : nextAuth?.welcomeCredits > 0
          ? t("auth.welcomeBonus", { credits: formatBalance(nextAuth.welcomeCredits) })
          : doneMessage);
    } finally {
      setAuthSubmitting(false);
    }
  }, [authRef, loadBalance, loadCalls, loadConfig, loadTonDepositInfo, setAuth, setAuthSubmitting, showToast, t]);

  const submitTelegramAuth = useCallback(
    payload => signInWith(() => apiClient.telegramLogin(payload), t("auth.telegramDone")),
    [signInWith, t]);

  // Opened as a Telegram Mini App: Telegram already vouches for the person, so no dialog at all.
  const submitTelegramMiniApp = useCallback(
    initData => signInWith(() => apiClient.telegramMiniAppLogin(initData), t("auth.telegramDone")),
    [signInWith, t]);

  const submitGoogleAuth = useCallback(
    // The site language goes along, so mail to this account (the welcome letter) is in it.
    payload => signInWith(() => apiClient.googleLogin({ ...payload, language: document.documentElement.lang }), t("auth.googleDone")),
    [signInWith, t]);

  const submitFacebookAuth = useCallback(
    payload => signInWith(() => apiClient.facebookLogin({ ...payload, language: document.documentElement.lang }), t("auth.facebookDone")),
    [signInWith, t]);

  const logout = useCallback(async () => {
    try {
      // This device stops getting the notifications of the account that leaves.
      await disablePush().catch(() => {});
      await apiClient.logout();
      setAuth(defaultAuth);
      authRef.current = defaultAuth;
      clearCallState();
      resetRealtime();
      // Stay where the person was (the account tab): it has the logo row too, where the notice slides in.
      await loadConfig().catch(() => {});
      await loadBalance(defaultAuth).catch(() => {});
      showToast(t("auth.logoutDone"));
    } catch {
      showToast(t("auth.logoutFailed"), "error");
    }
  }, [clearCallState, loadBalance, loadConfig, resetRealtime, setAuth, setMobileView, showToast, t]);

  return { logout, submitAuth, submitTelegramAuth, submitTelegramMiniApp, submitGoogleAuth, submitFacebookAuth };
}
