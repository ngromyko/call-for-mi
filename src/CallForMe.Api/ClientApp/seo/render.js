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
import {
  abroad,
  abroadKeys,
  abroadOf,
  abroadPages,
  abroadSlugs,
  abroadUi,
  marketKeys,
  marketOf,
  marketPage,
  marketPages,
  markets,
  marketSlugs,
  marketsLang,
  marketsUi
} from "./english.js";
import {
  deAppHomePath,
  deAppPath,
  deHome,
  deHomePath,
  deLang,
  deSetUi,
  deUi,
  deUseCaseSlugs,
  deUseCases
} from "./german.js";

// "/" is the landing page for a new visitor: these pages lead straight to the call form, or to the app.
const appPath = "/?action=new-call";
const appHomePath = "/?app=1";
// One social preview per language; the Russian one keeps the original file name. German pages use the English one.
const ogImagePaths = {
  ru: "/og-preview.png?v=20261209",
  uk: "/og-preview-uk.png?v=20261209",
  en: "/og-preview-en.png?v=20261209"
};

// German is not one of the ru/uk/en `languages`: its pages exist only in German and have their own home page.
const uiFor = lang => lang === deLang ? deUi : ui[lang];
const homeOf = lang => lang === deLang ? deHomePath : homePaths[lang];
const ogImageOf = lang => ogImagePaths[lang] ?? ogImagePaths.en;
const pathFor = (lang, slug) => lang === deLang ? (slug ? `/${deLang}/${slug}/` : deHomePath) : pagePath(lang, slug);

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
    const href = e(siteUrl + pathFor(onlyLang, slug));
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
      <h2>${e(uiFor(lang).faqTitle)}</h2>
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

// Cards for pages that exist in one language only: [href, linkText, short] each.
function linkCards(items) {
  return `<div class="seo-grid">
        ${items.map(([href, linkText, short]) =>
          `<a class="seo-card seo-card-link" href="${e(href)}"><h3>${e(linkText)}</h3><p>${e(short)}</p></a>`).join("\n        ")}
      </div>`;
}

// The English-only pages for the US.
function usUseCaseCards(exceptSlug) {
  return linkCards(usUseCaseSlugs.filter(slug => slug !== exceptSlug)
    .map(slug => [pagePath(usLang, slug), usUseCases[slug].linkText, usUseCases[slug].short]));
}

// The English-only pages for the UK, Canada, Australia and Ireland, and for the Dutch, Swedish, Danish and Norwegian calls.
const marketCard = slug => [pagePath(marketsLang, slug), marketPage(slug).linkText, marketPage(slug).short];
const abroadCard = slug => [pagePath(marketsLang, slug), abroadPages[slug].linkText, abroadPages[slug].short];
const marketHubSlugs = marketKeys.map(key => markets[key].hub.slug);

// The German pages.
const dePath = slug => pathFor(deLang, slug);
const deCard = slug => [dePath(slug), deUseCases[slug].linkText, deUseCases[slug].short];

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
  const t = uiFor(lang);
  // A page with no translations leads to the home page of the other languages. A German page also shows DE.
  const codes = lang === deLang ? [...languages, deLang] : languages;
  const switcher = codes.map(code => code === lang
    ? `<span aria-current="true">${e(code.toUpperCase())}</span>`
    : `<a href="${e(onlyLang ? homePaths[code] : pagePath(code, slug))}" hreflang="${code}" lang="${code}" title="${e(ui[code].langName)}">${e(code.toUpperCase())}</a>`).join("");
  return `<header class="seo-header">
    <a class="seo-brand" href="${e(homeOf(lang))}"><img src="/icon-192.png?v=3" alt="" width="28" height="28">CallForMe</a>
    <nav class="seo-langs" aria-label="${e(t.languagesLabel)}">${switcher}</nav>
    <a class="seo-button seo-button-small" href="${e(lang === deLang ? deAppHomePath : appHomePath)}">${e(t.openApp)}</a>
  </header>`;
}

// The footer's list of site languages, German included.
function languageLinks() {
  return [
    ...languages.map(code => `<a href="${e(homePaths[code])}" hreflang="${code}" lang="${code}">${e(ui[code].langName)}</a>`),
    `<a href="${e(deHomePath)}" hreflang="${deLang}" lang="${deLang}">${e(deUi.langName)}</a>`
  ].join("\n      ");
}

