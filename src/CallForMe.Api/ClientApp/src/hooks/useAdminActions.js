import { useCallback } from "react";
import { apiClient } from "../api/client.js";
import { validateTwilioPayload } from "../utils/adminValidation.js";
import { wait } from "../utils/callMetrics.js";

export function useAdminActions({
  authRef,
  config,
  loadAdminData,
  loadConfig,
  setAdminUsers,
  setPromoCodes,
  showToast,
  t
}) {
  const saveOpenAi = useCallback(async (payload, afterSuccess) => {
    if (!payload.apiKey?.trim()) {
      showToast(t("admin.openAiKeyRequired"), "error");
      return;
    }

    try {
      await apiClient.saveOpenAi({ provider: payload.provider, apiKey: payload.apiKey.trim(), model: payload.model?.trim() });
      afterSuccess?.();
      await loadConfig();
      showToast(t("admin.openAiSaved"), "success");
    } catch (error) {
      showToast(error.status === 401
        ? (authRef.current?.authenticated ? t("setup.adminOnlySettings") : t("setup.loginAsAdmin"))
        : (error.message || t("admin.openAiSaveFailed")));
    }
  }, [authRef, loadConfig, showToast, t]);

  const saveTwilio = useCallback(async (payload, afterSuccess) => {
    const validation = validateTwilioPayload(payload, config, t);
    if (validation) {
      showToast(validation);
      return;
    }

    try {
      await apiClient.saveTwilio({
        accountSid: payload.accountSid,
        authToken: payload.authToken,
        fromNumber: payload.fromNumber.trim(),
        publicBaseUrl: payload.publicBaseUrl.trim()
      });
      afterSuccess?.();
      await loadConfig();
      showToast(t("admin.twilioSaved"), "success");
    } catch (error) {
      showToast(error.status === 401
        ? (authRef.current?.authenticated ? t("setup.adminOnlySettings") : t("setup.loginAsAdmin"))
        : (error.message || t("admin.twilioSaveFailed")));
    }
  }, [authRef, config, loadConfig, showToast, t]);

  const checkTwilio = useCallback(async () => {
    try {
      await apiClient.checkTwilio();
      await wait(700);
      await loadConfig();
      showToast(t("admin.twilioValid"), "success");
    } catch (error) {
      await wait(700);
      await loadConfig().catch(() => {});
      showToast(error.status === 401
        ? (authRef.current?.authenticated ? t("setup.adminOnlySettings") : t("setup.loginAsAdmin"))
        : (error.message || t("admin.twilioInvalid")));
    }
  }, [authRef, loadConfig, showToast, t]);

  const saveTon = useCallback(async payload => {
    try {
      await apiClient.saveTon(payload);
      await loadConfig();
      await loadAdminData();
      showToast(t("admin.tonSaved"), "success");
    } catch (error) {
      showToast(error.message || t("admin.tonSaveFailed"), "error");
    }
  }, [loadAdminData, loadConfig, showToast, t]);

  const saveUsdt = useCallback(async payload => {
    try {
      await apiClient.saveUsdt(payload);
      await loadConfig();
      showToast(t("admin.usdtSaved"), "success");
    } catch (error) {
      showToast(error.message || t("admin.usdtSaveFailed"), "error");
    }
  }, [loadConfig, showToast, t]);

  const saveVoice = useCallback(async payload => {
    try {
      await apiClient.saveVoice(payload);
      await loadConfig();
      showToast(t("admin.voiceSaved"), "success");
    } catch (error) {
      const fieldError = Object.values(error.errors || {})[0]?.[0];
      showToast(fieldError || error.message || t("admin.voiceSaveFailed"), "error");
    }
  }, [loadConfig, showToast, t]);

  const saveCallEngine = useCallback(async payload => {
    try {
      await apiClient.saveCallEngine(payload);
      await loadConfig();
      showToast(t("admin.callEngineSaved"), "success");
      return true;
    } catch (error) {
      const fieldError = Object.values(error.errors || {})[0]?.[0];
      showToast(fieldError || error.message || t("admin.callEngineSaveFailed"), "error");
      return false;
    }
  }, [loadConfig, showToast, t]);

  const saveTelegramBot = useCallback(async payload => {
    try {
      await apiClient.saveTelegramBot(payload);
      await loadConfig();
      showToast(t("admin.telegramBotSaved"), "success");
      return true;
    } catch (error) {
      const fieldError = Object.values(error.errors || {})[0]?.[0];
      showToast(fieldError || error.message || t("admin.googleSaveFailed"), "error");
      return false;
    }
  }, [loadConfig, showToast, t]);

  const saveGoogle = useCallback(async payload => {
    try {
      await apiClient.saveGoogle(payload);
      await loadConfig();
      showToast(t("admin.googleSaved"), "success");
    } catch (error) {
      const fieldError = Object.values(error.errors || {})[0]?.[0];
      showToast(fieldError || error.message || t("admin.googleSaveFailed"), "error");
    }
  }, [loadConfig, showToast, t]);

  const saveMetaConversions = useCallback(async payload => {
    try {
      await apiClient.saveMetaConversions(payload);
      await loadConfig();
      showToast(t("admin.metaSaved"), "success");
      return true;
    } catch (error) {
      const fieldError = Object.values(error.errors || {})[0]?.[0];
      showToast(fieldError || error.message || t("admin.metaSaveFailed"), "error");
      return false;
    }
  }, [loadConfig, showToast, t]);

  const saveFacebook = useCallback(async payload => {
    try {
      await apiClient.saveFacebook(payload);
      await loadConfig();
      showToast(t("admin.facebookSaved"), "success");
      return true;
    } catch (error) {
      const fieldError = Object.values(error.errors || {})[0]?.[0];
      showToast(fieldError || error.message || t("admin.facebookSaveFailed"), "error");
      return false;
    }
  }, [loadConfig, showToast, t]);

  const saveStripe = useCallback(async (payload, afterSuccess) => {
    try {
      await apiClient.saveStripe(payload);
      afterSuccess?.();
      await loadConfig();
      showToast(t("admin.stripeSaved"), "success");
    } catch (error) {
      // The server says which field is wrong; show that instead of a generic "validation error".
      const fieldError = Object.values(error.errors || {})[0]?.[0];
      showToast(fieldError || error.message || t("admin.stripeSaveFailed"), "error");
    }
  }, [loadConfig, showToast, t]);

  const createPromo = useCallback(async (payload, afterSuccess) => {
    try {
      await apiClient.createPromoCode(payload);
      afterSuccess?.();
      setPromoCodes(await apiClient.promoCodes());
      showToast(t("admin.promoSaved"), "success");
    } catch (error) {
      showToast(error.message || t("admin.promoSaveFailed"), "error");
    }
  }, [setPromoCodes, showToast, t]);

  const togglePromo = useCallback(async (id, active) => {
    try {
      await apiClient.togglePromoCode(id, active);
      setPromoCodes(await apiClient.promoCodes());
      showToast(t("admin.promoUpdated"));
    } catch (error) {
      showToast(error.message || t("admin.promoUpdateFailed"), "error");
    }
  }, [setPromoCodes, showToast, t]);

  const refreshAdminUsers = useCallback(async () => {
    try {
      setAdminUsers(await apiClient.adminUsers());
      showToast(t("admin.usersLoaded"));
    } catch (error) {
      showToast(error.message || t("admin.usersFailed"), "error");
    }
  }, [setAdminUsers, showToast, t]);

  const refreshConfig = useCallback(async () => {
    try {
      await loadConfig();
      showToast(t("admin.configRefreshed"));
    } catch {
      showToast(t("admin.configRefreshFailed"), "error");
    }
  }, [loadConfig, showToast, t]);

  return {
    checkTwilio,
    createPromo,
    refreshAdminUsers,
    refreshConfig,
    saveOpenAi,
    saveStripe,
    saveTon,
    saveTwilio,
    saveUsdt,
    saveVoice,
    saveGoogle,
    saveFacebook,
    saveMetaConversions,
    saveTelegramBot,
    saveCallEngine,
    togglePromo
  };
}
