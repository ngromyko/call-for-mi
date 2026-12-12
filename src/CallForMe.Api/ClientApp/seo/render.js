// Renders the static, crawler-visible pages from seo/content.js.
// Used by vite.config.js at build time; output is plain HTML without JS.
import {
  home,
  homeModes,
  homePaths,
  homeSteps,
  languages,
  pagePath,
  ui,
  useCaseSlugs,
  useCases
} from "./content.js";
import { articles, articleSlugs } from "./articles.js";
import { countryPage, countrySlugs } from "./countries.js";
import { usLang, usUi, usUseCaseSlugs, usUseCases } from "./us.js";

// "/" is the landing page for a new visitor: these pages lead straight to the call form, or to the app.
const appPath = "/?action=new-call";
const appHomePath = "/?app=1";
// One social preview per language; the Russian one keeps the original file name.
const ogImagePaths = {
  ru: "/og-preview.png?v=20261209",
  uk: "/og-preview-uk.png?v=20261209",
  en: "/og-preview-en.png?v=20261209"
};

export function escapeHtml(value) {
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll('"', "&quot;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;");
}

const e = escapeHtml;

function jsonLd(data) {
  // "<" is escaped so the JSON can never close the script element.
  return `<script type="application/ld+json">${JSON.stringify(data).replaceAll("<", "\\u003c")}</script>`;
}

function alternateLinks(siteUrl, slug, onlyLang) {
  // A page in one language only points at itself.
  if (onlyLang) {
    const href = e(siteUrl + pagePath(onlyLang, slug));
    return [`<link rel="alternate" hreflang="${onlyLang}" href="${href}">`, `<link rel="alternate" hreflang="x-default" href="${href}">`].join("\n  ");
  }
  const links = languages.map(lang =>
    `<link rel="alternate" hreflang="${lang}" href="${e(siteUrl + pagePath(lang, slug))}">`);
  links.push(`<link rel="alternate" hreflang="x-default" href="${e(siteUrl + pagePath("ru", slug))}">`);
  return links.join("\n  ");
}

function list(items) {
  return `<ul>${items.map(item => `<li>${e(item)}</li>`).join("")}</ul>`;
}

function faqSection(lang, faq) {
  return `<section class="seo-section" id="faq">
      <h2>${e(ui[lang].faqTitle)}</h2>
      ${faq.map(([q, a]) => `<details open><summary>${e(q)}</summary><p>${e(a)}</p></details>`).join("\n      ")}
    </section>`;
}

function faqJsonLd(faq) {
  return {
    "@context": "https://schema.org",
    "@type": "FAQPage",
    mainEntity: faq.map(([q, a]) => ({
      "@type": "Question",
      name: q,
      acceptedAnswer: { "@type": "Answer", text: a }
    }))
  };
}

function stepsSection(lang, title) {
  return `<section class="seo-section" id="how">
      <h2>${e(title)}</h2>
      <ol class="seo-steps">
        ${homeSteps[lang].map(([t, d]) => `<li><h3>${e(t)}</h3><p>${e(d)}</p></li>`).join("\n        ")}
      </ol>
    </section>`;
}

function modesSection(lang, title) {
  return `<section class="seo-section" id="modes">
      <h2>${e(title)}</h2>
      <div class="seo-grid">
        ${homeModes[lang].map(([t, d]) => `<article class="seo-card"><h3>${e(t)}</h3><p>${e(d)}</p></article>`).join("\n        ")}
      </div>
    </section>`;
}

function useCaseCards(lang, exceptSlug) {
  return `<div class="seo-grid">
        ${useCaseSlugs.filter(slug => slug !== exceptSlug).map(slug => {
          const page = useCases[slug][lang];
          return `<a class="seo-card seo-card-link" href="${e(pagePath(lang, slug))}"><h3>${e(page.linkText)}</h3><p>${e(page.short)}</p></a>`;
        }).join("\n        ")}
      </div>`;
}

