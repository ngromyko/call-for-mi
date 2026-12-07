import { createHash } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";

// Google Fonts stylesheets block the first paint and need two extra connections. At build time this
// downloads the fonts into /assets/fonts/, puts the @font-face rules straight into the page and preloads
// the files needed for the first screen. If Google cannot be reached during the build, the links stay as they were.
const chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";

export function selfHostFontsPlugin() {
  let outDir = "";
  return {
    name: "self-host-google-fonts",
    apply: "build",
    configResolved(config) {
      outDir = resolve(config.root, config.build.outDir);
    },
    transformIndexHtml: {
      order: "post",
      async handler(html) {
        const links = [...html.matchAll(/<link href="(https:\/\/fonts\.googleapis\.com\/css2\?[^"]+)" rel="stylesheet">/g)];
        if (!links.length) return html;
        try {
          const preload = [];
          let css = "";
          for (const [tag, href] of links) {
            const response = await fetch(href.replaceAll("&amp;", "&"), { headers: { "User-Agent": chrome } });
            if (!response.ok) throw new Error(`${response.status} for ${href}`);
            let sheet = await response.text();
            for (const [, url] of [...sheet.matchAll(/url\((https:\/\/fonts\.gstatic\.com\/[^)]+)\)/g)]) {
              const font = Buffer.from(await (await fetch(url)).arrayBuffer());
              const name = `assets/fonts/${createHash("sha256").update(font).digest("hex").slice(0, 16)}.woff2`;
              mkdirSync(resolve(outDir, "assets/fonts"), { recursive: true });
              writeFileSync(resolve(outDir, name), font);
              sheet = sheet.replace(url, `/${name}`);
            }
            // The first screen needs the icon font and Manrope's Latin and Cyrillic letters.
            for (const [, subset, body] of sheet.matchAll(/(?:\/\* ([a-z-]+) \*\/\s*)?@font-face\s*\{([^}]*)\}/g)) {
              const file = body.match(/url\((\/assets\/fonts\/[^)]+)\)/)?.[1];
              const wanted = body.includes("Material Symbols") || subset === "latin" || subset === "cyrillic";
              if (file && wanted && !preload.includes(file)) preload.push(file);
            }
            css += sheet.replace(/\/\*[^*]*\*\//g, "").replace(/\s+/g, " ");
            // The rules go where the first Google link was: before the app's own stylesheet, so the app's
            // .material-symbols-rounded overrides (icon sizes, grid centring inside round badges) still win.
            html = html.replace(tag, tag === links[0][0] ? "<!--self-hosted-fonts-->" : "");
          }
          const fonts = `${preload.map(file => `<link rel="preload" href="${file}" as="font" type="font/woff2" crossorigin>`).join("\n  ")}\n  <style>${css.trim()}</style>`;
          html = html
            .replace(/\s*<link rel="preconnect" href="https:\/\/fonts\.g[^>]+>/g, "")
            .replace("<!--self-hosted-fonts-->", fonts);
          return html;
        } catch (error) {
          console.warn(`[self-host-google-fonts] kept Google Fonts links: ${error.message}`);
          return html;
        }
      }
    }
  };
}
