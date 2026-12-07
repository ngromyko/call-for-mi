// Writes every template in every language for every project (or one: `npm run preview -- callforme`)
// to preview/<project>/<template>.<lang>.html, plus an index.html that links them all.
import { mkdirSync, writeFileSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { loadProjects } from "../src/projects.js";
import { renderEmail, TEMPLATES, escapeHtml } from "../src/render.js";
import { LANGUAGES } from "../src/copy.js";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const outDir = join(root, "preview");
const only = process.argv[2];

// The sending app formats numbers and names in the user's language; these stand in for it.
const SAMPLE_DATA = {
  en: { name: "Alex", balance: "1.20 credits", minutes: "3 minutes" },
  ru: { name: "Ольга", balance: "1,20 кредита", minutes: "3 минуты" },
  uk: { name: "Олена", balance: "1,20 кредиту", minutes: "3 хвилини" },
  pl: { name: "Kasia", balance: "1,20 kredytu", minutes: "3 minuty" },
  es: { name: "Lucía", balance: "1,20 créditos", minutes: "3 minutos" },
  de: { name: "Jonas", balance: "1,20 Credits", minutes: "3 Minuten" }
};

const index = [];
for (const project of loadProjects().values()) {
  if (only && project.id !== only) continue;
  const dir = join(outDir, project.id);
  mkdirSync(dir, { recursive: true });
  for (const template of Object.keys(TEMPLATES)) {
    for (const language of LANGUAGES) {
      const mail = renderEmail(project, template, {
        language,
        data: SAMPLE_DATA[language],
        unsubscribeUrl: `${project.siteUrl}/unsubscribe-preview`
      });
      const file = `${template}.${language}.html`;
      writeFileSync(join(dir, file), mail.html);
      writeFileSync(join(dir, `${template}.${language}.txt`), `Subject: ${mail.subject}\n\n${mail.text}\n`);
      index.push({ href: `${project.id}/${file}`, label: `${project.id} / ${template} / ${language}`, subject: mail.subject });
    }
  }
}

writeFileSync(join(outDir, "index.html"), `<!DOCTYPE html><html><head><meta charset="utf-8"><title>Mail previews</title>
<style>body{font-family:system-ui,sans-serif;margin:32px}li{margin:6px 0}span{color:#666}</style></head><body>
<h1>Mail previews</h1><ul>
${index.map(item => `<li><a href="${item.href}">${escapeHtml(item.label)}</a> <span>${escapeHtml(item.subject)}</span></li>`).join("\n")}
</ul></body></html>\n`);

console.log(`Wrote ${index.length} previews to ${outDir}`);
