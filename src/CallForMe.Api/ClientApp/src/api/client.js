import { formatBalance } from "../utils/format.js";

export class ApiError extends Error {
  constructor(message, problem = null, status = 0) {
    super(message);
    this.name = "ApiError";
    this.problem = problem;
    this.status = status;
    this.errors = problem?.errors || {};
  }
}

// What to show for a failed request. Out of balance, the server sends a code and the price in credits:
// the words and the currency are the visitor's own, its Russian detail is only the fallback.
export function errorText(error, t) {
  const problem = error?.problem;
  if (error?.status === 402 && problem?.code === "balance_required" && Number.isFinite(Number(problem.price))) {
    return t("call.oneMinuteCostProfile", { price: formatBalance(problem.price) });
  }
  if (error?.status === 429) return t("auth.tooManyAttempts");
  return error?.message || "";
}

export async function api(url, options = {}) {
  const response = await fetch(url, {
    headers: { "Content-Type": "application/json", ...(options.headers || {}) },
    ...options
  });

  if (!response.ok) {
    let detail = "";
    let problem = null;
    const body = await response.text();
    try {
      problem = body ? JSON.parse(body) : null;
      detail = problem.detail || problem.title || "";
    } catch {
      detail = body;
    }

    throw new ApiError(detail || `HTTP ${response.status}`, problem, response.status);
  }

  return response.status === 204 ? null : response.json();
}