function countryCards(lang, exceptSlug) {
  return `<div class="seo-grid">
        ${countrySlugs.filter(slug => slug !== exceptSlug).map(slug => {
          const page = countryPage(slug, lang);
          return `<a class="seo-card seo-card-link" href="${e(pagePath(lang, slug))}"><h3>${e(page.linkText)}</h3><p>${e(page.short)}</p></a>`;
        }).join("\n        ")}
      </div>`;
}

function articleCards(lang, exceptSlug) {
  return `<div class="seo-grid">
        ${articleSlugs.filter(slug => slug !== exceptSlug).map(slug => {
          const page = articles[slug][lang];
          return `<a class="seo-card seo-card-link" href="${e(pagePath(lang, slug))}"><h3>${e(page.linkText)}</h3><p>${e(page.short)}</p></a>`;
        }).join("\n        ")}
      </div>`;
}

// The English-only pages for the US.
function usUseCaseCards(exceptSlug) {
  return `<div class="seo-grid">
        ${usUseCaseSlugs.filter(slug => slug !== exceptSlug).map(slug => {
          const page = usUseCases[slug];
          return `<a class="seo-card seo-card-link" href="${e(pagePath(usLang, slug))}"><h3>${e(page.linkText)}</h3><p>${e(page.short)}</p></a>`;
        }).join("\n        ")}
      </div>`;
}

function ctaBlock(lang) {
  const t = ui[lang];
  return `<section class="seo-cta">
      <h2>${e(t.ctaTitle)}</h2>
      <p>${e(t.ctaText)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>`;
}

function header(lang, slug, onlyLang) {
  const t = ui[lang];
  // A page with no translations leads to the home page of the other languages.
  const switcher = languages.map(code => code === lang
    ? `<span aria-current="true">${e(code.toUpperCase())}</span>`
    : `<a href="${e(onlyLang ? homePaths[code] : pagePath(code, slug))}" hreflang="${code}" lang="${code}" title="${e(ui[code].langName)}">${e(code.toUpperCase())}</a>`).join("");
  return `<header class="seo-header">
    <a class="seo-brand" href="${e(homePaths[lang])}"><img src="/icon-192.png?v=3" alt="" width="28" height="28">CallForMe</a>
    <nav class="seo-langs" aria-label="${e(t.languagesLabel)}">${switcher}</nav>
    <a class="seo-button seo-button-small" href="${appHomePath}">${e(t.openApp)}</a>
  </header>`;
}

/** The same links for the landing page's dark footer: one block per language, only the Russian one shown at first. */
export function renderLandingLinks() {
  const row = (title, links) => `<div><h2>${e(title)}</h2><ul>${links.join("")}</ul></div>`;
  return languages.map(lang => {
    const t = ui[lang];
    return `<nav class="more" data-more="${lang}" lang="${lang}" aria-label="${e(t.useCasesTitle)}"${lang === "ru" ? "" : " hidden"}><div class="wrap">
  ${row(t.useCasesTitle, useCaseSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(useCases[slug][lang].linkText)}</a></li>`))}
  ${row(t.countriesTitle, countrySlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(countryPage(slug, lang).linkText)}</a></li>`))}
  ${row(t.guidesTitle, articleSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(articles[slug][lang].linkText)}</a></li>`))}
  ${lang === usLang ? row(usUi.sectionTitle, usUseCaseSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(usUseCases[slug].linkText)}</a></li>`)) : ""}
</div></nav>`;
  }).join("\n");
}

