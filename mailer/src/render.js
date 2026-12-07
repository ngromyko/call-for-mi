import { COMMON, LANGUAGES, TEMPLATE_COPY } from "./copy.js";

// Every template the service can send. "transactional: false" mails carry an unsubscribe link and
// List-Unsubscribe headers, and are not sent to an address that unsubscribed from the project.
export const TEMPLATES = {
  welcome: { transactional: false, build: buildWelcome },
  "low-balance": { transactional: false, build: buildLowBalance }
};

export class RenderError extends Error {}

export function normalizeLanguage(language, project) {
  const short = String(language || "").trim().slice(0, 2).toLowerCase();
  if (LANGUAGES.includes(short)) return short;
  const fallback = project?.defaultLanguage;
  return LANGUAGES.includes(fallback) ? fallback : "en";
}

/**
 * Renders one mail. Returns { subject, html, text, language, transactional }.
 * unsubscribeUrl is required for non-transactional templates (the server builds it; the preview uses a sample).
 */
export function renderEmail(project, templateName, { language, data = {}, unsubscribeUrl } = {}) {
  const template = TEMPLATES[templateName];
  if (!template) throw new RenderError(`Unknown template "${templateName}".`);
  if (!template.transactional && !unsubscribeUrl) throw new RenderError("This template needs an unsubscribe link.");

  const lang = normalizeLanguage(language, project);
  const copy = {
    ...COMMON[lang],
    ...TEMPLATE_COPY[templateName][lang],
    ...(project.copy?.[templateName]?.[lang] ?? {})
  };
  const vars = { ...stringValues(data), brand: project.brand.name };
  const parts = template.build({ project, copy, data, vars });

  const footer = {
    reason: fill(copy.footerReason, vars),
    unsubscribeLabel: copy.unsubscribe,
    unsubscribeUrl: template.transactional ? null : unsubscribeUrl,
    buttonFallback: copy.buttonFallback
  };

  return {
    subject: fill(copy.subject, vars),
    html: layoutHtml(project, lang, parts, footer),
    text: layoutText(project, parts, footer),
    language: lang,
    transactional: template.transactional
  };
}

function buildWelcome({ project, copy, data, vars }) {
  const links = project.links ?? {};
  const secondaryUrl = data.secondaryUrl || links.connectAi;
  return {
    preheader: fill(copy.preheader, vars),
    tagline: copy.tagline ? fill(copy.tagline, vars) : "",
    heading: fill(vars.name ? copy.heading : copy.headingNoName, vars),
    paragraphs: [fill(copy.intro, vars)],
    steps: (copy.steps ?? []).map(step => fill(step, vars)),
    primary: { label: fill(copy.primaryLabel, vars), url: data.primaryUrl || links.makeCall || project.siteUrl },
    secondary: copy.secondaryLabel && secondaryUrl
      ? {
          title: fill(copy.secondaryTitle ?? "", vars),
          note: fill(copy.secondaryNote ?? "", vars),
          label: fill(copy.secondaryLabel, vars),
          url: secondaryUrl
        }
      : null
  };
}

function buildLowBalance({ project, copy, data, vars }) {
  if (!vars.balance) throw new RenderError('low-balance needs data.balance, e.g. "2.40 credits".');
  const paragraphs = [fill(copy.body, vars)];
  if (vars.minutes && copy.detail) paragraphs.push(fill(copy.detail, vars));
  return {
    preheader: fill(copy.preheader, vars),
    tagline: "",
    heading: fill(copy.heading, vars),
    paragraphs,
    steps: [],
    primary: { label: fill(copy.primaryLabel, vars), url: data.primaryUrl || project.links?.topUp || project.siteUrl },
    secondary: null
  };
}

// ---- Helpers --------------------------------------------------------------------------------

function stringValues(data) {
  const out = {};
  for (const [key, value] of Object.entries(data ?? {})) {
    if (value === null || value === undefined) continue;
    if (typeof value === "string" || typeof value === "number") out[key] = String(value).trim();
  }
  return out;
}

export function fill(template, vars) {
  return String(template ?? "").replace(/\{(\w+)\}/g, (_, key) => vars[key] ?? "");
}

