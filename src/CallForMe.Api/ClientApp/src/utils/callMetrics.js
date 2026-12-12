// The number in international form, the way the server reads it (PhoneNumbers.Normalize), so the price shown
// is the price charged: "+380...", "00380..." and "380..." (long enough to carry a code) are the same number, and
// a short national one gets the home country code, which is the server's default (+48) unless told otherwise.
function normalizeNumber(phoneNumber, homeCountryCode = "+48") {
  const text = String(phoneNumber || "").trim();
  const digits = text.replace(/\D/g, "");
  if (!digits) return "";
  let full;
  if (text.startsWith("+")) full = digits;
  else if (digits.startsWith("00")) full = digits.slice(2);
  // The server also checks the code is a known country; every pricier prefix is one, so this is enough here.
  else if (digits.length >= 11 && digits[0] !== "0") full = digits;
  else full = String(homeCountryCode).replace(/\D/g, "") + (digits[0] === "0" ? digits.slice(1) : digits);
  return `+${full}`;
}

// The country codes the server knows (CallLanguages.ByCountry), longest first.
const COUNTRY_CODES = ["+48", "+49", "+43", "+41", "+423", "+380", "+7", "+375", "+996", "+34", "+52", "+54", "+56", "+57",
  "+51", "+58", "+593", "+598", "+506", "+33", "+32", "+352", "+377", "+39", "+378", "+420", "+44", "+1", "+61", "+64",
  "+353", "+91", "+65", "+27", "+356", "+31", "+46", "+45", "+47"].sort((a, b) => b.length - a.length);

// The country code a number without one gets: the country of the user's most recent call, as on the server
// (CallEndpoints: "a number with no country code is taken to be in the country this user called last").
export function homeCountryCode(calls) {
  let last = null;
  for (const call of calls || []) {
    if (call?.id === "demo-call" || call?.isDemo || !call?.phoneNumber) continue;
    if (!last || String(call.createdAt || "") > String(last.createdAt || "")) last = call;
  }
  const phone = String(last?.phoneNumber || "").trim();
  return COUNTRY_CODES.find(code => phone.startsWith(code)) || "+48";
}

// The pricier destination this number goes to ({ code, perMinute }), or null at the base price.
export function pricierDestination(config, phoneNumber, home) {
  if (String(phoneNumber || "").replace(/\D/g, "").length < 3) return null;
  const normalized = normalizeNumber(phoneNumber, home || undefined);
  let best = null;
  for (const item of config?.callPrices || []) {
    for (const prefix of item.prefixes || []) {
      if (normalized.startsWith(prefix) && (!best || prefix.length > best.prefix.length)) {
        best = { prefix, code: item.code, country: item.country, perMinute: Number(item.perMinute) };
      }
    }
  }
  return best && Number.isFinite(best.perMinute) ? best : null;
}

// The base price per minute, or, given a phone number, the price for that destination
// (dearer destinations, by Twilio's rates for them, come from /call-prices.json into config.callPrices).
export function callPrice(config, phoneNumber, home) {
  const base = Number.isFinite(Number(config?.callPricePerMinute)) ? Number(config.callPricePerMinute) : 0.35;
  const normalized = normalizeNumber(phoneNumber, home || undefined);
  if (!normalized) return base;
  let best = null;
  for (const item of config?.callPrices || []) {
    for (const prefix of item.prefixes || []) {
      if (normalized.startsWith(prefix) && (!best || prefix.length > best.prefix.length)) {
        best = { prefix, perMinute: Number(item.perMinute) };
      }
    }
  }
  return best && Number.isFinite(best.perMinute) ? best.perMinute : base;
}

export function hasCallChanged(left, right) {
  if (!left || !right) return !!left !== !!right;
  return left.updatedAt !== right.updatedAt ||
    left.status !== right.status ||
    (left.transcript?.length || 0) !== (right.transcript?.length || 0) ||
    (left.suggestions?.length || 0) !== (right.suggestions?.length || 0);
}

export function wait(ms) {
  return new Promise(resolve => setTimeout(resolve, ms));
}

// The free first call a new Google, Facebook or Telegram account gets, in seconds; 0 when the site has nothing
// to promise (the offer is off, or none of those sign-ins is on). The site says "first call free" only from this.
export function freeCallOffer(config) {
  const seconds = Number(config?.freeCallSeconds);
  const social = config?.googleAuth?.enabled || config?.facebookAuth?.enabled || config?.telegramAuth?.enabled;
  return social && Number.isFinite(seconds) && seconds > 0 ? seconds : 0;
}

// The free first call still waiting on this account, in seconds (it comes with the balance); 0 when there is none.
export function ownFreeCall(balance) {
  const seconds = Number(balance?.freeCallSeconds);
  return Number.isFinite(seconds) && seconds > 0 ? seconds : 0;
}

// "3" for 180 seconds: the minutes of the free call as the texts say them.
export function freeMinutes(seconds) {
  return String(Math.round((Number(seconds) || 0) / 6) / 10);
}