function footer(lang) {
  const t = ui[lang];
  return `<footer class="seo-footer">
    <nav aria-label="${e(t.useCasesTitle)}">
      <a href="${e(homePaths[lang])}">${e(t.home)}</a>
      ${useCaseSlugs.map(slug => `<a href="${e(pagePath(lang, slug))}">${e(useCases[slug][lang].linkText)}</a>`).join("\n      ")}
    </nav>
    <nav aria-label="${e(t.countriesTitle)}">
      ${countrySlugs.map(slug => `<a href="${e(pagePath(lang, slug))}">${e(countryPage(slug, lang).linkText)}</a>`).join("\n      ")}
    </nav>
    <nav aria-label="${e(t.guidesTitle)}">
      ${articleSlugs.map(slug => `<a href="${e(pagePath(lang, slug))}">${e(articles[slug][lang].linkText)}</a>`).join("\n      ")}
    </nav>
    ${lang === usLang ? `<nav aria-label="${e(usUi.sectionTitle)}">
      ${usUseCaseSlugs.map(slug => `<a href="${e(pagePath(lang, slug))}">${e(usUseCases[slug].linkText)}</a>`).join("\n      ")}
    </nav>` : ""}
    <nav aria-label="${e(t.languagesLabel)}">
      ${languages.map(code => `<a href="${e(homePaths[code])}" hreflang="${code}" lang="${code}">${e(ui[code].langName)}</a>`).join("\n      ")}
    </nav>
    <p>${e(t.footer)}</p>
  </footer>`;
}

// Main landing content. Used both for the static /en/ and /uk/ pages and,
// for Russian, prerendered into #root of the SPA index.html.
export function renderHomeMain(lang) {
  const h = home[lang];
  const t = ui[lang];
  return `<main class="seo-main">
    <section class="seo-hero">
      <h1>${e(h.h1)}</h1>
      <p class="seo-lead">${e(h.lead)}</p>
      <p>${e(h.audience)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    ${stepsSection(lang, h.stepsTitle)}
    ${modesSection(lang, h.modesTitle)}
    <section class="seo-section" id="use-cases">
      <h2>${e(t.useCasesTitle)}</h2>
      ${useCaseCards(lang)}
    </section>
    ${lang === usLang ? `<section class="seo-section" id="us">
      <h2>${e(usUi.sectionTitle)}</h2>
      <p>${e(usUi.sectionLead)}</p>
      ${usUseCaseCards()}
    </section>` : ""}
    <section class="seo-section" id="countries">
      <h2>${e(t.countriesTitle)}</h2>
      ${countryCards(lang)}
    </section>
    <section class="seo-section" id="guides">
      <h2>${e(t.guidesTitle)}</h2>
      ${articleCards(lang)}
    </section>
    <section class="seo-section">
      <h2>${e(h.featuresTitle)}</h2>
      ${list(h.features)}
    </section>
    <section class="seo-section">
      <h2>${e(h.languagesTitle)}</h2>
      <p>${e(h.languagesText)}</p>
    </section>
    <section class="seo-section" id="pricing">
      <h2>${e(h.pricingTitle)}</h2>
      <p>${e(h.pricing)}</p>
    </section>
    ${faqSection(lang, h.faq)}
    ${ctaBlock(lang)}
  </main>`;
}

export function homeJsonLd(siteUrl, lang) {
  const h = home[lang];
  const url = siteUrl + homePaths[lang];
  return [
    {
      "@context": "https://schema.org",
      "@type": "WebApplication",
      name: "CallForMe",
      url,
      applicationCategory: "CommunicationApplication",
      operatingSystem: "Web",
      browserRequirements: "Requires JavaScript",
      inLanguage: ["ru", "en"],
      description: h.description,
      image: siteUrl + ogImagePaths[lang]
    },
    {
      "@context": "https://schema.org",
      "@type": "WebSite",
      name: "CallForMe",
      url: siteUrl + "/",
      inLanguage: lang
    }
  ];
}