/** The same links for the landing page's dark footer: one block per language, only the Russian one shown at first. */
export function renderLandingLinks() {
  const row = (title, links, attributes = "") => `<div${attributes}><h2>${e(title)}</h2><ul>${links.join("")}</ul></div>`;
  return languages.map(lang => {
    const t = ui[lang];
    return `<nav class="more" data-more="${lang}" lang="${lang}" aria-label="${e(t.useCasesTitle)}"${lang === "ru" ? "" : " hidden"}><div class="wrap">
  ${row(t.useCasesTitle, useCaseSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(useCases[slug][lang].linkText)}</a></li>`))}
  ${row(t.countriesTitle, countrySlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(countryPage(slug, lang).linkText)}</a></li>`))}
  ${row(t.guidesTitle, articleSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(articles[slug][lang].linkText)}</a></li>`))}
  ${lang === usLang ? row(usUi.sectionTitle, usUseCaseSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(usUseCases[slug].linkText)}</a></li>`)) : ""}
  ${lang === marketsLang ? row(marketsUi.sectionTitle, marketHubSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(marketPage(slug).linkText)}</a></li>`)) : ""}
  ${lang === marketsLang ? row(abroadUi.sectionTitle, abroadSlugs.map(slug => `<li><a href="${e(pagePath(lang, slug))}">${e(abroadPages[slug].linkText)}</a></li>`)) : ""}
  ${lang === "en" ? row(deHome.landingTitle, [[deHomePath, deHome.landingHome], ...deUseCaseSlugs.map(deCard)]
    .map(([href, linkText]) => `<li><a href="${e(href)}" hreflang="${deLang}">${e(linkText)}</a></li>`), ` lang="${deLang}"`) : ""}
</div></nav>`;
  }).join("\n");
}

// The footer of a German page: its own pages and the site languages.
function deFooter() {
  return `<footer class="seo-footer">
    <nav aria-label="${e(deSetUi.sectionTitle)}">
      <a href="${e(deHomePath)}">${e(deUi.home)}</a>
      ${deUseCaseSlugs.map(slug => `<a href="${e(dePath(slug))}">${e(deUseCases[slug].linkText)}</a>`).join("\n      ")}
    </nav>
    <nav aria-label="${e(deUi.languagesLabel)}">
      ${languageLinks()}
    </nav>
    <p>${e(deUi.footer)}</p>
  </footer>`;
}

function footer(lang) {
  if (lang === deLang) return deFooter();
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
    ${lang === marketsLang ? `<nav aria-label="${e(marketsUi.sectionTitle)}">
      ${[...marketHubSlugs.map(marketCard), ...abroadSlugs.map(abroadCard)].map(([href, linkText]) => `<a href="${e(href)}">${e(linkText)}</a>`).join("\n      ")}
    </nav>` : ""}
    <nav aria-label="${e(t.languagesLabel)}">
      ${languageLinks()}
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
    ${lang === marketsLang ? `<section class="seo-section" id="uk-canada-australia-ireland">
      <h2>${e(marketsUi.sectionTitle)}</h2>
      <p>${e(marketsUi.sectionLead)}</p>
      ${linkCards(marketHubSlugs.map(marketCard))}
    </section>
    <section class="seo-section" id="nordics-netherlands">
      <h2>${e(abroadUi.sectionTitle)}</h2>
      <p>${e(abroadUi.sectionLead)}</p>
      ${linkCards(abroadSlugs.map(abroadCard))}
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
  const t = uiFor(lang);
  const url = siteUrl + pathFor(lang, slug);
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
  <meta property="og:image" content="${e(siteUrl + ogImageOf(lang))}">
  <meta property="og:image:type" content="image/png">
  <meta property="og:image:width" content="1200">
  <meta property="og:image:height" content="630">
  <meta name="twitter:card" content="summary_large_image">
  <meta name="twitter:title" content="${e(title)}">
  <meta name="twitter:description" content="${e(description)}">
  <meta name="twitter:image" content="${e(siteUrl + ogImageOf(lang))}">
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

