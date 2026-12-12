// /llms.txt and /llms-full.txt: the site in plain Markdown for AI search engines and assistants (llmstxt.org).
// Built from the same texts as the static pages, in English, so the two never drift apart.
import { callLanguagesText, home, homeModes, homeSteps, homePaths, pagePath, ui, useCaseSlugs, useCases } from "./content.js";
import { countryPage, countrySlugs } from "./countries.js";
import { articles, articleSlugs } from "./articles.js";
import { usUi, usUseCaseSlugs, usUseCases } from "./us.js";
import { abroad, abroadKeys, abroadPages, abroadSlugs, abroadUi, marketKeys, marketPage, marketPages, markets, marketSlugs, marketsUi } from "./english.js";
import { deHome, deHomePath, deUseCaseSlugs, deUseCases } from "./german.js";

const lang = "en";

// The facts an assistant is asked about most. The price is CallPricing.CreditsPerMinuteUsd, the free call is
// WelcomeBonusOptions, the limits are in the connector's tool list: change them here when they change there.
const facts = [
  "What it does: places a real phone call to a regular phone number, talks to the person or business in their language, shows you a live transcript with translation, lets you reply in your own words, and saves a summary.",
  "Who it is for: people living in Poland and other European countries who do not speak the local language well enough to handle things by phone (doctor, government office, bank, landlord, courier, school).",
  "In the United States and Canada: it calls +1 numbers in English (or another call language), gets through phone menus and waits on hold, for calls a person would rather not make: cancelling a subscription, an insurance claim, a pharmacy, an appointment, a bill.",
  "In the UK, Ireland and Australia it does the same in English: the GP, the council, broadband and energy providers, letting agents, tradies. In the Netherlands, Sweden, Denmark and Norway it holds the call in the local language while the user writes and reads English. In Germany and Austria it has pages in German, for locals who would rather not make the call.",
  `Call languages: ${callLanguagesText.en}.`,
  "Ways to use it: the web app at https://callforme.xyz/, a Telegram bot, and a remote MCP connector for Claude, ChatGPT and other AI assistants at https://callforme.xyz/mcp (sign-in with OAuth).",
  "Free to try: a new account that signs in with Google, Facebook or Telegram gets its first call free, up to 3 minutes, to a real number.",
  "Price: prepaid credits (1 credit is about 1 USD), from 0.35 credits per minute, more to a few countries, mobile networks and special numbers (the price for a number is shown before the call), counted by the second. A call nobody answers, or to a busy line, is free.",
  "Honesty on the line: every call opens with the assistant saying that it is an AI calling on behalf of a user. Audio of real calls is not recorded; the text transcript stays in the user's account.",
  "Limits: a call lasts at most 40 minutes, the assistant waits on hold for at most 25 minutes, and it never says PINs, passwords or SMS codes aloud (the user enters them by a link). It is not for emergencies: call 112 yourself.",
  "CallForMe (callforme.xyz) is not the same service as callforme.tel.",
  "Contact: hello@callforme.xyz"
];

function link(siteUrl, path, title, note) {
  return `- [${title}](${siteUrl}${path})${note ? `: ${note}` : ""}`;
}

export function renderLlmsTxt(siteUrl) {
  const h = home[lang];
  return [
    "# CallForMe",
    "",
    `> ${h.lead}`,
    "",
    ...facts.map(fact => `- ${fact}`),
    "",
    "## Start here",
    "",
    link(siteUrl, homePaths[lang], "CallForMe in English", h.description),
    link(siteUrl, "/llms-full.txt", "The whole site as one text file"),
    "",
    "## For AI assistants",
    "",
    link(siteUrl, "/docs/mcp/", "MCP connector: setup for each assistant, tools, safety"),
    ...articleSlugs.map(slug => link(siteUrl, pagePath(lang, slug), articles[slug][lang].linkText, articles[slug][lang].short)),
    "",
    "## Who you can call",
    "",
    ...useCaseSlugs.map(slug => link(siteUrl, pagePath(lang, slug), useCases[slug][lang].linkText, useCases[slug][lang].short)),
    "",
    `## ${usUi.sectionTitle}`,
    "",
    ...usUseCaseSlugs.map(slug => link(siteUrl, pagePath(lang, slug), usUseCases[slug].linkText, usUseCases[slug].short)),
    "",
    `## ${marketsUi.sectionTitle}`,
    "",
    ...marketSlugs.map(slug => link(siteUrl, pagePath(lang, slug), marketPage(slug).linkText, marketPage(slug).short)),
    "",
    `## ${abroadUi.sectionTitle}`,
    "",
    ...abroadSlugs.map(slug => link(siteUrl, pagePath(lang, slug), abroadPages[slug].linkText, abroadPages[slug].short)),
    "",
    "## Calls by country",
    "",
    ...countrySlugs.map(slug => link(siteUrl, pagePath(lang, slug), countryPage(slug, lang).linkText, countryPage(slug, lang).short)),
    "",
    "## Other languages",
    "",
    link(siteUrl, homePaths.ru, "CallForMe по-русски"),
    link(siteUrl, homePaths.uk, "CallForMe українською"),
    link(siteUrl, deHomePath, "CallForMe auf Deutsch", "pages in German for people in Germany and Austria"),
    ...deUseCaseSlugs.map(slug => link(siteUrl, `${deHomePath}${slug}/`, deUseCases[slug].linkText, deUseCases[slug].short)),
    "",
    "## Optional",
    "",
    link(siteUrl, "/privacy/", "Privacy policy"),
    link(siteUrl, "/terms/", "Terms of service"),
    ""
  ].join("\n");
}

