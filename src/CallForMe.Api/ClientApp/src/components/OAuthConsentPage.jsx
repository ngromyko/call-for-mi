import { useCallback, useEffect, useState } from "react";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";
import { takeFacebookRedirect } from "../utils/facebookLogin.js";
import { forgetConsentPage, rememberConsentPage } from "../utils/oauthConsent.js";
import { takeTelegramRedirect, telegramRedirectUri } from "../utils/telegramRedirect.js";
import { AuthDialog } from "./AuthDialog.jsx";
import { Icon } from "./Dialog.jsx";
import { LanguageSwitcher } from "./LanguageSwitcher.jsx";
import "../styles/oauth.css";

// "<App> wants to place calls…": an AI assistant (Claude, ChatGPT…) asked to connect to the account through
// OAuth. The person signs in with the usual dialog if needed, then allows or declines; the answer goes back
// to the assistant's own address, whose host is shown so a look-alike app is easier to spot.
export function OAuthConsentPage() {
  const { t } = useI18n();
  const requestId = new URLSearchParams(window.location.search).get("request") || "";
  const [request, setRequest] = useState(null);
  const [expired, setExpired] = useState(false);
  const [auth, setAuth] = useState(null);
  const [config, setConfig] = useState(null);
  const [authDialog, setAuthDialog] = useState({ open: false, mode: "login" });
  const [submitting, setSubmitting] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const signIn = useCallback(async call => {
    setSubmitting(true);
    try {
      const next = await call();
      setAuth(next);
      return next;
    } finally {
      setSubmitting(false);
    }
  }, []);

  useEffect(() => {
    let alive = true;
    (async () => {
      const [info, me, settings] = await Promise.all([
        requestId ? apiClient.oauthRequest(requestId).catch(() => null) : null,
        apiClient.currentUser().catch(() => ({ authenticated: false })),
        apiClient.config().catch(() => null)
      ]);
      if (!alive) return;
      setConfig(settings);
      if (!info) {
        setExpired(true);
        setAuth(me);
        forgetConsentPage();
        return;
      }
      setRequest(info);

      // Back from Telegram's or Facebook's sign-in page, which this page started.
      let current = me;
      const facebook = takeFacebookRedirect();
      const telegram = takeTelegramRedirect();
      try {
        if (facebook.token) {
          current = await apiClient.facebookLogin({ accessToken: facebook.token, language: document.documentElement.lang });
        } else if (telegram.code) {
          current = await apiClient.telegramLogin({ code: telegram.code, code_verifier: telegram.verifier, redirect_uri: telegramRedirectUri() });
        } else if (facebook.error || telegram.error) {
          setError(t("auth.failed"));
        }
      } catch (failure) {
        setError(failure.message || t("auth.failed"));
      }
      if (!alive) return;
      setAuth(current);
      if (!current?.authenticated) {
        rememberConsentPage();
        setAuthDialog({ open: true, mode: "login" });
      }
    })();
    return () => { alive = false; };
    // Runs once: the request id is fixed for this page.
  }, []);

  const decide = async allow => {
    setBusy(true);
    setError("");
    try {
      const { redirectUrl } = await apiClient.oauthDecision(requestId, allow);
      forgetConsentPage();
      window.location.assign(redirectUrl);
    } catch (failure) {
      if (failure.status === 404) setExpired(true);
      else setError(failure.message || t("oauth.failed"));
      setBusy(false);
    }
  };

  const switchAccount = async () => {
    await apiClient.logout().catch(() => {});
    setAuth({ authenticated: false });
    rememberConsentPage();
    setAuthDialog({ open: true, mode: "login" });
  };

  const signedIn = !!auth?.authenticated;
  const userName = auth?.user?.displayName || auth?.user?.username || "";
  const client = request?.clientName || "";

  return (
    <main className="oauth-page">
      <section className="oauth-card" aria-live="polite">
        <div className="oauth-brand">
          <img src="/icon-192.png?v=3" alt="" width="40" height="40" />
          <strong>CallForMe</strong>
        </div>

        {expired ? (
          <>
            <h1>{t("oauth.expiredTitle")}</h1>
            <p className="oauth-lead">{t("oauth.expired")}</p>
            <a className="acct-quiet oauth-home" href="/">{t("oauth.toSite")}</a>
          </>
        ) : !request || !auth ? (
          <p className="oauth-lead">{t("oauth.loading")}</p>
        ) : (
          <>
            <h1>{t("oauth.title", { client })}</h1>
            <p className="oauth-lead">{t("oauth.lead", { client })}</p>
            <ul className="oauth-list">
              <li><Icon>call</Icon>{t("oauth.canCall")}</li>
              <li><Icon>history</Icon>{t("oauth.canRead")}</li>
              <li><Icon>account_balance_wallet</Icon>{t("oauth.canBalance")}</li>
              <li className="oauth-never"><Icon>lock</Icon>{t("oauth.never")}</li>
            </ul>
            <p className="oauth-redirect">
              {t("oauth.returnsTo")} <strong>{request.redirectHost}</strong>
            </p>
            {request.loopback ? <p className="oauth-warning"><Icon>warning</Icon>{t("oauth.loopback")}</p> : null}
            {error ? <p className="oauth-error" role="alert">{error}</p> : null}

            {signedIn ? (
              <>
                <p className="oauth-account">
                  {t("oauth.signedInAs", { name: userName })}{" "}
                  <button type="button" className="oauth-link" onClick={switchAccount} disabled={busy}>{t("oauth.switch")}</button>
                </p>
                <div className="oauth-actions">
                  <button type="button" className="acct-quiet" onClick={() => decide(false)} disabled={busy}>{t("oauth.deny")}</button>
                  <button type="button" className="acct-primary" onClick={() => decide(true)} disabled={busy}>{t("oauth.allow")}</button>
                </div>
                <p className="oauth-note">{t("oauth.revokeLater")}</p>
              </>
            ) : (
              <div className="oauth-actions">
                <button type="button" className="acct-quiet" onClick={() => decide(false)} disabled={busy}>{t("oauth.deny")}</button>
                <button type="button" className="acct-primary" onClick={() => setAuthDialog({ open: true, mode: "login" })}>{t("oauth.signIn")}</button>
              </div>
            )}
          </>
        )}
      </section>
      <LanguageSwitcher />

      <AuthDialog
        open={authDialog.open}
        mode={authDialog.mode}
        config={config}
        submitting={submitting}
        onModeChange={mode => setAuthDialog(current => ({ ...current, mode }))}
        onClose={() => setAuthDialog(current => ({ ...current, open: false }))}
        onSubmit={payload => signIn(() => (authDialog.mode === "register" ? apiClient.register(payload) : apiClient.login(payload)))}
        onTelegramSubmit={payload => signIn(() => apiClient.telegramLogin(payload))}
        onGoogleSubmit={payload => signIn(() => apiClient.googleLogin({ ...payload, language: document.documentElement.lang }))}
        onFacebookSubmit={payload => signIn(() => apiClient.facebookLogin({ ...payload, language: document.documentElement.lang }))}
      />
    </main>
  );
}
