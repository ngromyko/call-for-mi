// An invite link (?invite=CODE): remember the code for 30 days in a cookie the server reads when the
// account is created, and take it out of the address bar.
export function rememberInvite() {
  const url = new URL(window.location.href);
  const invite = (url.searchParams.get("invite") || "").trim().toUpperCase();
  if (/^[A-Z0-9]{4,16}$/.test(invite)) {
    const secure = window.location.protocol === "https:" ? "; Secure" : "";
    document.cookie = `cfm_ref=${invite}; Max-Age=2592000; Path=/; SameSite=Lax${secure}`;
  }
  if (url.searchParams.has("invite")) {
    url.searchParams.delete("invite");
    window.history.replaceState(window.history.state, "", url.pathname + url.search + url.hash);
  }
}