function document({ lang, siteUrl, slug, title, description, body, ld, onlyLang }) {
  const t = ui[lang];
  const url = siteUrl + pagePath(lang, slug);
  return `<!doctype html>
<html lang="${t.htmlLang}">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>${e(title)}</title>
  <meta name="description" content="${e(description)}">
  <meta name="robots" content="index, follow">
  <link rel="canonical" href="${e(url)}">
  ${alternateLinks(siteUrl, slug, onlyLang)}
  <meta name="theme-color" content="#f4f2f9">
  <meta property="og:type" content="website">
  <meta property="og:site_name" content="CallForMe">
  <meta property="og:title" content="${e(title)}">
  <meta property="og:description" content="${e(description)}">
  <meta property="og:locale" content="${t.ogLocale}">
  <meta property="og:url" content="${e(url)}">
  <meta property="og:image" content="${e(siteUrl + ogImagePaths[lang])}">
  <meta property="og:image:type" content="image/png">
  <meta property="og:image:width" content="1200">
  <meta property="og:image:height" content="630">
  <meta name="twitter:card" content="summary_large_image">
  <meta name="twitter:title" content="${e(title)}">
  <meta name="twitter:description" content="${e(description)}">
  <meta name="twitter:image" content="${e(siteUrl + ogImagePaths[lang])}">
  <link rel="icon" href="/favicon.ico?v=3" sizes="48x48">
  <link rel="icon" href="/icon-192.png?v=3" type="image/png" sizes="192x192">
  <link rel="apple-touch-icon" href="/apple-touch-icon.png?v=3">
  <link rel="stylesheet" href="/seo.css?v=4">
  ${ld.map(jsonLd).join("\n  ")}
</head>
<body class="seo-body">
<div class="seo-page">
  ${header(lang, slug, onlyLang)}
  ${body}
  ${footer(lang)}
</div>
</body>
</html>
`;
}

function renderHomePage(siteUrl, lang) {
  const h = home[lang];
  return document({
    lang,
    siteUrl,
    slug: null,
    title: h.title,
    description: h.description,
    body: renderHomeMain(lang),
    ld: [...homeJsonLd(siteUrl, lang), faqJsonLd(h.faq)]
  });
}

function renderUseCasePage(siteUrl, lang, slug) {
  const p = useCases[slug][lang];
  const t = ui[lang];
  const url = siteUrl + pagePath(lang, slug);
  const body = `<nav class="seo-breadcrumbs" aria-label="${e(t.breadcrumbsLabel)}">
    <a href="${e(homePaths[lang])}">CallForMe</a> <span aria-hidden="true">›</span> <span>${e(p.linkText)}</span>
  </nav>
  <main class="seo-main">
    <section class="seo-hero">
      <h1>${e(p.h1)}</h1>
      <p class="seo-lead">${e(p.lead)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(t.tasksTitle)}</h2>
      ${list(p.tasks)}
    </section>
    <section class="seo-section">
      <h2>${e(t.exampleTitle)}</h2>
      <blockquote class="seo-example">${e(p.example)}</blockquote>
    </section>
    ${stepsSection(lang, t.howTitle)}
    ${modesSection(lang, home[lang].modesTitle)}
    <section class="seo-section">
      <h2>${e(t.glossaryTitle)}</h2>
      <p class="seo-muted">${e(t.glossaryNote)}</p>
      <dl class="seo-glossary">
        ${p.glossary.map(([word, meaning]) => `<div><dt lang="pl">${e(word)}</dt><dd>${e(meaning)}</dd></div>`).join("\n        ")}
      </dl>
    </section>
    <section class="seo-section">
      <h2>${e(t.limitsTitle)}</h2>
      ${list(p.limits)}
    </section>
    ${faqSection(lang, p.faq)}
    ${ctaBlock(lang)}
    <section class="seo-section">
      <h2>${e(t.otherUseCases)}</h2>
      ${useCaseCards(lang, slug)}
    </section>
  </main>`;

  return document({
    lang,
    siteUrl,
    slug,
    title: p.title,
    description: p.description,
    body,
    ld: [
      {
        "@context": "https://schema.org",
        "@type": "BreadcrumbList",
        itemListElement: [
          { "@type": "ListItem", position: 1, name: "CallForMe", item: siteUrl + homePaths[lang] },
          { "@type": "ListItem", position: 2, name: p.linkText, item: url }
        ]
      },
      faqJsonLd(p.faq)
    ]
  });
}

