import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, resolve } from "node:path";

// The full Material Symbols font is ~900 KB. Google Fonts serves only the icons named in
// `icon_names`, so the build lists every icon-like string in the app's source and asks for those.
// Over-listing is harmless (a few extra glyphs); a name missing from the list renders as text,
// so any lower_snake_case string literal or JSX text that is a real icon name is kept.
function sourceFiles(dir) {
  return readdirSync(dir).flatMap(name => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) return sourceFiles(path);
    return /\.(jsx?|html)$/.test(name) ? [path] : [];
  });
}

export function usedIconNames(root) {
  const known = new Set(
    readFileSync(resolve(root, "build/material-symbols-codepoints.txt"), "utf8")
      .split(/\r?\n/)
      .map(line => line.split(" ")[0])
      .filter(Boolean)
  );
  const used = new Set();
  const files = [...sourceFiles(resolve(root, "src")), resolve(root, "index.html")];
  for (const file of files) {
    const text = readFileSync(file, "utf8");
    for (const match of text.matchAll(/["'`>]\s*([a-z][a-z0-9_]*)\s*["'`<]/g)) {
      if (known.has(match[1])) used.add(match[1]);
    }
  }
  return [...used].sort();
}

export function iconSubsetPlugin() {
  let root = process.cwd();
  return {
    name: "material-symbols-subset",
    configResolved(config) {
      root = config.root;
    },
    transformIndexHtml: {
      order: "pre",
      handler(html) {
        const names = usedIconNames(root);
        return html.replace(
          /(family=Material\+Symbols\+Rounded:[^"&]+)/,
          `$1&icon_names=${names.join(",")}`
        );
      }
    }
  };
}