function breadcrumbs(lang, crumbs, current) {
  return `<nav class="seo-breadcrumbs" aria-label="${e(uiFor(lang).breadcrumbsLabel)}">
    <a href="${e(homeOf(lang))}">CallForMe</a> <span aria-hidden="true">›</span> ${crumbs.map(([href, name]) => `<a href="${e(href)}">${e(name)}</a> <span aria-hidden="true">›</span> `).join("")}<span>${e(current)}</span>
  </nav>`;
}

function breadcrumbJsonLd(siteUrl, lang, crumbs, current, url) {
  const items = [["CallForMe", siteUrl + homeOf(lang)], ...crumbs.map(([href, name]) => [name, siteUrl + href]), [current, url]];
  return {
    "@context": "https://schema.org",
    "@type": "BreadcrumbList",
    itemListElement: items.map(([name, item], index) => ({ "@type": "ListItem", position: index + 1, name, item }))
  };
}

// A page in one language only (the US, the UK and other English-speaking countries, the Dutch, Swedish, Danish and
// Norwegian calls, the German pages): an example conversation instead of a glossary.
// `s` holds the section texts (usUi in us.js has every key), `crumbs` the pages between home and this one,
// `others` the cards at the bottom. A line of the conversation may carry its translation as a third item.
function renderTaskPage(siteUrl, { lang, slug, p, s, crumbs = [], others, callLang, app = appPath }) {
  const t = uiFor(lang);
  const url = siteUrl + pathFor(lang, slug);
  const [assistantsText, assistantsHref, assistantsLink] = s.assistants;
  const line = ([speaker, said, translation]) => translation
    ? `<div><dt>${e(speaker)}</dt><dd><span lang="${callLang}">${e(said)}</span><br><i>${e(translation)}</i></dd></div>`
    : `<div><dt>${e(speaker)}</dt><dd>${e(said)}</dd></div>`;
  const body = `${breadcrumbs(lang, crumbs, p.linkText)}
  <main class="seo-main">
    <section class="seo-hero">
      <h1>${e(p.h1)}</h1>
      <p class="seo-lead">${e(p.lead)}</p>
      <a class="seo-button" href="${e(app)}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(t.tasksTitle)}</h2>
      ${list(p.tasks)}
    </section>
    <section class="seo-section">
      <h2>${e(s.typeTitle)}</h2>
      <blockquote class="seo-example">${e(p.example)}</blockquote>
    </section>
    <section class="seo-section">
      <h2>${e(s.onCallTitle)}</h2>
      <p class="seo-muted">${e(p.onCallNote ?? s.onCallNote)}</p>
      <dl class="seo-glossary">
        ${p.onCall.map(line).join("\n        ")}
      </dl>
    </section>
    <section class="seo-section">
      <h2>${e(s.resultTitle)}</h2>
      <p>${e(p.result)}</p>
      <blockquote class="seo-example">${e(p.summary)}</blockquote>
    </section>
    <section class="seo-section" id="how">
      <h2>${e(s.howTitle)}</h2>
      <ol class="seo-steps">
        ${s.steps.map(([title, text]) => `<li><h3>${e(title)}</h3><p>${e(text)}</p></li>`).join("\n        ")}
      </ol>
      <p>${e(assistantsText)} <a href="${e(assistantsHref)}">${e(assistantsLink)}</a></p>
    </section>
    <section class="seo-section">
      <h2>${e(t.limitsTitle)}</h2>
      ${list(p.limits)}
    </section>
    <section class="seo-section" id="pricing">
      <h2>${e(s.priceTitle)}</h2>
      <p>${e(s.price)}</p>
    </section>
    ${faqSection(lang, p.faq)}
    <section class="seo-cta">
      <h2>${e(s.ctaTitle)}</h2>
      <p>${e(s.ctaText)}</p>
      <a class="seo-button" href="${e(app)}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(s.otherTitle)}</h2>
      ${linkCards(others)}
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
    ld: [breadcrumbJsonLd(siteUrl, lang, crumbs, p.linkText, url), faqJsonLd(p.faq)]
  });
}

function renderUsUseCasePage(siteUrl, slug) {
  return renderTaskPage(siteUrl, {
    lang: usLang,
    slug,
    p: usUseCases[slug],
    s: usUi,
    others: usUseCaseSlugs.filter(other => other !== slug).map(other => [pagePath(usLang, other), usUseCases[other].linkText, usUseCases[other].short])
  });
}

// A page for one call in the UK, Canada, Australia or Ireland, under its country's hub.
function renderMarketPage(siteUrl, slug) {
  const { market } = marketOf(slug);
  return renderTaskPage(siteUrl, {
    lang: marketsLang,
    slug,
    p: marketPages[slug],
    s: market.ui,
    crumbs: [[pagePath(marketsLang, market.hub.slug), market.hub.linkText]],
    others: [market.hub.slug, ...market.slugs.filter(other => other !== slug)].map(marketCard)
  });
}

// A page for calls in Dutch, Swedish, Danish or Norwegian, written in English.
function renderAbroadPage(siteUrl, slug) {
  const country = abroadOf(slug);
  return renderTaskPage(siteUrl, {
    lang: marketsLang,
    slug,
    p: abroadPages[slug],
    s: country.ui,
    callLang: country.callLang,
    others: [...abroadSlugs.filter(other => other !== slug).map(abroadCard), ...marketHubSlugs.map(marketCard)]
  });
}

function renderDeUseCasePage(siteUrl, slug) {
  return renderTaskPage(siteUrl, {
    lang: deLang,
    slug,
    p: deUseCases[slug],
    s: deSetUi,
    others: deUseCaseSlugs.filter(other => other !== slug).map(deCard),
    app: deAppPath
  });
}

// The short hub page of a country: what people call about there, its pages, how to dial, the price.
function renderMarketHub(siteUrl, key) {
  const market = markets[key];
  const h = market.hub;
  const s = market.ui;
  const lang = marketsLang;
  const t = ui[lang];
  const url = siteUrl + pagePath(lang, h.slug);
  const [assistantsText, assistantsHref, assistantsLink] = s.assistants;
  const body = `${breadcrumbs(lang, [], h.linkText)}
  <main class="seo-main">
    <section class="seo-hero">
      <h1>${e(h.h1)}</h1>
      <p class="seo-lead">${e(h.lead)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(h.callsTitle)}</h2>
      ${list(h.calls)}
    </section>
    <section class="seo-section">
      <h2>${e(h.pagesTitle)}</h2>
      ${linkCards(market.slugs.map(marketCard))}
    </section>
    <section class="seo-section" id="how">
      <h2>${e(s.howTitle)}</h2>
      <ol class="seo-steps">
        ${s.steps.map(([title, text]) => `<li><h3>${e(title)}</h3><p>${e(text)}</p></li>`).join("\n        ")}
      </ol>
      <p>${e(assistantsText)} <a href="${e(assistantsHref)}">${e(assistantsLink)}</a></p>
    </section>
    <section class="seo-section">
      <h2>${e(h.numbersTitle)}</h2>
      ${h.numbers.map(text => `<p>${e(text)}</p>`).join("\n      ")}
    </section>
    <section class="seo-section" id="pricing">
      <h2>${e(s.priceTitle)}</h2>
      <p>${e(s.price)}</p>
    </section>
    <section class="seo-section">
      <h2>${e(t.limitsTitle)}</h2>
      ${list(h.limits)}
    </section>
    ${faqSection(lang, h.faq)}
    <section class="seo-cta">
      <h2>${e(s.ctaTitle)}</h2>
      <p>${e(s.ctaText)}</p>
      <a class="seo-button" href="${appPath}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    ${h.shared ? `<section class="seo-section">
      <h2>${e(h.sharedTitle)}</h2>
      ${linkCards(h.shared.map(slug => [pagePath(usLang, slug), usUseCases[slug].linkText, usUseCases[slug].short]))}
    </section>` : ""}
    <section class="seo-section">
      <h2>${e(marketsUi.otherCountriesTitle)}</h2>
      ${linkCards([...marketHubSlugs.filter(slug => slug !== h.slug).map(marketCard), ...abroadSlugs.map(abroadCard)])}
    </section>
  </main>`;

  return document({
    lang,
    siteUrl,
    slug: h.slug,
    title: h.title,
    description: h.description,
    body,
    onlyLang: lang,
    ld: [breadcrumbJsonLd(siteUrl, lang, [], h.linkText, url), faqJsonLd(h.faq)]
  });
}

