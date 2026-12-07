import { createServer } from "node:http";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { loadProjects, findProjectByKey } from "./projects.js";
import { createProvider } from "./providers.js";
import { renderEmail, normalizeLanguage, escapeHtml, fill, RenderError } from "./render.js";
import { SuppressionList, unsubscribeUrl, verifyUnsubscribe, normalizeEmail } from "./unsubscribe.js";
import { UNSUBSCRIBE_PAGE } from "./copy.js";

const MAX_BODY = 64 * 1024;
const EMAIL = /^[^\s@<>"]+@[^\s@<>"]+\.[^\s@<>"]+$/;

/**
 * Builds the request handler. Everything it needs comes in, so tests can run it without a network.
 * options: { projects, provider, suppressions, publicUrl, secret, env, log }
 */
export function createApp({ projects, provider, suppressions, publicUrl, secret, env = process.env, log = console }) {
  if (!secret || secret.length < 16) throw new Error("MAILER_SECRET must be at least 16 characters (it signs unsubscribe links).");
  if (!publicUrl) throw new Error("MAILER_PUBLIC_URL is not set (the address unsubscribe links point to).");

  async function handle(req, res) {
    const url = new URL(req.url, "http://localhost");
    if (req.method === "GET" && url.pathname === "/health") {
      return json(res, 200, { ok: true, provider: provider.name, projects: [...projects.keys()] });
    }
    if (url.pathname === "/unsubscribe") return unsubscribe(req, res, url);
    if (req.method === "POST" && (url.pathname === "/send" || url.pathname === "/render")) {
      return sendOrRender(req, res, url.pathname === "/render");
    }
    return json(res, 404, { error: "Not found" });
  }

  async function sendOrRender(req, res, renderOnly) {
    const token = (req.headers.authorization ?? "").replace(/^Bearer\s+/i, "");
    const project = findProjectByKey(projects, token, env);
    if (!project) return json(res, 401, { error: "Unknown project key." });

    let body;
    try {
      body = JSON.parse(await readBody(req));
    } catch {
      return json(res, 400, { error: "The body must be JSON." });
    }

    const to = normalizeEmail(body.to);
    if (!EMAIL.test(to) || to.length > 254) return json(res, 400, { error: '"to" must be an email address.' });

    let mail;
    try {
      mail = renderEmail(project, String(body.template ?? ""), {
        language: body.language,
        data: body.data ?? {},
        unsubscribeUrl: unsubscribeUrl(publicUrl, secret, project.id, to) + `&l=${normalizeLanguage(body.language, project)}`
      });
    } catch (error) {
      if (error instanceof RenderError) return json(res, 400, { error: error.message });
      throw error;
    }

    if (renderOnly) return json(res, 200, { subject: mail.subject, html: mail.html, text: mail.text, language: mail.language });

    if (!mail.transactional && suppressions.has(project.id, to)) {
      log.info?.(`[${project.id}] ${body.template} to ${maskEmail(to)} skipped: unsubscribed`);
      return json(res, 200, { sent: false, reason: "unsubscribed" });
    }

    const headers = {};
    if (!mail.transactional) {
      const link = unsubscribeUrl(publicUrl, secret, project.id, to);
      headers["List-Unsubscribe"] = `<${link}>`;
      headers["List-Unsubscribe-Post"] = "List-Unsubscribe=One-Click";
    }

    try {
      const result = await provider.send({
        from: project.from,
        to,
        replyTo: project.replyTo,
        subject: mail.subject,
        html: mail.html,
        text: mail.text,
        headers,
        idempotencyKey: body.idempotencyKey ? `${project.id}:${String(body.idempotencyKey).slice(0, 200)}` : undefined
      });
      log.info?.(`[${project.id}] ${body.template}/${mail.language} to ${maskEmail(to)} sent (${result.id})`);
      return json(res, 200, { sent: true, id: result.id });
    } catch (error) {
      log.error?.(`[${project.id}] ${body.template} to ${maskEmail(to)} failed: ${error.message}`);
      return json(res, 502, { error: "The mail provider refused the message.", detail: error.message });
    }
  }

  async function unsubscribe(req, res, url) {
    const lang = normalizeLanguage(url.searchParams.get("l"));
    const words = UNSUBSCRIBE_PAGE[lang];
    const link = verifyUnsubscribe(secret, url.searchParams);
    const project = link && projects.get(link.projectId);
    if (!project) return page(res, 400, lang, words.title, `<p>${escapeHtml(words.invalid)}</p>`);

    const vars = { brand: project.brand.name, email: link.email };
    if (req.method === "POST") {
      suppressions.add(project.id, link.email);
      log.info?.(`[${project.id}] ${maskEmail(link.email)} unsubscribed`);
      return page(res, 200, lang, words.title, `<p>${escapeHtml(fill(words.done, vars))}</p>`, project);
    }
    if (req.method !== "GET") return json(res, 405, { error: "Method not allowed" });

    return page(res, 200, lang, words.title, `<p>${escapeHtml(fill(words.question, vars))}</p>
<form method="post"><button type="submit" style="background:${project.brand.accent};color:${project.brand.accentText}">${escapeHtml(words.button)}</button></form>`, project);
  }

  return handle;
}

function page(res, status, lang, title, content, project) {
  const brand = project ? `<p class="brand">${escapeHtml(project.brand.name)}</p>` : "";
  res.writeHead(status, { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store" });
  res.end(`<!DOCTYPE html><html lang="${lang}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><meta name="robots" content="noindex"><title>${escapeHtml(title)}</title>
<style>body{font-family:-apple-system,'Segoe UI',Roboto,Arial,sans-serif;background:#f4f2f9;color:#1c1828;margin:0;padding:48px 16px}main{max-width:440px;margin:0 auto;background:#fff;border-radius:16px;padding:32px;border:1px solid #e0dbec}.brand{font-weight:800;margin:0 0 12px}p{line-height:1.5}button{border:0;border-radius:10px;padding:12px 22px;font-size:16px;font-weight:700;cursor:pointer}</style>
</head><body><main>${brand}<h1>${escapeHtml(title)}</h1>${content}</main></body></html>`);
}

function json(res, status, body) {
  res.writeHead(status, { "Content-Type": "application/json; charset=utf-8" });
  res.end(JSON.stringify(body));
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    let size = 0;
    const chunks = [];
    req.on("data", chunk => {
      size += chunk.length;
      if (size > MAX_BODY) {
        reject(new Error("Body too large"));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on("end", () => resolve(Buffer.concat(chunks).toString("utf8")));
    req.on("error", reject);
  });
}

// Logs never carry a full address.
function maskEmail(email) {
  const [user, domain] = email.split("@");
  return `${user.slice(0, 2)}***@${domain}`;
}

// `npm start`
if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const env = process.env;
  const dataDir = env.MAILER_DATA_DIR || "data";
  const handler = createApp({
    projects: loadProjects(),
    provider: createProvider(env),
    suppressions: new SuppressionList(join(dataDir, "suppressions.json")),
    publicUrl: env.MAILER_PUBLIC_URL,
    secret: env.MAILER_SECRET,
    env
  });
  const port = Number(env.PORT || 8787);
  const host = env.HOST || "127.0.0.1";
  createServer((req, res) => handler(req, res).catch(error => {
    console.error(error);
    if (!res.headersSent) json(res, 500, { error: "Internal error" });
  })).listen(port, host, () => console.log(`mailer listening on http://${host}:${port}`));
}
