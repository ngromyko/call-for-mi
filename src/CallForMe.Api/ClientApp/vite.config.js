import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { iconSubsetPlugin } from "./build/iconSubset.js";
import { selfHostFontsPlugin } from "./build/selfHostFonts.js";
import { renderLlmsFull, renderLlmsTxt } from "./seo/llms.js";
import { homeJsonLd, renderLandingLinks, renderPrerenderedHome, renderSitemap, renderStaticPages } from "./seo/render.js";

const defaultSiteUrl = "https://callforme.xyz";

function normalizeSiteUrl(value) {
  return value?.trim().replace(/\/+$/, "") ?? "";
}

function readSiteUrl() {
  return normalizeSiteUrl(process.env.VITE_PUBLIC_SITE_URL || process.env.PUBLIC_SITE_URL || defaultSiteUrl);
}

function escapeHtml(value) {
  return value
    .replaceAll("&", "&amp;")
    .replaceAll('"', "&quot;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;");
}

function jsonLdScript(data) {
  return `<script type="application/ld+json">${JSON.stringify(data).replaceAll("<", "\\u003c")}</script>`;
}

function seoFilesPlugin() {
  let outDir = "";

  return {
    name: "callforme-seo-files",
    apply: "build",
    configResolved(config) {
      outDir = resolve(config.root, config.build.outDir);
    },
    transformIndexHtml(html, context) {
      // The landing page has its own tags; it only takes the links to the pages about calls.
      if (context.path.startsWith("/landing/")) return html.replace("<!-- seo:links -->", () => renderLandingLinks());
      const siteUrl = readSiteUrl();
      if (!siteUrl) {
        return html;
      }

      const homeUrl = `${siteUrl}/`;
      // The cache-busting version comes from index.html, so a new picture needs one bump there.
      const imageVersion = html.match(/og-preview\.png\?v=([\w.-]+)/)?.[1];
      const imageUrl = `${siteUrl}/og-preview.png${imageVersion ? `?v=${imageVersion}` : ""}`;
      return html
        .replace(/<meta property="og:url" content="[^"]*">/, `<meta property="og:url" content="${escapeHtml(homeUrl)}">`)
        .replace(/<meta property="og:image" content="[^"]*">/, `<meta property="og:image" content="${escapeHtml(imageUrl)}">`)
        .replace(/<meta property="og:image:secure_url" content="[^"]*">/, `<meta property="og:image:secure_url" content="${escapeHtml(imageUrl)}">`)
        .replace(/<meta name="twitter:image" content="[^"]*">/, `<meta name="twitter:image" content="${escapeHtml(imageUrl)}">`)
        .replace(/<link rel="canonical" href="[^"]*">/, `<link rel="canonical" href="${escapeHtml(homeUrl)}">`)
        .replace("<!-- seo:alternates -->", [
          `<link rel="alternate" hreflang="ru" href="${escapeHtml(homeUrl)}">`,
          `<link rel="alternate" hreflang="uk" href="${escapeHtml(`${siteUrl}/uk/`)}">`,
          `<link rel="alternate" hreflang="en" href="${escapeHtml(`${siteUrl}/en/`)}">`,
          `<link rel="alternate" hreflang="x-default" href="${escapeHtml(homeUrl)}">`
        ].join("\n  "))
        .replace(/<script type="application\/ld\+json">[\s\S]*?<\/script>/, () =>
          homeJsonLd(siteUrl, "ru").map(jsonLdScript).join("\n  "))
        // Crawler-visible Russian landing. React replaces it on mount; the inline
        // "js" class hides it meanwhile so app users don't see a flash.
        .replace("<!-- seo:landing -->", () => renderPrerenderedHome("ru"));
    },
    closeBundle() {
      const siteUrl = readSiteUrl();
      const robotsLines = [
        "User-agent: *",
        "Allow: /",
        "Disallow: /admin",
        "Disallow: /admin/",
        "Disallow: /api/",
        "Disallow: /twilio/",
        "Disallow: /hubs/"
      ];

      mkdirSync(outDir, { recursive: true });

      if (siteUrl) {
        robotsLines.push("", `Sitemap: ${siteUrl}/sitemap.xml`);
        writeFileSync(resolve(outDir, "sitemap.xml"), renderSitemap(siteUrl), "utf8");
        writeFileSync(resolve(outDir, "llms.txt"), renderLlmsTxt(siteUrl), "utf8");
        writeFileSync(resolve(outDir, "llms-full.txt"), renderLlmsFull(siteUrl), "utf8");

        // Static landing pages (/en/, /uk/, /{lang}/{use-case}/), served by UseDefaultFiles.
        for (const page of renderStaticPages(siteUrl)) {
          const file = resolve(outDir, `.${page.path}index.html`);
          mkdirSync(dirname(file), { recursive: true });
          writeFileSync(file, page.html, "utf8");
        }
      }

      writeFileSync(resolve(outDir, "robots.txt"), `${robotsLines.join("\n")}\n`, "utf8");
    }
  };
}

export default defineConfig({
  base: "/",
  plugins: [react(), iconSubsetPlugin(), selfHostFontsPlugin(), seoFilesPlugin()],
  build: {
    outDir: "../wwwroot",
    emptyOutDir: false,
    manifest: false,
    rollupOptions: {
      // The app, and the landing page at /welcome (see Services/HomePage.cs).
      input: { index: "index.html", landing: "landing/index.html" },
      output: {
        entryFileNames: "assets/[name]-[hash].js",
        chunkFileNames: "assets/[name]-[hash].js",
        assetFileNames: "assets/[name]-[hash][extname]"
      }
    }
  }
});