export const apiClient = {
  config: () => api("/api/config"),
  currentUser: () => api("/api/auth/me"),
  login: payload => api("/api/auth/login", { method: "POST", body: JSON.stringify(payload) }),
  register: payload => api("/api/auth/register", { method: "POST", body: JSON.stringify(payload) }),
  telegramLogin: payload => api("/api/auth/telegram", { method: "POST", body: JSON.stringify(payload) }),
  telegramMiniAppLogin: initData => api("/api/auth/telegram-webapp", { method: "POST", body: JSON.stringify({ initData }) }),
  googleLogin: payload => api("/api/auth/google", { method: "POST", body: JSON.stringify(payload) }),
  facebookLogin: payload => api("/api/auth/facebook", { method: "POST", body: JSON.stringify(payload) }),
  logout: () => api("/api/auth/logout", { method: "POST" }),

  balance: clientId => api(`/api/balance/${encodeURIComponent(clientId)}`),
  redeemPromoCode: payload => api("/api/promocodes/redeem", { method: "POST", body: JSON.stringify(payload) }),

  calls: () => api("/api/calls"),
  call: id => api(`/api/calls/${id}`),
  // A document for the call's context: the file goes as it is, the answer is its text.
  readContextFile: file => api("/api/calls/context-file", {
    method: "POST",
    headers: { "Content-Type": "application/octet-stream", "X-File-Name": encodeURIComponent(file.name) },
    body: file
  }),
  placeSearch: payload => api("/api/place-search", { method: "POST", body: JSON.stringify(payload) }),
  createCall: payload => api("/api/calls", { method: "POST", body: JSON.stringify(payload) }),
  // Free trial runs: typed ("text") or a call into this browser ("voice").
  createTrialCall: payload => api("/api/calls/trial", { method: "POST", body: JSON.stringify(payload) }),
  trialLine: (id, payload) => api(`/api/calls/${id}/trial-line`, { method: "POST", body: JSON.stringify(payload) }),
  trialTerms: () => api("/api/calls/trial/terms"),
  trialVoiceToken: () => api("/api/calls/trial/voice-token", { method: "POST" }),
  sendMessage: (id, payload) => api(`/api/calls/${id}/messages`, { method: "POST", body: JSON.stringify(payload) }),
  sendSecretDigits: (id, digits) => api(`/api/calls/${id}/secret-digits`, { method: "POST", body: JSON.stringify({ digits }) }),
  setAutoPilot: (id, enabled) => api(`/api/calls/${id}/autopilot`, { method: "POST", body: JSON.stringify({ enabled }) }),
  endCall: id => api(`/api/calls/${id}/end`, { method: "POST" }),
  summarizeCall: id => api(`/api/calls/${id}/summary`, { method: "POST" }),
  hideCall: id => api(`/api/calls/${id}/hide`, { method: "POST" }),

  pushKey: () => api("/api/push/key"),
  pushSubscribe: payload => api("/api/push/subscribe", { method: "POST", body: JSON.stringify(payload) }),
  pushUnsubscribe: payload => api("/api/push/unsubscribe", { method: "POST", body: JSON.stringify(payload) }),

  accountVoice: () => api("/api/account/voice"),
  referral: () => api("/api/account/referral"),
  referralTerms: () => api("/api/referral/terms"),
  saveAccountVoice: voice => api("/api/account/voice", { method: "POST", body: JSON.stringify({ voice }) }),
  mcpKey: () => api("/api/account/mcp-key"),
  createMcpKey: () => api("/api/account/mcp-key", { method: "POST" }),
  revokeMcpKey: () => api("/api/account/mcp-key", { method: "DELETE" }),
  // Apps signed in through OAuth (Claude, ChatGPT), and the consent page that lets them in.
  oauthApps: () => api("/api/account/oauth-apps"),
  revokeOauthApp: id => api(`/api/account/oauth-apps/${encodeURIComponent(id)}`, { method: "DELETE" }),
  oauthRequest: id => api(`/api/oauth/requests/${encodeURIComponent(id)}`),
  oauthDecision: (id, allow) => api(`/api/oauth/requests/${encodeURIComponent(id)}/decision`, { method: "POST", body: JSON.stringify({ allow }) }),

  tonDepositInfo: () => api("/api/ton/deposit-info"),
  usdtDepositInfo: () => api("/api/usdt/deposit-info"),
  tonDeposits: () => api("/api/ton/deposits"),
  refreshTonDeposits: () => api("/api/ton/refresh", { method: "POST" }),
  stripeCheckout: (credits, currency) => api("/api/stripe/checkout", { method: "POST", body: JSON.stringify({ credits, currency }) }),
  stripeCheck: reference => api(`/api/stripe/checkout/${encodeURIComponent(reference)}/check`, { method: "POST" }),

  adminUsers: () => api("/api/admin/users"),
  adminTonPayments: () => api("/api/admin/ton-payments"),
  promoCodes: () => api("/api/admin/promocodes"),
  createPromoCode: payload => api("/api/admin/promocodes", { method: "POST", body: JSON.stringify(payload) }),
  togglePromoCode: (id, active) => api(`/api/admin/promocodes/${id}`, { method: "PATCH", body: JSON.stringify({ active }) }),

  saveOpenAi: payload => api("/api/config/openai", { method: "POST", body: JSON.stringify(payload) }),
  saveTwilio: payload => api("/api/config/twilio", { method: "POST", body: JSON.stringify(payload) }),
  saveVoice: payload => api("/api/config/voice", { method: "POST", body: JSON.stringify(payload) }),
  saveGoogle: payload => api("/api/config/google", { method: "POST", body: JSON.stringify(payload) }),
  saveFacebook: payload => api("/api/config/facebook", { method: "POST", body: JSON.stringify(payload) }),
  saveMetaConversions: payload => api("/api/config/meta-conversions", { method: "POST", body: JSON.stringify(payload) }),
  saveCallEngine: payload => api("/api/config/call-engine", { method: "POST", body: JSON.stringify(payload) }),
  saveTelegramBot: payload => api("/api/config/telegram-bot", { method: "POST", body: JSON.stringify(payload) }),
  checkTwilio: () => api("/api/config/twilio/check", { method: "POST" }),
  saveTon: payload => api("/api/config/ton", { method: "POST", body: JSON.stringify(payload) }),
  saveUsdt: payload => api("/api/config/usdt", { method: "POST", body: JSON.stringify(payload) }),
  saveStripe: payload => api("/api/config/stripe", { method: "POST", body: JSON.stringify(payload) })
};
