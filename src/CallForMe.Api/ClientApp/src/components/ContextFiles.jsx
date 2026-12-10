import { useRef, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { apiClient } from "../api/client.js";
import { useI18n } from "../i18n/I18nContext.jsx";

export const CONTEXT_MAX_CHARS = 15000;
const MAX_FILE_BYTES = 10 * 1024 * 1024;
const ACCEPT = ".pdf,.txt,.md,.csv,.json,.log";

// The text the call carries from the attached files, each under its name.
export function contextText(files) {
  const text = files
    .filter(file => file.status === "ready")
    .map(file => `### ${file.name}\n${file.text}`)
    .join("\n\n");
  return text.slice(0, CONTEXT_MAX_CHARS);
}

// A drop area under the call's goal: documents the assistant can consult during the call
// (a letter from the office, a contract, a list of questions). Files are read to text on the server.
// Reading needs an account, so a guest sees the panel with a note to sign in instead of a picker
// that would fail on every file.
export function ContextFiles({ files, onChange, guest = false }) {
  const { t } = useI18n();
  const inputRef = useRef(null);
  const [dragging, setDragging] = useState(false);
  const filesRef = useRef(files);
  filesRef.current = files;

  const set = next => {
    filesRef.current = next;
    onChange(next);
  };
  const patch = (id, values) => set(filesRef.current.map(file => (file.id === id ? { ...file, ...values } : file)));

  async function add(list) {
    if (guest) return;
    const picked = [...list].slice(0, 5);
    const entries = picked.map(file => ({ id: `${Date.now()}-${Math.random()}`, name: file.name, size: file.size, status: "loading", text: "" }));
    set([...filesRef.current, ...entries]);

    await Promise.all(picked.map(async (file, index) => {
      const id = entries[index].id;
      if (file.size > MAX_FILE_BYTES) {
        patch(id, { status: "error", error: t("newCall.contextTooBig") });
        return;
      }
      try {
        const result = await apiClient.readContextFile(file);
        patch(id, { status: "ready", text: result.text, truncated: result.truncated });
      } catch (error) {
        const code = error.problem?.detail;
        patch(id, {
          status: "error",
          // 401: the session ended while the form was open; the file itself is fine.
          error: error.status === 401 ? t("newCall.contextSignIn")
            : code === "no_text" ? t("newCall.contextNoText")
            : code === "unsupported" ? t("newCall.contextUnsupported")
            : code === "too_large" ? t("newCall.contextTooBig")
            : t("newCall.contextError")
        });
      }
    }));
  }

  const used = contextText(files).length;
  const full = used >= CONTEXT_MAX_CHARS;

  return (
    <div className="context-files">
      <div
        className={`context-drop${dragging ? " dragging" : ""}`}
        role="button"
        tabIndex={0}
        aria-disabled={guest || undefined}
        onClick={() => { if (!guest) inputRef.current?.click(); }}
        onKeyDown={event => {
          if (event.key === "Enter" || event.key === " ") {
            event.preventDefault();
            if (!guest) inputRef.current?.click();
          }
        }}
        onDragOver={event => {
          event.preventDefault();
          setDragging(true);
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={event => {
          event.preventDefault();
          setDragging(false);
          if (event.dataTransfer.files?.length) add(event.dataTransfer.files);
        }}
      >
        <Icon>attach_file</Icon>
        <span>
          <strong>{t("newCall.contextTitle")}</strong>
          <small>{guest ? t("newCall.contextSignIn") : t("newCall.contextHint")}</small>
        </span>
        <input
          ref={inputRef}
          type="file"
          accept={ACCEPT}
          multiple
          hidden
          onChange={event => {
            if (event.target.files?.length) add(event.target.files);
            event.target.value = "";
          }}
        />
      </div>

      {files.length ? (
        <ul className="context-list">
          {files.map(file => (
            <li key={file.id} className={`context-file ${file.status}`}>
              <Icon>{file.status === "error" ? "error" : file.name.toLowerCase().endsWith(".pdf") ? "picture_as_pdf" : "description"}</Icon>
              <span className="context-file-name">
                {file.name}
                <small>
                  {file.status === "loading" ? t("newCall.contextReading")
                    : file.status === "error" ? file.error
                    : file.truncated ? t("newCall.contextTruncated")
                    : t("newCall.contextReady", { chars: file.text.length.toLocaleString() })}
                </small>
              </span>
              {file.status === "loading" ? <span className="voice-spinner" aria-hidden="true" /> : null}
              <button
                type="button"
                className="icon-button"
                aria-label={`${t("newCall.contextRemove")}: ${file.name}`}
                onClick={() => set(filesRef.current.filter(item => item.id !== file.id))}
              >
                <Icon>close</Icon>
              </button>
            </li>
          ))}
        </ul>
      ) : null}
      {full ? <p className="context-limit">{t("newCall.contextLimit")}</p> : null}
    </div>
  );
}
