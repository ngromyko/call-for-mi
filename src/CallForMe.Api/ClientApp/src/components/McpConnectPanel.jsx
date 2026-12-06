import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// "Connect an AI assistant": one personal link that an assistant (Claude, ChatGPT, Cursor…)
// uses as an MCP server. The link is shown once, right after it is created.
export function McpConnectPanel({ onCopy }) {
  const { t } = useI18n();
  const [info, setInfo] = useState(null);
  const [key, setKey] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    apiClient.mcpKey().then(setInfo).catch(() => setInfo({ exists: false }));
  }, []);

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
    setInfo({ exists: true });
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
  const connected = !!info?.exists;

  return (
    <section className="acct-card mcp-card">
      <div className="mcp-head">
        <span className="mcp-icon"><Icon>smart_toy</Icon></span>
        <div>
          <div className="mcp-title">
            <strong>{t("mcp.title")}</strong>
            {connected && !key ? <em className="mcp-badge">{t("mcp.connected")}</em> : null}
          </div>
          <span>{t("mcp.about")}</span>
        </div>
      </div>

      {key ? (
        <>
          <CopyField label={t("mcp.link")} value={link} onCopy={onCopy} copyLabel={t("mcp.copy")} />
          <p className="mcp-note">{t("mcp.howTo")}</p>
          <details className="mcp-more">
            <summary>{t("mcp.claudeCode")}</summary>
            <CopyField value={command} onCopy={onCopy} copyLabel={t("mcp.copy")} />
          </details>
          <p className="mcp-note mcp-warning"><Icon>lock</Icon>{t("mcp.keepSecret")}</p>
        </>
      ) : connected ? (
        <p className="mcp-note">{t("mcp.exists")}</p>
      ) : null}

      {error ? <p className="mcp-note mcp-error" role="alert">{error}</p> : null}

      <div className="mcp-actions">
        {!connected ? (
          <button type="button" className="acct-primary" disabled={busy || !info} onClick={create}>
            <Icon>link</Icon>
            {t("mcp.create")}
          </button>
        ) : (
          <>
            <button type="button" className="acct-quiet" disabled={busy} onClick={create}>
              <Icon>refresh</Icon>
              {t("mcp.recreate")}
            </button>
            <button type="button" className="acct-quiet danger" disabled={busy} onClick={revoke}>
              <Icon>link_off</Icon>
              {t("mcp.revoke")}
            </button>
          </>
        )}
      </div>
    </section>
  );
}

function CopyField({ label, value, onCopy, copyLabel }) {
  return (
    <label className="mcp-field">
      {label ? <span>{label}</span> : null}
      <div className="mcp-copy-row">
        <input type="text" readOnly value={value} onFocus={event => event.target.select()} />
        <button type="button" onClick={() => onCopy(value)}>
          <Icon>content_copy</Icon>
          {copyLabel}
        </button>
      </div>
    </label>
  );
}