function bullets(items) {
  return items.map(item => `- ${item}`).join("\n");
}

function faq(items) {
  return items.map(([question, answer]) => `**${question}**\n${answer}`).join("\n\n");
}

function page(siteUrl, path, title, parts) {
  return [`# ${title}`, `Source: ${siteUrl}${path}`, ...parts.filter(Boolean)].join("\n\n");
}

function articleSection(section) {
  const parts = [`## ${section.title}`];
  if (section.steps) parts.push(section.steps.map(([title, text], index) => `${index + 1}. ${title}. ${text}`).join("\n"));
  for (const paragraph of section.text ?? []) parts.push(paragraph);
  if (section.code) parts.push("```\n" + section.code + "\n```");
  if (section.list) parts.push(bullets(section.list));
  if (section.table) {
    const row = cells => `| ${cells.join(" | ")} |`;
    parts.push([row(section.table.head), row(section.table.head.map(() => "---")), ...section.table.rows.map(row)].join("\n"));
  }
  return parts.join("\n\n");
}

// A page in English only, with an example conversation; `s` holds its section texts (see usUi in us.js).
// A line of the conversation may carry its English translation as a third item.
function taskPage(siteUrl, slug, p, s) {
  const t = ui[lang];
  return page(siteUrl, pagePath(lang, slug), p.h1, [
    p.lead,
    `## ${t.tasksTitle}`,
    bullets(p.tasks),
    `## ${s.typeTitle}`,
    `> ${p.example}`,
    `## ${s.onCallTitle}`,
    p.onCallNote ?? s.onCallNote,
    p.onCall.map(([speaker, line, translation]) => `- ${speaker}: ${line}${translation ? ` (${translation})` : ""}`).join("\n"),
    `## ${s.resultTitle}`,
    p.result,
    `> ${p.summary}`,
    `## ${t.limitsTitle}`,
    bullets(p.limits),
    `## ${s.priceTitle}`,
    s.price,
    `## ${t.faqTitle}`,
    faq(p.faq)
  ]);
}

export function renderLlmsFull(siteUrl) {
  const h = home[lang];
  const t = ui[lang];
  const pages = [
    page(siteUrl, homePaths[lang], h.h1, [
      h.lead,
      h.audience,
      bullets(facts),
      `## ${h.stepsTitle}`,
      homeSteps[lang].map(([title, text], index) => `${index + 1}. ${title}. ${text}`).join("\n"),
      `## ${h.modesTitle}`,
      bullets(homeModes[lang].map(([title, text]) => `${title}: ${text}`)),
      `## ${h.featuresTitle}`,
      bullets(h.features),
      `## ${h.languagesTitle}`,
      h.languagesText,
      `## ${h.pricingTitle}`,
      h.pricing,
      `## ${t.faqTitle}`,
      faq(h.faq)
    ]),
    ...useCaseSlugs.map(slug => {
      const p = useCases[slug][lang];
      return page(siteUrl, pagePath(lang, slug), p.h1, [
        p.lead,
        `## ${t.tasksTitle}`,
        bullets(p.tasks),
        `## ${t.exampleTitle}`,
        `> ${p.example}`,
        `## ${t.limitsTitle}`,
        bullets(p.limits),
        `## ${t.faqTitle}`,
        faq(p.faq)
      ]);
    }),
    ...usUseCaseSlugs.map(slug => taskPage(siteUrl, slug, usUseCases[slug], usUi)),
    ...marketKeys.flatMap(key => {
      const m = markets[key];
      const h = m.hub;
      return [
        page(siteUrl, pagePath(lang, h.slug), h.h1, [
          h.lead,
          `## ${h.callsTitle}`,
          bullets(h.calls),
          `## ${h.numbersTitle}`,
          ...h.numbers,
          `## ${m.ui.priceTitle}`,
          m.ui.price,
          `## ${t.limitsTitle}`,
          bullets(h.limits),
          `## ${t.faqTitle}`,
          faq(h.faq)
        ]),
        ...m.slugs.map(slug => taskPage(siteUrl, slug, marketPages[slug], m.ui))
      ];
    }),
    ...abroadKeys.map(key => taskPage(siteUrl, abroad[key].slug, abroadPages[abroad[key].slug], abroad[key].ui)),
    ...countrySlugs.map(slug => {
      const p = countryPage(slug, lang);
      return page(siteUrl, pagePath(lang, slug), p.h1, [
        p.lead,
        `## ${p.placesTitle}`,
        bullets(p.places),
        `## ${t.exampleTitle}`,
        `> ${p.example}`,
        `## ${t.limitsTitle}`,
        bullets(p.limits),
        `## ${t.faqTitle}`,
        faq(p.faq)
      ]);
    }),
    ...articleSlugs.map(slug => {
      const p = articles[slug][lang];
      return page(siteUrl, pagePath(lang, slug), p.h1, [
        p.lead,
        ...p.sections.map(articleSection),
        `## ${t.faqTitle}`,
        faq(p.faq)
      ]);
    })
  ];
  return pages.join("\n\n---\n\n") + "\n";
}