export function escapeHtml(value) {
  return String(value ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

// Only http(s) links go into an href; anything else becomes the site address.
function safeUrl(url, project) {
  try {
    const parsed = new URL(url);
    if (parsed.protocol === "https:" || parsed.protocol === "http:") return parsed.toString();
  } catch {
    // fall through
  }
  return project.siteUrl;
}

const FONT = "-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";

// Table layout with inline styles: what Gmail, Outlook (Word engine) and phone mail apps all render.
function layoutHtml(project, lang, parts, footer) {
  const b = project.brand;
  const e = escapeHtml;
  const primaryUrl = safeUrl(parts.primary.url, project);
  const siteUrl = safeUrl(project.siteUrl, project);

  const paragraphs = parts.paragraphs
    .map(p => `<p style="margin:0 0 16px 0;font-family:${FONT};font-size:16px;line-height:24px;color:${b.text};">${e(p)}</p>`)
    .join("\n");

  const steps = parts.steps.length
    ? `<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:8px 0 24px 0;">
${parts.steps.map((step, i) => `<tr>
<td width="36" valign="top" style="padding:0 0 12px 0;">
<table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr><td width="28" height="28" align="center" valign="middle" bgcolor="${b.accentSoft}" style="width:28px;height:28px;border-radius:14px;background-color:${b.accentSoft};font-family:${FONT};font-size:14px;line-height:28px;font-weight:700;color:${b.accent};">${i + 1}</td></tr></table>
</td>
<td valign="top" style="padding:4px 0 12px 8px;font-family:${FONT};font-size:15px;line-height:22px;color:${b.text};">${e(step)}</td>
</tr>`).join("\n")}
</table>`
    : "";

  const secondary = parts.secondary
    ? `<tr><td style="padding:0 40px 32px 40px;" class="px">
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="${b.accentSoft}" style="background-color:${b.accentSoft};border-radius:12px;">
<tr><td style="padding:20px 24px;">
${parts.secondary.title ? `<p style="margin:0 0 6px 0;font-family:${FONT};font-size:16px;line-height:22px;font-weight:700;color:${b.text};">${e(parts.secondary.title)}</p>` : ""}
${parts.secondary.note ? `<p style="margin:0 0 16px 0;font-family:${FONT};font-size:14px;line-height:21px;color:${b.muted};">${e(parts.secondary.note)}</p>` : ""}
${button(parts.secondary.label, safeUrl(parts.secondary.url, project), { bg: b.surface, color: b.accent, border: b.accent })}
</td></tr>
</table>
</td></tr>`
    : "";

  const unsubscribe = footer.unsubscribeUrl
    ? `<br><a href="${e(footer.unsubscribeUrl)}" style="color:${b.muted};text-decoration:underline;">${e(footer.unsubscribeLabel)}</a>`
    : "";

  return `<!DOCTYPE html>
<html lang="${lang}" xmlns="http://www.w3.org/1999/xhtml" xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="X-UA-Compatible" content="IE=edge">
<meta name="color-scheme" content="light">
<meta name="supported-color-schemes" content="light">
<title>${e(parts.heading)}</title>
<!--[if mso]><noscript><xml><o:OfficeDocumentSettings><o:PixelsPerInch>96</o:PixelsPerInch></o:OfficeDocumentSettings></xml></noscript><![endif]-->
<style>
  body { margin:0; padding:0; -webkit-text-size-adjust:100%; -ms-text-size-adjust:100%; }
  table, td { mso-table-lspace:0pt; mso-table-rspace:0pt; }
  img { border:0; outline:none; text-decoration:none; -ms-interpolation-mode:bicubic; }
  a[x-apple-data-detectors] { color:inherit !important; text-decoration:none !important; }
  @media only screen and (max-width:600px) {
    .container { width:100% !important; }
    .px { padding-left:24px !important; padding-right:24px !important; }
    .h1 { font-size:24px !important; line-height:30px !important; }
  }
</style>
</head>
<body style="margin:0;padding:0;background-color:${b.background};">
<div style="display:none;max-height:0;overflow:hidden;mso-hide:all;font-size:1px;line-height:1px;color:${b.background};opacity:0;">${e(parts.preheader)}&#8199;&#65279;&#847;&#8199;&#65279;&#847;&#8199;&#65279;&#847;&#8199;&#65279;&#847;&#8199;&#65279;&#847;&#8199;&#65279;&#847;</div>
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="${b.background}" style="background-color:${b.background};">
<tr><td align="center" style="padding:32px 12px;">
<!--[if mso]><table role="presentation" width="600" cellpadding="0" cellspacing="0" border="0"><tr><td><![endif]-->
<table role="presentation" class="container" width="600" cellpadding="0" cellspacing="0" border="0" style="width:600px;max-width:600px;">

<tr><td align="left" style="padding:0 8px 20px 8px;">
<table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
<td valign="middle" style="padding-right:12px;"><a href="${e(siteUrl)}"><img src="${e(b.logoUrl)}" width="44" height="44" alt="${e(b.name)}" style="display:block;width:44px;height:44px;border-radius:12px;"></a></td>
<td valign="middle" style="font-family:${FONT};">
<a href="${e(siteUrl)}" style="font-size:20px;line-height:24px;font-weight:800;color:${b.text};text-decoration:none;">${e(b.name)}</a>
${parts.tagline ? `<div style="font-size:13px;line-height:18px;color:${b.muted};">${e(parts.tagline)}</div>` : ""}
</td>
</tr></table>
</td></tr>

<tr><td bgcolor="${b.surface}" style="background-color:${b.surface};border:1px solid ${b.line};border-radius:16px;">
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
<tr><td height="6" bgcolor="${b.accent}" style="height:6px;line-height:6px;font-size:6px;background-color:${b.accent};border-radius:16px 16px 0 0;">&nbsp;</td></tr>
<tr><td style="padding:36px 40px 8px 40px;" class="px">
<h1 class="h1" style="margin:0 0 16px 0;font-family:${FONT};font-size:28px;line-height:34px;font-weight:800;color:${b.text};">${e(parts.heading)}</h1>
${paragraphs}
${steps}
${button(parts.primary.label, primaryUrl, { bg: b.accent, color: b.accentText, border: b.accent })}
<p style="margin:16px 0 28px 0;font-family:${FONT};font-size:12px;line-height:18px;color:${b.muted};">${e(footer.buttonFallback)}<br><a href="${e(primaryUrl)}" style="color:${b.accent};word-break:break-all;">${e(primaryUrl)}</a></p>
</td></tr>
${secondary}
</table>
</td></tr>

<tr><td align="center" style="padding:24px 16px 0 16px;font-family:${FONT};font-size:12px;line-height:18px;color:${b.muted};">
${e(footer.reason)}${unsubscribe}<br>
<a href="${e(siteUrl)}" style="color:${b.muted};text-decoration:none;">${e(new URL(siteUrl).host)}</a>
</td></tr>

</table>
<!--[if mso]></td></tr></table><![endif]-->
</td></tr>
</table>
</body>
</html>
`;
}

// A "bulletproof" button: a link inside a coloured cell, so Outlook still shows a clickable box.
function button(label, url, { bg, color, border }) {
  const e = escapeHtml;
  return `<table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
<td align="center" bgcolor="${bg}" style="border-radius:10px;background-color:${bg};border:2px solid ${border};">
<a href="${e(url)}" target="_blank" style="display:inline-block;padding:13px 26px;font-family:${FONT};font-size:16px;line-height:20px;font-weight:700;color:${color};text-decoration:none;border-radius:10px;">${e(label)}</a>
</td></tr></table>`;
}

function layoutText(project, parts, footer) {
  const lines = [project.brand.name + (parts.tagline ? ` - ${parts.tagline}` : ""), "", parts.heading, ""];
  for (const p of parts.paragraphs) lines.push(p, "");
  parts.steps.forEach((step, i) => lines.push(`${i + 1}. ${step}`));
  if (parts.steps.length) lines.push("");
  lines.push(`${parts.primary.label}: ${safeUrl(parts.primary.url, project)}`, "");
  if (parts.secondary) {
    if (parts.secondary.title) lines.push(parts.secondary.title);
    if (parts.secondary.note) lines.push(parts.secondary.note);
    lines.push(`${parts.secondary.label}: ${safeUrl(parts.secondary.url, project)}`, "");
  }
  lines.push("--", footer.reason);
  if (footer.unsubscribeUrl) lines.push(`${footer.unsubscribeLabel}: ${footer.unsubscribeUrl}`);
  lines.push(project.siteUrl);
  return lines.join("\n");
}
