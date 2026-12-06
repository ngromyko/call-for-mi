import { useEffect, useRef, useState } from "react";
import { Dialog, Icon } from "./Dialog.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";
import { useSlidingThumb } from "../hooks/useSlidingThumb.js";

export function AuthDialog({ open, mode, config, onModeChange, onClose, onSubmit, onTelegramSubmit, onGoogleSubmit, submitting }) {
  const { t, locale } = useI18n();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const isRegister = mode === "register";
  const telegramAuth = config?.telegramAuth || {};
  const telegramClientId = telegramAuth.enabled && telegramAuth.clientId ? Number(telegramAuth.clientId) : 0;
  const googleClientId = config?.googleAuth?.enabled ? config.googleAuth.clientId : "";
  const switchRef = useRef(null);
  useSlidingThumb(switchRef, mode);
  const googleButton = useRef(null);
  const googleHandler = useRef(null);

  // Google calls back with a signed ID token; the server checks it and opens a session.
  googleHandler.current = async response => {
    setError("");
    if (!response?.credential) {
      setError(t("auth.googleFailed"));
      return;
    }
    try {
      await onGoogleSubmit({ credential: response.credential });
      onClose();
    } catch (apiError) {
      setError(apiError.message || t("auth.googleFailed"));
    }
  };

  useEffect(() => {
    if (!open || !googleClientId) {
      return undefined;
    }

    let cancelled = false;
    const render = () => {
      const target = googleButton.current;
      if (cancelled || !target || !window.google?.accounts?.id) {
        return;
      }
      window.google.accounts.id.initialize({
        client_id: googleClientId,
        callback: response => googleHandler.current?.(response),
        ux_mode: "popup"
      });
      target.replaceChildren();
      window.google.accounts.id.renderButton(target, {
        type: "standard",
        theme: "outline",
        size: "large",
        shape: "rectangular",
        text: "continue_with",
        logo_alignment: "center",
        locale,
        // Google draws the button at a fixed width (at most 400px): give it the row's width once laid out.
        width: Math.min(Math.max(Math.floor(target.getBoundingClientRect().width) || 320, 200), 400)
      });
    };

    const scriptId = "google-identity-sdk";
    let script = document.getElementById(scriptId);
    if (window.google?.accounts?.id) {
      // The dialog is still opening: wait a frame so the row has its final width.
      requestAnimationFrame(() => requestAnimationFrame(render));
    } else {
      if (!script) {
        script = document.createElement("script");
        script.id = scriptId;
        script.async = true;
        script.src = "https://accounts.google.com/gsi/client";
        document.head.appendChild(script);
      }
      script.addEventListener("load", render);
    }

    return () => {
      cancelled = true;
      script?.removeEventListener("load", render);
    };
  }, [open, googleClientId, locale]);

  useEffect(() => {
    if (open) {
      setUsername("");
      setPassword("");
      setError("");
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
      setError(apiError.message || t("auth.failed"));
    }
  }

  return (
    <Dialog open={open} className="modal small-modal" onCancel={onClose}>
      <form className="modal-card" noValidate onSubmit={submit}>
        <div className="modal-header">
          <div>
            <h2>{t("auth.eyebrow")}</h2>
            <p>{t("auth.help")}</p>
          </div>
          <button type="button" className="icon-button" onClick={onClose} aria-label={t("dialogs.close")}>
            <Icon>close</Icon>
          </button>
        </div>
        <div className="auth-switch" role="tablist" ref={switchRef}>
          <button type="button" role="tab" aria-selected={!isRegister} className={!isRegister ? "active" : ""} onClick={() => onModeChange("login")}>{t("auth.login")}</button>
          <button type="button" role="tab" aria-selected={isRegister} className={isRegister ? "active" : ""} onClick={() => onModeChange("register")}>{t("auth.register")}</button>
        </div>
        <div className="form-error-summary" hidden={!error}>{error}</div>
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
        {telegramClientId || googleClientId ? (
          <div className="telegram-auth-block">
            <span>{t("auth.orTelegram")}</span>
            {googleClientId ? <div className="google-login-button" ref={googleButton} /> : null}
            {telegramClientId ? (
              <button type="button" className="telegram-login-button" onClick={submitTelegram} disabled={submitting}>
                <Icon>send</Icon>
                Telegram
              </button>
            ) : null}
          </div>
        ) : null}
      </form>
    </Dialog>
  );
}
