import { errorText } from "../api/client.js";
import { useEffect, useRef, useState } from "react";
import { Dialog, Icon } from "./Dialog.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";
import { copyPageLink, externalUrl, isAndroid, isInAppBrowser, isInstagramIos, isIos, keepSignInInAddress, openInExternalBrowser } from "../utils/inAppBrowser.js";
import { startTelegramRedirect } from "../utils/telegramRedirect.js";
import { isTelegramMiniApp } from "../utils/telegramMiniApp.js";
import { freeCallOffer, freeMinutes } from "../utils/callMetrics.js";
import { facebookLoginOptions, facebookSdkReady, loadFacebookSdk, startFacebookRedirect } from "../utils/facebookLogin.js";

export function AuthDialog({ open, mode, config, onModeChange, onClose, onSubmit, onTelegramSubmit, onGoogleSubmit, onFacebookSubmit, submitting }) {
  const { locale, t } = useI18n();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const isRegister = mode === "register";
  const telegramAuth = config?.telegramAuth || {};
  // Inside the Telegram Mini App the person is signed in with Telegram already: no second Telegram button.
  const telegramClientId = telegramAuth.enabled && telegramAuth.clientId && !isTelegramMiniApp() ? Number(telegramAuth.clientId) : 0;
  const googleClientId = config?.googleAuth?.enabled ? config.googleAuth.clientId : "";
  const facebookAppId = config?.facebookAuth?.enabled ? config.facebookAuth.appId : "";
  const providers = [googleClientId && "Google", facebookAppId && "Facebook", telegramClientId && "Telegram"].filter(Boolean);
  const hasSocial = providers.length > 0;
  // A new account made with one of these gets a free first call; the window says so, and with which ones
  // (an account with a username and password gets none).
  const gift = hasSocial && (isRegister || !knownDevice()) ? freeCallOffer(config) : 0;
  const googleClient = useRef(null);
  const [googleReady, setGoogleReady] = useState(false);
  // Inside Instagram or Facebook Google refuses to sign in (disallowed_useragent): the same button reopens the site
  // in the phone's own browser, where it works. A note appears only if the phone could not be sent there.
  const [inApp] = useState(isInAppBrowser);
  // The provider whose sign-in could not leave this browser; the note then says how to open the browser by hand.
  const [inAppHint, setInAppHint] = useState("");
  // null until asked; false when the app refused the clipboard: the address is then shown to copy by hand.
  const [linkCopied, setLinkCopied] = useState(null);
  const hintTimer = useRef(0);
  const hintRef = useRef(null);

  const leaveInAppBrowser = (provider = "google") => {
    setError("");
    setLinkCopied(null);
    window.clearTimeout(hintTimer.current);
    const tried = openInExternalBrowser({ signIn: provider });
    // The phone stayed here (the app blocks the way out, or an old iOS): nothing else would be seen to happen.
    hintTimer.current = window.setTimeout(() => {
      if (!tried || document.visibilityState === "visible") {
        keepSignInInAddress(provider);
        setInAppHint(provider);
      }
    }, tried ? 900 : 0);
  };

  useEffect(() => () => window.clearTimeout(hintTimer.current), []);
  useEffect(() => {
    if (!open) window.clearTimeout(hintTimer.current);
  }, [open]);
  useEffect(() => {
    if (inAppHint) hintRef.current?.scrollIntoView({ block: "center" });
  }, [inAppHint]);

  // Our own button opens Google's account chooser (never "Continue as ...") and returns an access token;
  // the server asks Google whom it was issued to and opens a session.
  const finishGoogle = async response => {
    setError("");
    if (!response?.access_token) {
      if (response?.error && response.error !== "popup_closed") setError(t("auth.googleFailed"));
      return;
    }
    try {
      await onGoogleSubmit({ accessToken: response.access_token });
      onClose();
    } catch (apiError) {
      setError(apiError.message || t("auth.googleFailed"));
    }
  };
  const googleHandler = useRef(finishGoogle);
  googleHandler.current = finishGoogle;

  useEffect(() => {
    if (!open || !googleClientId || inApp) {
      return undefined;
    }

    let cancelled = false;
    const setup = () => {
      if (cancelled || !window.google?.accounts?.oauth2) {
        return;
      }
      googleClient.current = window.google.accounts.oauth2.initTokenClient({
        client_id: googleClientId,
        scope: "openid email profile",
        prompt: "select_account",
        callback: response => googleHandler.current(response),
        error_callback: error => googleHandler.current({ error: error?.type })
      });
      setGoogleReady(true);
    };

    const scriptId = "google-identity-sdk";
    let script = document.getElementById(scriptId);
    if (window.google?.accounts?.oauth2) {
      setup();
    } else {
      if (!script) {
        script = document.createElement("script");
        script.id = scriptId;
        script.async = true;
        script.src = "https://accounts.google.com/gsi/client";
        document.head.appendChild(script);
      }
      script.addEventListener("load", setup);
    }

    return () => {
      cancelled = true;
      script?.removeEventListener("load", setup);
    };
  }, [open, googleClientId, inApp]);

  const submitGoogle = () => {
    setError("");
    googleClient.current?.requestAccessToken({ prompt: "select_account" });
  };

  // The SDK loads only when the dialog opens, so FB.login can open its popup right inside the click
  // (a popup opened later, after a wait, is blocked). If it fails to load, the button uses the redirect.
  useEffect(() => {
    if (open && facebookAppId) loadFacebookSdk(facebookAppId).catch(() => {});
  }, [open, facebookAppId]);

  const finishFacebook = async accessToken => {
    try {
      await onFacebookSubmit({ accessToken });
      onClose();
    } catch (apiError) {
      setError(apiError.message || t("auth.facebookFailed"));
    }
  };

  const submitFacebook = () => {
    setError("");
    // In Instagram on an iPhone Facebook's page did not open at all: it opens in the phone's browser, like Google.
    if (isInstagramIos()) {
      leaveInAppBrowser("facebook");
      return;
    }
    // On a phone the SDK's popup hands over to the Facebook app, which then does not come back to the browser
    // tab: there the same tab goes to Facebook's page and returns to /auth/facebook/callback.
    if (isAndroid() || isIos() || !facebookSdkReady(facebookAppId)) {
      startFacebookRedirect(facebookAppId);
      return;
    }
    try {
      window.FB.login(response => {
        const token = response?.authResponse?.accessToken;
        if (token) {
          finishFacebook(token);
        } else if (inApp) {
          // Inside Instagram or Facebook the popup is often blocked and comes back empty: go through the page instead.
          startFacebookRedirect(facebookAppId);
        }
        // Elsewhere an empty answer means the person closed the window: nothing to say.
      }, facebookLoginOptions);
    } catch {
      startFacebookRedirect(facebookAppId);
    }
  };

  useEffect(() => {
    if (open) {
      setUsername("");
      setPassword("");
      setError("");
      setInAppHint("");
      setLinkCopied(null);
    }
  }, [open, mode]);

  useEffect(() => {
    if (!open || !telegramClientId) {
      return undefined;
    }

    const scriptId = "telegram-login-sdk";
    if (document.getElementById(scriptId)) {
      return undefined;
    }
    const script = document.createElement("script");
    script.id = scriptId;
    script.async = true;
    script.src = "https://telegram.org/js/telegram-login.js";
    document.head.appendChild(script);
    return undefined;
  }, [open, telegramClientId]);

  async function submitTelegram() {
    setError("");
    // Inside Instagram or Facebook Telegram's sign-in page never hears back from the Telegram app: the site reopens
    // in the phone's own browser and goes straight on to Telegram's page there, like Google.
    if (inApp && telegramClientId && telegramAuth.redirect) {
      leaveInAppBrowser("telegram");
      return;
    }
    // On a phone Telegram's popup turns into a separate view (inside Instagram and Facebook always) whose answer
    // never reaches this page: there the same tab goes to Telegram's page and comes back.
    if (telegramClientId && telegramAuth.redirect && (isAndroid() || isIos() || inApp)) {
      await startTelegramRedirect(telegramClientId);
      return;
    }
    if (!telegramClientId || !window.Telegram?.Login?.auth) {
      setError(t("auth.telegramUnavailable"));
      return;
    }

    window.Telegram.Login.auth({ client_id: telegramClientId }, async result => {
      if (!result || result.error || !result.id_token) {
        setError(result?.error || t("auth.telegramFailed"));
        return;
      }

      try {
        await onTelegramSubmit({ id_token: result.id_token });
        onClose();
      } catch (apiError) {
        setError(apiError.message || t("auth.telegramFailed"));
      }
    });
  }

  async function submit(event) {
    event.preventDefault();
    setError("");
    if (!username.trim() || !password) {
      setError(t("auth.missing"));
      return;
    }

    try {
      await onSubmit({ username: username.trim(), password });
      onClose();
    } catch (apiError) {
      setError(errorText(apiError, t) || t("auth.failed"));
    }
  }

  return (
    <Dialog open={open} className="modal small-modal" onCancel={onClose}>
      <form className="modal-card" noValidate onSubmit={submit}>
        <div className="modal-header">
          <div>
            <h2>{gift > 0 ? t("free.badge") : t("auth.eyebrow")}</h2>
            <p>{gift > 0
              ? t("free.signUpHelp", { minutes: freeMinutes(gift), providers: listOf(providers, locale) })
              : t("auth.help")}</p>
          </div>
          <button type="button" className="icon-button" onClick={onClose} aria-label={t("dialogs.close")}>
            <Icon>close</Icon>
          </button>
        </div>
        <div className="form-error-summary" hidden={!error}>{error}</div>
        {hasSocial ? (
          <div className="telegram-auth-block auth-social">
            {inAppHint ? (
              <div className="in-app-note" role="status" ref={hintRef}>
                <strong>{t("auth.inAppTitle")}</strong>
                <p>{t("auth.inAppHint")}</p>
                <button type="button" className="in-app-copy" onClick={async () => setLinkCopied(await copyPageLink(inAppHint))}>
                  <Icon>{linkCopied ? "check" : "content_copy"}</Icon>
                  {linkCopied ? t("auth.inAppCopied") : t("auth.inAppCopy")}
                </button>
                {linkCopied === false ? <p className="in-app-address">{externalUrl(inAppHint).href}</p> : null}
              </div>
            ) : null}
            {googleClientId ? (
              <button
                type="button"
                className="social-login-button google-login"
                onClick={inApp ? () => leaveInAppBrowser("google") : submitGoogle}
                disabled={submitting || (!inApp && !googleReady)}
              >
                <svg className="google-mark" viewBox="0 0 48 48" aria-hidden="true">
                  <path fill="#EA4335" d="M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z"/>
                  <path fill="#4285F4" d="M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.78 7.18l7.73 6c4.51-4.18 7.09-10.36 7.09-17.65z"/>
                  <path fill="#FBBC05" d="M10.53 28.59c-.48-1.45-.76-2.99-.76-4.59s.27-3.14.76-4.59l-7.98-6.19C.92 16.46 0 20.12 0 24c0 3.88.92 7.54 2.56 10.78l7.97-6.19z"/>
                  <path fill="#34A853" d="M24 48c6.48 0 11.93-2.13 15.89-5.81l-7.73-6c-2.15 1.45-4.92 2.3-8.16 2.3-6.26 0-11.57-4.22-13.47-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z"/>
                </svg>
                {t("auth.googleButton")}
              </button>
            ) : null}
            {facebookAppId ? (
              <button type="button" className="social-login-button facebook-login" onClick={submitFacebook} disabled={submitting}>
                <svg className="facebook-mark" viewBox="0 0 24 24" aria-hidden="true">
                  <path fill="#0866FF" d="M24 12.07C24 5.41 18.63 0 12 0S0 5.41 0 12.07C0 18.1 4.39 23.1 10.13 24v-8.44H7.08v-3.49h3.05V9.41c0-3.02 1.79-4.69 4.53-4.69 1.31 0 2.68.24 2.68.24v2.97h-1.51c-1.49 0-1.96.93-1.96 1.89v2.26h3.33l-.53 3.49h-2.8V24C19.61 23.1 24 18.1 24 12.07z"/>
                  <path fill="#fff" d="M16.67 15.56l.53-3.49h-3.33V9.81c0-.96.47-1.89 1.96-1.89h1.51V4.95s-1.37-.24-2.68-.24c-2.74 0-4.53 1.67-4.53 4.69v2.66H7.08v3.49h3.05V24a12.2 12.2 0 003.74 0v-8.44h2.8z"/>
                </svg>
                {t("auth.facebookButton")}
              </button>
            ) : null}
            {telegramClientId ? (
              <button type="button" className="social-login-button telegram-login-button" onClick={submitTelegram} disabled={submitting}>
                <Icon>send</Icon>
                Telegram
              </button>
            ) : null}
          </div>
        ) : null}
        {/* One tap with Google, Facebook or Telegram comes first; the username form is the other way in. */}
        {hasSocial ? <div className="auth-or"><span>{t("auth.orPassword")}</span></div> : null}
        <label>
          <span>{t("auth.username")}</span>
          <input type="text" autoComplete="username" value={username} onChange={event => setUsername(event.target.value)} />
        </label>
        <label>
          <span>{t("auth.password")}</span>
          <input
            type="password"
            autoComplete={isRegister ? "new-password" : "current-password"}
            placeholder={isRegister ? t("auth.passwordPlaceholder") : ""}
            value={password}
            onChange={event => setPassword(event.target.value)}
          />
        </label>
        <button type="submit" className="primary-button auth-submit" disabled={submitting}>
          <span>{isRegister ? t("auth.registerSubmit") : t("auth.loginSubmit")}</span>
        </button>
        <p className="auth-mode-toggle">
          {isRegister ? t("auth.haveAccount") : t("auth.noAccount")}{" "}
          <button type="button" className="link-button" onClick={() => { setError(""); onModeChange(isRegister ? "login" : "register"); }}>
            {isRegister ? t("auth.toLogin") : t("auth.toRegister")}
          </button>
        </p>
      </form>
    </Dialog>
  );
}

// "Google, Facebook or Telegram" in the site language.
function listOf(names, locale) {
  try {
    return new Intl.ListFormat(locale, { type: "disjunction" }).format(names);
  } catch {
    return names.join(", ");
  }
}

function knownDevice() {
  try {
    return !!localStorage.getItem("cfm-known-user");
  } catch {
    return false;
  }
}