// The German home page (/de/): short, with links to the German pages.
function renderDeHome(siteUrl) {
  const h = deHome;
  const t = deUi;
  const s = deSetUi;
  const [assistantsText, assistantsHref, assistantsLink] = s.assistants;
  const body = `<main class="seo-main">
    <section class="seo-hero">
      <h1>${e(h.h1)}</h1>
      <p class="seo-lead">${e(h.lead)}</p>
      <p>${e(h.audience)}</p>
      <a class="seo-button" href="${e(deAppPath)}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
    <section class="seo-section" id="use-cases">
      <h2>${e(t.useCasesTitle)}</h2>
      ${linkCards(deUseCaseSlugs.map(deCard))}
    </section>
    <section class="seo-section" id="how">
      <h2>${e(s.howTitle)}</h2>
      <ol class="seo-steps">
        ${s.steps.map(([title, text]) => `<li><h3>${e(title)}</h3><p>${e(text)}</p></li>`).join("\n        ")}
      </ol>
      <p>${e(assistantsText)} <a href="${e(assistantsHref)}">${e(assistantsLink)}</a></p>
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
      <h2>${e(s.priceTitle)}</h2>
      <p>${e(s.price)}</p>
    </section>
    ${faqSection(deLang, h.faq)}
    <section class="seo-cta">
      <h2>${e(s.ctaTitle)}</h2>
      <p>${e(s.ctaText)}</p>
      <a class="seo-button" href="${e(deAppPath)}">${e(t.ctaButton)}</a>
      <p class="seo-free">${e(t.freeCall)}</p>
    </section>
  </main>`;

  return document({
    lang: deLang,
    siteUrl,
    slug: null,
    title: h.title,
    description: h.description,
    body,
    onlyLang: deLang,
    ld: [
      {
        "@context": "https://schema.org",
        "@type": "WebApplication",
        name: "CallForMe",
        url: siteUrl + deHomePath,
        applicationCategory: "CommunicationApplication",
        operatingSystem: "Web",
        browserRequirements: "Requires JavaScript",
        inLanguage: deLang,
        description: h.description,
        image: siteUrl + ogImageOf(deLang)
      },
      faqJsonLd(h.faq)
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
  for (const key of marketKeys) {
    pages.push({ path: pagePath(marketsLang, markets[key].hub.slug), html: renderMarketHub(siteUrl, key) });
    for (const slug of markets[key].slugs) {
      pages.push({ path: pagePath(marketsLang, slug), html: renderMarketPage(siteUrl, slug) });
    }
  }
  for (const slug of abroadSlugs) {
    pages.push({ path: pagePath(marketsLang, slug), html: renderAbroadPage(siteUrl, slug) });
  }
  pages.push({ path: deHomePath, html: renderDeHome(siteUrl) });
  for (const slug of deUseCaseSlugs) {
    pages.push({ path: dePath(slug), html: renderDeUseCasePage(siteUrl, slug) });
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
  // The pages for the US and other English-speaking countries, the Dutch, Swedish, Danish and Norwegian calls and the
  // German pages exist in one language only, so each is its own only alternate.
  const single = [
    ...usUseCaseSlugs.map(slug => [usLang, slug]),
    ...[...marketSlugs, ...abroadSlugs].map(slug => [marketsLang, slug]),
    [deLang, null],
    ...deUseCaseSlugs.map(slug => [deLang, slug])
  ];
  for (const [lang, slug] of single) {
    const href = e(siteUrl + pathFor(lang, slug));
    entries.push([
      "  <url>",
      `    <loc>${href}</loc>`,
      `    <xhtml:link rel="alternate" hreflang="${lang}" href="${href}"/>`,
      `    <xhtml:link rel="alternate" hreflang="x-default" href="${href}"/>`,
      `    <changefreq>${slug ? "monthly" : "weekly"}</changefreq>`,
      `    <priority>${slug ? "0.8" : "0.9"}</priority>`,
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
