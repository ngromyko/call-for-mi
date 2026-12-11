import { callLanguageName } from "../data/languages.js";

export function statusName(status) {
  const statuses = ["Created", "Queued", "Calling", "Ringing", "InProgress", "Completed", "Failed", "Busy", "NoAnswer", "Canceled"];
  return statuses[Number(status)] || status;
}

export function isLive(call) {
  return ["Created", "Queued", "Calling", "Ringing", "InProgress"].includes(statusName(call?.status));
}

export function isDemoCall(callOrId) {
  return callOrId === "demo-call" || callOrId?.id === "demo-call" || callOrId?.isDemo === true;
}

export function speakerName(entry) {
  const speaker = entry?.speaker;
  if (speaker === 0 || speaker === "0") return "Remote";
  if (speaker === 1 || speaker === "1") return "Assistant";
  if (speaker === 2 || speaker === "2") return "System";
  return speaker || "Remote";
}

export function isFailedCall(call) {
  const status = statusName(call?.status);
  return status === "Failed" || (!!call?.error && status !== "Completed" && !isLive(call));
}

export function callStatusMeta(call, t) {
  const status = statusName(call?.status) || "Created";
  if (status === "Completed") {
    // The line ended normally, but whether the call did its job is the summary's verdict: show that, so the
    // header never says "Completed" in green over a red "Did not work out".
    const result = call?.summary?.result;
    if (result === "failed") return { className: "failed", icon: "cancel", text: t("summary.failed") };
    if (result === "partial") return { className: "warning", icon: "adjust", text: t("summary.partial") };
    if (result === "achieved") return { className: "complete", icon: "check_circle", text: t("summary.achieved") };
    return { className: "complete", icon: "check_circle", text: t("status.completed") };
  }
  if (status === "Failed" || (!!call?.error && !isLive(call))) return { className: "failed", icon: "error", text: t("status.failed") };
  if (status === "Busy") return { className: "warning", icon: "phone_missed", text: t("status.busy") };
  if (status === "NoAnswer") return { className: "warning", icon: "phone_missed", text: t("status.noAnswer") };
  if (status === "Canceled") return { className: "warning", icon: "cancel", text: t("status.canceled") };
  if (status === "Ringing") return { className: "ringing", icon: "phone_in_talk", text: t("status.ringing") };
  if (status === "Queued" || status === "Calling") {
    return { className: "live", icon: "radio_button_checked", text: t("status.dialing") };
  }
  if (isLive(call)) {
    const phase = agentPhase(call);
    if (phase === "OnHold") return { className: "hold", icon: "hourglass_top", text: t("status.onHold") };
    if (phase === "Menu") return { className: "live", icon: "dialpad", text: t("status.menu") };
    if (phase === "Voicemail") return { className: "warning", icon: "voicemail", text: t("status.voicemail") };
    if (phase === "Connecting") return { className: "live", icon: "radio_button_checked", text: t("status.connected") };
    return { className: "live", icon: "radio_button_checked", text: t("status.live") };
  }
  return { className: "warning", icon: "info", text: status };
}

// The phone provider answers in its own English. People get a plain reason and what to do about it;
// anything unrecognised is shown as it came.
export function callErrorText(error, t) {
  if (!error) return "";
  if (/not authorized to call|geo-permissions|international permissions/i.test(error)) return t("callErrors.country");
  if (/is not valid|not a valid phone|invalid phone/i.test(error)) return t("callErrors.number");
  if (/authenticate|account sid|auth token/i.test(error)) return t("callErrors.service");
  // The service ended the call itself (CallMinuteBillingService): the same words as its line in the conversation.
  if (/Бесплатные минуты закончились/.test(error)) return t("system.freeCallOver");
  if (/Недостаточно кредитов|На балансе закончились деньги/.test(error)) return t("system.outOfCredits");
  return error;
}

export function contactName(call, t) {
  if (!call) return t("call.noActive");
  if (call.displayName) return call.displayName;

  const prompt = (call.prompt || "").toLowerCase();
  // The goal can be written in any site language: match a few stems in each.
  if (/врач|лікар|клиник|клінік|doctor|clinic|lekarz|przychodni|médico|clínica|arzt|praxis|klinik/.test(prompt)) return t("contacts.clinic");
  if (/банк|bank|banco/.test(prompt)) return t("contacts.bank");
  if (/достав|deliver|courier|kurier|dostaw|paquete|envío|liefer|paket/.test(prompt)) return t("contacts.delivery");
  if (/документ|карта|document|urząd|urzad|documento|trámite|bürgeramt|behörde|dokument/.test(prompt)) return t("contacts.office");
  if (/статус|обращен|звернен|status|support|wsparci|soporte|estado/.test(prompt)) return t("contacts.support");
  return t("contacts.call");
}

