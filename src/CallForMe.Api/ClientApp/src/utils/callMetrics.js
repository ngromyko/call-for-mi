// The pricier destination this number goes to ({ code, perMinute }), or null at the base price.
export function pricierDestination(config, phoneNumber) {
  const number = String(phoneNumber || "").replace(/[^\d+]/g, "");
  if (number.replace("+", "").length < 3) return null;
  const normalized = number.startsWith("+") ? number : `+${number}`;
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
  const base = Number.isFinite(Number(config?.callPricePerMinute)) ? Number(config.callPricePerMinute) : 0.5;
  const number = String(phoneNumber || "").replace(/[^\d+]/g, "");
  if (!number) return base;
  const normalized = number.startsWith("+") ? number : `+${number}`;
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
