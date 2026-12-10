import { formatMoney } from "./money.js";
export function formatPhone(phone, t) {
  return phone || t("call.chooseNumber");
}

// A trial run is not dialled: "Trial · typed" in place of a phone number.
export function callLine(call, t) {
  if (call?.testMode) {
    return `${t("trial.badge")} · ${call.testMode === "voice" ? t("trial.voice") : t("trial.text")}`;
  }
  return formatPhone(call?.phoneNumber, t);
}

// Dates follow the site language, not the browser's: an English page shows English month names.
let displayLocale;

export function setDisplayLocale(locale) {
  displayLocale = locale || undefined;
}

export function getDisplayLocale() {
  return displayLocale;
}

export function formatTime(value) {
  return new Intl.DateTimeFormat(displayLocale, { hour: "2-digit", minute: "2-digit", hour12: false }).format(new Date(value));
}

// History rows: the time for today's calls, the day for older ones.
export function formatCallTime(value) {
  const date = new Date(value);
  if (date.toDateString() === new Date().toDateString()) return formatTime(value);
  return new Intl.DateTimeFormat(displayLocale, { day: "numeric", month: "short" }).format(date);
}

export function formatDuration(seconds) {
  if (!Number.isFinite(seconds) || seconds < 0) return "";

  const total = Math.max(0, Math.round(seconds));
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const rest = total % 60;
  if (hours > 0) {
    return `${hours}:${minutes.toString().padStart(2, "0")}:${rest.toString().padStart(2, "0")}`;
  }

  return `${minutes}:${rest.toString().padStart(2, "0")}`;
}

export function formatShortDate(value) {
  if (!value) return "-";
  return new Intl.DateTimeFormat(displayLocale, {
    day: "2-digit",
    month: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false
  }).format(new Date(value));
}

// A balance or price for the user: credits shown as money in their currency (see money.js).
export function formatBalance(value) {
  return formatMoney(value);
}

// Credits as a plain number, for the admin pages, which count in credits.
export function formatCredits(value) {
  const amount = Number(value || 0);
  return Number.isFinite(amount)
    ? amount.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })
    : "0.00";
}

export function formatTon(value) {
  const amount = Number(value || 0);
  return amount.toLocaleString(undefined, { maximumFractionDigits: 9 });
}

export function formatUsdt(value) {
  const amount = Number(value || 0);
  return amount.toLocaleString(undefined, { maximumFractionDigits: 6 });
}

export function getClientId(auth) {
  if (auth?.authenticated && auth.balanceClientId) return auth.balanceClientId;

  const key = "callforme_client_id";
  let clientId = memoryClientId;
  try {
    clientId = localStorage.getItem(key) || memoryClientId;
  } catch {
    // Site data blocked: reading throws. The id then lives in memory for this visit.
  }
  if (!clientId) {
    clientId = crypto.randomUUID ? crypto.randomUUID() : `client-${Date.now()}-${Math.random().toString(16).slice(2)}`;
    try {
      localStorage.setItem(key, clientId);
    } catch {
      // Kept in memory below.
    }
  }
  memoryClientId = clientId;
  return clientId;
}

let memoryClientId = "";

export const USDT_TON_JETTON_MASTER = "EQCxE6mUtQJKFnGfaROTKOt1lZbDiiX1kCixRv7Nw2Id_sDs";

export function tonTransferLink(walletAddress, tonAmount, comment) {
  const nanotons = Math.max(0, Math.round(Number(tonAmount || 0) * 1_000_000_000));
  return `https://app.tonkeeper.com/transfer/${encodeURIComponent(walletAddress || "")}?amount=${nanotons}&text=${encodeURIComponent(comment || "")}`;
}

export function isTonUsdtNetwork(network) {
  const normalized = String(network || "TON").trim().toUpperCase();
  return !normalized || normalized === "TON" || normalized === "TON-USDT" || normalized === "USDT-TON";
}

export function usdtTransferLink(walletAddress, usdtAmount, comment, network = "TON", jettonMasterAddress = USDT_TON_JETTON_MASTER) {
  if (!isTonUsdtNetwork(network)) return "";

  const micros = Math.max(0, Math.round(Number(usdtAmount || 0) * 1_000_000));
  return `https://app.tonkeeper.com/transfer/${encodeURIComponent(walletAddress || "")}?jetton=${encodeURIComponent(jettonMasterAddress || USDT_TON_JETTON_MASTER)}&amount=${micros}&text=${encodeURIComponent(comment || "")}`;
}

export function isFullTwilioAccountSid(value) {
  return /^AC[0-9a-fA-F]{32}$/.test(value);
}