export function callDurationSeconds(call) {
  if (!call) return null;
  if (Number.isFinite(call.durationSeconds)) return call.durationSeconds;
  if (isLive(call)) return (Date.now() - new Date(call.createdAt).getTime()) / 1000;
  if (call.createdAt && call.updatedAt) {
    const fallback = (new Date(call.updatedAt).getTime() - new Date(call.createdAt).getTime()) / 1000;
    return fallback > 0 ? fallback : null;
  }
  return null;
}

export function shouldShowTranslation(entry, call) {
  if (!entry?.translation) return false;
  if (normalize(entry.text) === normalize(entry.translation)) return false;
  if (!call) return true;
  if (call.language === call.userLanguage) return false;
  return true;
}

// How long a fresh line keeps its place for a translation that has not arrived yet.
export const TRANSLATION_WAIT_MS = 10000;

// A line of a live call whose translation is still on its way: it is shown with the translation slot
// already in place, so the bubble does not flip from the original to the translation a moment later.
export function translationPending(entry, call, now = Date.now()) {
  if (!entry || entry.translation || !isLive(call)) return false;
  if (!call.userLanguage || call.language === call.userLanguage) return false;
  if (entry.source === "operator") return false;
  const at = Date.parse(entry.timestamp);
  return Number.isFinite(at) && now - at < TRANSLATION_WAIT_MS;
}

export function translationStatus(call, latestEntry, t) {
  if (!call) return t("conversation.translationIdle");
  const remoteSpeaking = isLive(call) && speakerName(latestEntry) === "Remote";
  if (remoteSpeaking) return t("conversation.remoteSpeaking");
  if (!call.language || call.language === "auto") {
    return t("conversation.autoTranslate", { userLanguage: callLanguageName(call.userLanguage, t("languages.autoShort")) });
  }
  if (call.userLanguage === call.language) {
    return t("conversation.noTranslation", { language: callLanguageName(call.userLanguage, t("languages.autoShort")) });
  }
  return t("conversation.translationPair", {
    userLanguage: callLanguageName(call.userLanguage, t("languages.autoShort")),
    remoteLanguage: callLanguageName(call.language, t("languages.autoShort"))
  });
}

function normalize(text = "") {
  return text.trim().replace(/\s+/g, " ").toLocaleLowerCase();
}

const phases = ["Connecting", "Talking", "Menu", "OnHold", "Voicemail", "Ended"];

export function agentPhase(call) {
  const phase = call?.agent?.phase;
  return phases[Number(phase)] || phase || "Connecting";
}

export function pendingSecret(call) {
  return isLive(call) ? (call?.agent?.pendingSecret || "") : "";
}

export function pendingQuestion(call) {
  return isLive(call) ? (call?.agent?.pendingQuestion || "") : "";
}

const systemSources = {
  "dtmf-sent": { icon: "dialpad", key: "system.digitsSent" },
  "dtmf-received": { icon: "dialpad", key: "system.digitsReceived" },
  "dtmf-secret": { icon: "password", key: "system.secretDigits" },
  "hold-start": { icon: "hourglass_top", key: "system.holdStart" },
  "hold-end": { icon: "record_voice_over", key: "system.holdEnd" },
  "hold-timeout": { icon: "timer_off", key: "system.holdTimeout" },
  "voicemail": { icon: "voicemail", key: "system.voicemail" },
  "agent-hangup": { icon: "call_end", key: "system.agentHangup" },
  "remote-hangup": { icon: "call_end", key: "system.remoteHangup" },
  "line-lost": { icon: "signal_disconnected", key: "system.lineLost" },
  "service-restart": { icon: "restart_alt", key: "system.serviceRestart" },
  "user-hangup": { icon: "call_end", key: "system.userHangup" },
  "call-too-long": { icon: "timer_off", key: "system.callTooLong" },
  "free-call-over": { icon: "redeem", key: "system.freeCallOver" },
  "out-of-credits": { icon: "account_balance_wallet", key: "system.outOfCredits" },
  "ai-error": { icon: "error", key: "system.aiError" },
  "language-switch": { icon: "translate", key: "system.languageSwitch" }
};

export function systemMessage(entry, t) {
  const known = systemSources[entry?.source];
  if (!known) return { icon: "info", text: entry?.text || "" };
  return { icon: known.icon, text: t(known.key, { digits: entry.text, language: callLanguageName(entry.text) }) };
}

export function liveHint(call, latestEntry, t) {
  const phase = agentPhase(call);
  const status = statusName(call?.status);
  if (status !== "InProgress") return t("hint.dialing");
  if (phase === "OnHold") return t("hint.onHold");
  if (phase === "Menu") return t("hint.menu");
  if (phase === "Voicemail") return t("hint.voicemail");
  if (!call.autoPilot) {
    return speakerName(latestEntry) === "Remote" ? t("hint.yourTurn") : t("hint.manual");
  }
  return speakerName(latestEntry) === "Remote" ? t("hint.thinking") : t("hint.autopilot");
}