function renderCountryPage(siteUrl, lang, slug) {
  const p = countryPage(slug, lang);
  const t = ui[lang];
  const url = siteUrl + pagePath(lang, slug);
  const body = `<nav class="seo-breadcrumbs" aria-label="${e(t.breadcrumbsLabel)}">
    <a href="${e(homePaths[lang])}">CallForMe</a> <span aria-hidden="true">›</span> <span>${e(p.linkText)}</span>
  </nav>
  <main class="seo-main">
    <section class="seo-hero">
      <h1>${e(p.h1)}</h1>
      <p class="seo-lead">${e(p.lead)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(p.placesTitle)}</h2>
      ${list(p.places)}
    </section>
    <section class="seo-section">
      <h2>${e(t.exampleTitle)}</h2>
      <blockquote class="seo-example">${e(p.example)}</blockquote>
    </section>
    ${stepsSection(lang, t.howTitle)}
    ${modesSection(lang, home[lang].modesTitle)}
    <section class="seo-section">
      <h2>${e(t.glossaryTitle)}</h2>
      <p class="seo-muted">${e(p.glossaryNote)}</p>
      <dl class="seo-glossary">
        ${p.glossary.map(([word, meaning]) => `<div><dt lang="${p.langCode}">${e(word)}</dt><dd>${e(meaning)}</dd></div>`).join("\n        ")}
      </dl>
    </section>
    <section class="seo-section">
      <h2>${e(t.limitsTitle)}</h2>
      ${list(p.limits)}
    </section>
    ${faqSection(lang, p.faq)}
    ${ctaBlock(lang)}
    <section class="seo-section">
      <h2>${e(t.useCasesTitle)}</h2>
      ${useCaseCards(lang)}
    </section>
    <section class="seo-section">
      <h2>${e(t.otherCountries)}</h2>
      ${countryCards(lang, slug)}
    </section>
  </main>`;

  return document({
    lang,
    siteUrl,
    slug,
    title: p.title,
    description: p.description,
    body,
    ld: [
      {
        "@context": "https://schema.org",
        "@type": "BreadcrumbList",
        itemListElement: [
          { "@type": "ListItem", position: 1, name: "CallForMe", item: siteUrl + homePaths[lang] },
          { "@type": "ListItem", position: 2, name: p.linkText, item: url }
        ]
      },
      faqJsonLd(p.faq)
    ]
  });
}

