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

// The pricier destination this number goes to ({ code, perMinute }), or null at the base price.
export function pricierDestination(config, phoneNumber) {
  if (String(phoneNumber || "").replace(/\D/g, "").length < 3) return null;
  const normalized = normalizeNumber(phoneNumber);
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
// (calls to the former USSR countries cost more; the server sends their prices in config.callPrices).
export function callPrice(config, phoneNumber) {
  const base = Number.isFinite(Number(config?.callPricePerMinute)) ? Number(config.callPricePerMinute) : 0.35;
  const normalized = normalizeNumber(phoneNumber);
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
