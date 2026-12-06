import { useEffect } from "react";
import { useI18n } from "../i18n/I18nContext.jsx";

const title = "Call for me — ИИ позвонит за вас на польском и других языках";
const description =
  "Нужно позвонить в поликлинику, банк, urząd или курьеру, но вы не говорите на языке? Напишите задачу по-русски — ИИ позвонит, переведёт разговор в реальном времени и пришлёт итог.";
const socialDescription =
  "ИИ звонит в клиники, банки, учреждения и службы доставки на языке собеседника: живой перевод разговора, подсказки ответов, автопилот и итог звонка.";
const productionSiteUrl = "https://callforme.xyz";

// The tab title in the site language. The meta tags below describe the root URL (the Russian page;
// /uk/ and /en/ are its static alternates), so they stay Russian, and crawlers get the Russian title too.
const localizedTitles = {
  ru: title,
  uk: "Call for me — ШІ зателефонує за вас польською та іншими мовами",
  en: "Call for me — AI makes phone calls for you in Polish and other languages",
  pl: "Call for me — AI zadzwoni za Ciebie w każdym języku",
  es: "Call for me — la IA llama por ti en polaco y otros idiomas",
  de: "Call for me — KI telefoniert für dich auf Polnisch und in anderen Sprachen"
};

function isCrawler() {
  return /bot|crawl|spider|slurp|facebookexternalhit|lighthouse/i.test(navigator.userAgent || "");
}

function upsertMeta(attribute, name, content) {
  let element = document.head.querySelector(`meta[${attribute}="${name}"]`);
  if (!element) {
    element = document.createElement("meta");
    element.setAttribute(attribute, name);
    document.head.appendChild(element);
  }

  element.setAttribute("content", content);
}

function upsertCanonical(url) {
  let element = document.head.querySelector('link[rel="canonical"]');
  if (!element) {
    element = document.createElement("link");
    element.setAttribute("rel", "canonical");
    document.head.appendChild(element);
  }

  element.setAttribute("href", url);
}

function isLocalHost(hostname) {
  return hostname === "localhost" || hostname === "127.0.0.1" || hostname === "::1";
}

function getSiteOrigin() {
  const configuredUrl = import.meta.env.VITE_PUBLIC_SITE_URL?.trim().replace(/\/+$/, "");
  if (configuredUrl) return configuredUrl;

  if (isLocalHost(window.location.hostname)) {
    return window.location.origin;
  }

  return productionSiteUrl;
}

export function useSeoMetadata() {
  const { locale } = useI18n();

  useEffect(() => {
    document.title = isCrawler() ? title : localizedTitles[locale] || localizedTitles.en;
  }, [locale]);

  useEffect(() => {
    const siteOrigin = getSiteOrigin();
    const siteUrl = new URL("/", siteOrigin).toString();
    const imageUrl = new URL("/icon-512.png", siteOrigin).toString();

    upsertCanonical(siteUrl);
    upsertMeta("name", "description", description);
    upsertMeta("name", "robots", "index, follow");
    upsertMeta("property", "og:type", "website");
    upsertMeta("property", "og:site_name", "Call for me");
    upsertMeta("property", "og:title", title);
    upsertMeta("property", "og:description", socialDescription);
    upsertMeta("property", "og:locale", "ru_RU");
    upsertMeta("property", "og:url", siteUrl);
    upsertMeta("property", "og:image", imageUrl);
    upsertMeta("name", "twitter:card", "summary");
    upsertMeta("name", "twitter:title", title);
    upsertMeta("name", "twitter:description", "Перевод телефонных разговоров, подсказки ответов и история звонков в одном веб-приложении.");
    upsertMeta("name", "twitter:image", imageUrl);
  }, []);
}