// A US page: English only, with an example conversation instead of a glossary.
function renderUsUseCasePage(siteUrl, slug) {
  const lang = usLang;
  const p = usUseCases[slug];
  const t = ui[lang];
  const url = siteUrl + pagePath(lang, slug);
  const [assistantsText, assistantsHref, assistantsLink] = usUi.assistants;
  const body = `<nav class="seo-breadcrumbs" aria-label="${e(t.breadcrumbsLabel)}">
    <a href="${e(homePaths[lang])}">CallForMe</a> <span aria-hidden="true">›</span> <span>${e(p.linkText)}</span>
  </nav>
  <main class="seo-main">
    <section class="seo-hero">
      <h1>${e(p.h1)}</h1>
      <p class="seo-lead">${e(p.lead)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(t.tasksTitle)}</h2>
      ${list(p.tasks)}
    </section>
    <section class="seo-section">
      <h2>${e(usUi.typeTitle)}</h2>
      <blockquote class="seo-example">${e(p.example)}</blockquote>
    </section>
    <section class="seo-section">
      <h2>${e(usUi.onCallTitle)}</h2>
      <p class="seo-muted">${e(usUi.onCallNote)}</p>
      <dl class="seo-glossary">
        ${p.onCall.map(([speaker, line]) => `<div><dt>${e(speaker)}</dt><dd>${e(line)}</dd></div>`).join("\n        ")}
      </dl>
    </section>
    <section class="seo-section">
      <h2>${e(usUi.resultTitle)}</h2>
      <p>${e(p.result)}</p>
      <blockquote class="seo-example">${e(p.summary)}</blockquote>
    </section>
    <section class="seo-section" id="how">
      <h2>${e(usUi.howTitle)}</h2>
      <ol class="seo-steps">
        ${usUi.steps.map(([title, text]) => `<li><h3>${e(title)}</h3><p>${e(text)}</p></li>`).join("\n        ")}
      </ol>
      <p>${e(assistantsText)} <a href="${e(assistantsHref)}">${e(assistantsLink)}</a></p>
    </section>
    <section class="seo-section">
      <h2>${e(t.limitsTitle)}</h2>
      ${list(p.limits)}
    </section>
    <section class="seo-section" id="pricing">
      <h2>${e(usUi.priceTitle)}</h2>
      <p>${e(usUi.price)}</p>
    </section>
    ${faqSection(lang, p.faq)}
    <section class="seo-cta">
      <h2>${e(usUi.ctaTitle)}</h2>
      <p>${e(usUi.ctaText)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(usUi.otherTitle)}</h2>
      ${usUseCaseCards(slug)}
    </section>
  </main>`;

  return document({
    lang,
    siteUrl,
    slug,
    title: p.title,
    description: p.description,
    body,
    onlyLang: lang,
    ld: [
      {
        "@context": "https://schema.org",
        "@type": "BreadcrumbList",
        itemListElement: [
          { "@type": "ListItem", position: 1, name: "CallForMe", item: siteUrl + homePaths[lang] },
          { "@type": "ListItem", position: 2, name: p.linkText, item: url }
        ]
      },
      faqJsonLd(p.faq)
    ]
  });
}

function articleSection(section) {
  const parts = [`<h2>${e(section.title)}</h2>`];
  if (section.steps) {
    parts.push(`<ol class="seo-steps">
        ${section.steps.map(([t, d]) => `<li><h3>${e(t)}</h3><p>${e(d)}</p></li>`).join("\n        ")}
      </ol>`);
  }
  for (const paragraph of section.text ?? []) parts.push(`<p>${e(paragraph)}</p>`);
  if (section.code) parts.push(`<pre class="seo-code"><code>${e(section.code)}</code></pre>`);
  if (section.list) parts.push(list(section.list));
  if (section.table) {
    parts.push(`<div class="seo-table"><table>
        <thead><tr>${section.table.head.map(cell => `<th scope="col">${e(cell)}</th>`).join("")}</tr></thead>
        <tbody>
          ${section.table.rows.map(([name, ...cells]) => `<tr><th scope="row">${e(name)}</th>${cells.map(cell => `<td>${e(cell)}</td>`).join("")}</tr>`).join("\n          ")}
        </tbody>
      </table></div>`);
  }
  if (section.link) parts.push(`<p><a href="${e(section.link[0])}">${e(section.link[1])}</a></p>`);
  return `<section class="seo-section">
      ${parts.join("\n      ")}
    </section>`;
}

