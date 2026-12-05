import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// "Connect an AI assistant": one personal link that an assistant (Claude, ChatGPT, Cursor…)
// uses as an MCP server. The link is shown once, right after it is created.
export function McpConnectPanel({ onCopy }) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const [info, setInfo] = useState(null);
  const [key, setKey] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    if (!open || info) return;
    apiClient.mcpKey().then(setInfo).catch(() => setError(t("mcp.failed")));
  }, [open, info, t]);

  const run = async action => {
    setBusy(true);
    setError("");
    try {
      await action();
    } catch (failure) {
      setError(failure.message || t("mcp.failed"));
    } finally {
      setBusy(false);
    }
  };

  const create = () => run(async () => {
    const created = await apiClient.createMcpKey();
    setKey(created.key);
    setInfo({ exists: true, hint: "" });
  });

  const revoke = () => run(async () => {
    await apiClient.revokeMcpKey();
    setKey("");
    setInfo({ exists: false });
  });

  const link = key ? `${window.location.origin}/mcp/${key}` : "";
  const command = key
    ? `claude mcp add --transport http callforme ${window.location.origin}/mcp --header "Authorization: Bearer ${key}"`
    : "";

  return (
    <details className="promo-collapse mcp-connect" onToggle={event => setOpen(event.currentTarget.open)}>
      <summary>{t("mcp.title")}</summary>
      <p className="mcp-text">{t("mcp.about")}</p>

      {key ? (
        <>
          <label className="mcp-field">
            <span>{t("mcp.link")}</span>
            <div className="mcp-copy-row">
              <input type="text" readOnly value={link} onFocus={event => event.target.select()} />
              <button type="button" aria-label={t("mcp.copy")} onClick={() => onCopy(link)}>
                <Icon>content_copy</Icon>
              </button>
            </div>
          </label>
          <p className="mcp-text">{t("mcp.howTo")}</p>
          <label className="mcp-field">
            <span>{t("mcp.claudeCode")}</span>
            <div className="mcp-copy-row">
              <input type="text" readOnly value={command} onFocus={event => event.target.select()} />
              <button type="button" aria-label={t("mcp.copy")} onClick={() => onCopy(command)}>
                <Icon>content_copy</Icon>
              </button>
            </div>
          </label>
          <p className="mcp-text mcp-warning">{t("mcp.keepSecret")}</p>
        </>
      ) : info?.exists ? (
        <p className="mcp-text">{t("mcp.exists")}</p>
      ) : null}

      {error ? <p className="mcp-text mcp-error" role="alert">{error}</p> : null}

      <div className="mcp-actions">
        <button type="button" className="account-button" disabled={busy || (open && !info)} onClick={create}>
          <Icon>link</Icon>
          {info?.exists ? t("mcp.recreate") : t("mcp.create")}
        </button>
        {info?.exists ? (
          <button type="button" className="account-button mcp-revoke" disabled={busy} onClick={revoke}>
            <Icon>link_off</Icon>
            {t("mcp.revoke")}
          </button>
        ) : null}
      </div>
    </details>
  );
}
