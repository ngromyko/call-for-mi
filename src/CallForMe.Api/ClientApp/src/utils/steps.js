// Counts how far new visitors get (landing opened, task sent, sign-in opened…). The server keeps only daily totals
// per step and ad source; nothing about the visitor is sent or stored. See Services/VisitSteps.cs.
function source() {
  const query = new URLSearchParams(window.location.search);
  const utm = (query.get("utm_source") || "").toLowerCase();
  if (query.has("fbclid") || /^(ig|fb|meta|facebook|instagram|threads)/.test(utm)) return "meta";
  if (query.has("gclid") || query.has("gbraid") || query.has("wbraid") || /google|youtube/.test(utm)) return "google";
  if (query.has("ttclid") || /tiktok/.test(utm)) return "tiktok";
  if (/telegram|^tg/.test(utm)) return "telegram";
  return utm ? "other" : "";
}

const counted = new Set();
// Read when the page opens: the app takes the ad's tags out of the address as it moves between screens.
const from = typeof window === "undefined" ? "" : source();

/** Once per page load for each step. */
export function countStep(step) {
  if (counted.has(step)) return;
  counted.add(step);
  fetch("/api/steps", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ step, source: from }),
    credentials: "omit",
    // The page may be leaving for the app at this very moment.
    keepalive: true
  }).catch(() => {});
}