function renderArticlePage(siteUrl, lang, slug) {
  const p = articles[slug][lang];
  const t = ui[lang];
  const url = siteUrl + pagePath(lang, slug);
  const body = `<nav class="seo-breadcrumbs" aria-label="${e(t.breadcrumbsLabel)}">
    <a href="${e(homePaths[lang])}">CallForMe</a> <span aria-hidden="true">›</span> <span>${e(p.linkText)}</span>
  </nav>
  <main class="seo-main">
    <section class="seo-hero">
      <h1>${e(p.h1)}</h1>
      <p class="seo-lead">${e(p.lead)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    ${p.sections.map(articleSection).join("\n    ")}
    ${faqSection(lang, p.faq)}
    ${ctaBlock(lang)}
    <section class="seo-section">
      <h2>${e(t.guidesTitle)}</h2>
      ${articleCards(lang, slug)}
    </section>
    <section class="seo-section">
      <h2>${e(t.useCasesTitle)}</h2>
      ${useCaseCards(lang)}
    </section>
  </main>`;

  return document({
    lang,
    siteUrl,
    slug,
    title: p.title,
    description: p.description,
    body,
    ld: [
      {
        "@context": "https://schema.org",
        "@type": "BreadcrumbList",
        itemListElement: [
          { "@type": "ListItem", position: 1, name: "CallForMe", item: siteUrl + homePaths[lang] },
          { "@type": "ListItem", position: 2, name: p.linkText, item: url }
        ]
      },
      faqJsonLd(p.faq)
    ]
  });
}

// Returns [{ path, html }] for every static page ("/" is handled separately).
export function renderStaticPages(siteUrl) {
  const pages = [];
  for (const lang of languages) {
    if (lang !== "ru") {
      pages.push({ path: homePaths[lang], html: renderHomePage(siteUrl, lang) });
    }
    for (const slug of useCaseSlugs) {
      pages.push({ path: pagePath(lang, slug), html: renderUseCasePage(siteUrl, lang, slug) });
    }
    for (const slug of countrySlugs) {
      pages.push({ path: pagePath(lang, slug), html: renderCountryPage(siteUrl, lang, slug) });
    }
    for (const slug of articleSlugs) {
      pages.push({ path: pagePath(lang, slug), html: renderArticlePage(siteUrl, lang, slug) });
    }
  }
  for (const slug of usUseCaseSlugs) {
    pages.push({ path: pagePath(usLang, slug), html: renderUsUseCasePage(siteUrl, slug) });
  }
  return pages;
}

export function renderSitemap(siteUrl) {
  const groups = [null, ...useCaseSlugs, ...countrySlugs, ...articleSlugs];
  const entries = [];
  for (const slug of groups) {
    for (const lang of languages) {
      const alternates = languages
        .map(code => `    <xhtml:link rel="alternate" hreflang="${code}" href="${e(siteUrl + pagePath(code, slug))}"/>`)
        .concat(`    <xhtml:link rel="alternate" hreflang="x-default" href="${e(siteUrl + pagePath("ru", slug))}"/>`)
        .join("\n");
      entries.push([
        "  <url>",
        `    <loc>${e(siteUrl + pagePath(lang, slug))}</loc>`,
        alternates,
        `    <changefreq>${slug ? "monthly" : "weekly"}</changefreq>`,
        `    <priority>${slug ? "0.8" : lang === "ru" ? "1.0" : "0.9"}</priority>`,
        "  </url>"
      ].join("\n"));
    }
  }
  // The US pages exist in English only, so each is its own only alternate.
  for (const slug of usUseCaseSlugs) {
    const href = e(siteUrl + pagePath(usLang, slug));
    entries.push([
      "  <url>",
      `    <loc>${href}</loc>`,
      `    <xhtml:link rel="alternate" hreflang="${usLang}" href="${href}"/>`,
      `    <xhtml:link rel="alternate" hreflang="x-default" href="${href}"/>`,
      "    <changefreq>monthly</changefreq>",
      "    <priority>0.8</priority>",
      "  </url>"
    ].join("\n"));
  }
  return [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">',
    ...entries,
    "</urlset>",
    ""
  ].join("\n");
}

export { home, homePaths, languages };

// Full Russian landing (header + content + footer) prerendered into #root of
// the SPA's index.html, so crawlers that don't run JS see real text and links.
export function renderPrerenderedHome(lang) {
  return `<div class="seo-page">
  ${header(lang, null)}
  ${renderHomeMain(lang)}
  ${footer(lang)}
</div>`;
}
