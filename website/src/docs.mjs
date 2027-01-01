// The manuals: the user manual (English and Amharic, website/manual/user) and the developer manual (English: website/manual/developer
// and the project's docs/). Markdown to HTML with no dependencies, a menu, the page before and after, and a search over every heading.
import { cpSync, existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { dirname, join, posix, relative, resolve } from "node:path";

const esc = (s) => String(s).replace(/[&<>"]/g, (x) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[x]);
const slug = (s) => s.toLowerCase().replace(/<[^>]+>|`|\*/g, "").replace(/[^\p{L}\p{N}]+/gu, "-").replace(/^-|-$/g, "") || "section";
const plain = (html) => html.replace(/<a class="anchor"[^>]*>#<\/a>/g, "").replace(/<\/?(strong|em|code|a|b|i|kbd|span|mark|small)\b[^>]*>/g, "").replace(/<[^>]+>/g, " ").replace(/&[a-z]+;/g, " ").replace(/\s+/g, " ").trim();

/** Inline Markdown: code, images, links, bold, italic. `link(href)` gives the address to use, or null to show the text alone. */
function inline(text, link) {
  const codes = [];
  let s = esc(text).replace(/`([^`]+)`/g, (_, c) => `\u0000${codes.push(c) - 1}\u0000`);
  s = s.replace(/!\[([^\]]*)\]\(([^)\s]+)\)/g, (_, alt, src) => { const to = link(src.replace(/&amp;/g, "&")); return to ? `<img src="${esc(to)}" alt="${alt}" loading="lazy">` : alt; });
  s = s.replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, (_, label, href) => { const to = link(href.replace(/&amp;/g, "&")); return to ? `<a href="${esc(to)}"${/^https?:/.test(to) ? ' rel="noopener"' : ""}>${label}</a>` : label; });
  s = s.replace(/\*\*([^*]+)\*\*/g, "<strong>$1</strong>").replace(/(^|[\s(])\*([^*\s][^*]*)\*(?=[\s).,;:!?]|$)/g, "$1<em>$2</em>");
  return s.replace(/\u0000(\d+)\u0000/g, (_, i) => `<code>${codes[Number(i)]}</code>`);
}

/** Markdown blocks to HTML, with the headings (h2, h3) for the menu of the page and the search. */
export function markdown(source, link, extra = {}) {
  const lines = source.replace(/\r/g, "").split("\n"), out = [], headings = [], ids = new Set();
  let title = null;
  const heading = (level, text) => {
    let id = slug(text); for (let n = 2; ids.has(id); n++) id = `${slug(text)}-${n}`; ids.add(id);
    const html = inline(text, link);
    if (level === 1 && !title) title = plain(html);
    if (level <= 3 && level > 1) headings.push({ level, id, text: plain(html) });
    return `<h${level} id="${id}">${html}${level > 1 ? `<a class="anchor" href="#${id}" aria-label="#">#</a>` : ""}</h${level}>`;
  };
  const isList = (l) => /^\s*([-*]|\d+\.)\s+/.test(l);
  const indentOf = (l) => l.match(/^\s*/)[0].length;
  const list = (start) => { // returns [html, next index]
    const base = indentOf(lines[start]), ordered = /^\s*\d+\./.test(lines[start]), items = [];
    let i = start;
    while (i < lines.length) {
      const l = lines[i];
      if (l.trim() === "") { if (i + 1 < lines.length && (indentOf(lines[i + 1]) > base || (isList(lines[i + 1]) && indentOf(lines[i + 1]) === base))) { i++; continue; } break; }
      if (isList(l) && indentOf(l) === base) { items.push({ text: [l.replace(/^\s*([-*]|\d+\.)\s+/, "")], sub: [] }); i++; continue; }
      if (isList(l) && indentOf(l) > base) { const [html, next] = list(i); items.at(-1).sub.push(html); i = next; continue; }
      if (indentOf(l) > base && items.length) { items.at(-1).text.push(l.trim()); i++; continue; }
      break;
    }
    const tag = ordered ? "ol" : "ul";
    return [`<${tag}>${items.map((x) => `<li>${inline(x.text.join(" "), link)}${x.sub.join("")}</li>`).join("")}</${tag}>`, i];
  };
  const cells = (l) => l.trim().replace(/^\||\|$/g, "").split(/(?<!\\)\|/).map((c) => c.trim().replace(/\\\|/g, "|"));
  let i = 0;
  if (lines[0] === "---") { i = lines.indexOf("---", 1) + 1; } // front matter is read by the caller
  while (i < lines.length) {
    const l = lines[i];
    if (l.trim() === "") { i++; continue; }
    if (/^```/.test(l)) { const lang = l.slice(3).trim(), body = []; i++; while (i < lines.length && !/^```/.test(lines[i])) body.push(lines[i++]); i++;
      out.push(`<pre${lang ? ` data-lang="${esc(lang)}"` : ""}><code>${esc(body.join("\n"))}</code></pre>`); continue; }
    const h = l.match(/^(#{1,4})\s+(.*)$/); if (h) { out.push(heading(h[1].length, h[2])); i++; continue; }
    if (/^\{\{(\w+)\}\}$/.test(l.trim())) { const k = l.trim().slice(2, -2); out.push(extra[k] ?? ""); i++; continue; }
    if (/^(---|\*\*\*)\s*$/.test(l)) { out.push("<hr>"); i++; continue; }
    if (/^\s*\|/.test(l) && /^\s*\|?\s*:?-{3,}/.test(lines[i + 1] ?? "")) {
      const head = cells(l); i += 2; const rows = [];
      while (i < lines.length && /^\s*\|/.test(lines[i])) rows.push(cells(lines[i++]));
      out.push(`<div class="table"><table><thead><tr>${head.map((c) => `<th>${inline(c, link)}</th>`).join("")}</tr></thead><tbody>${rows.map((r) => `<tr>${r.map((c) => `<td>${inline(c, link)}</td>`).join("")}</tr>`).join("")}</tbody></table></div>`); continue; }
    if (/^>/.test(l)) { const body = []; while (i < lines.length && /^>/.test(lines[i])) body.push(lines[i++].replace(/^>\s?/, ""));
      const kind = body[0]?.match(/^\*\*(Note|Tip|Warning|ማስታወሻ|ምክር|ጥንቃቄ)\b/)?.[1];
      out.push(`<blockquote${kind ? ` class="${({ ማስታወሻ: "note", ምክር: "tip", ጥንቃቄ: "warning" })[kind] ?? kind.toLowerCase()}"` : ""}>${markdown(body.join("\n"), link, extra).html}</blockquote>`); continue; }
    if (isList(l)) { const [html, next] = list(i); out.push(html); i = next; continue; }
    if (/^<\/?[a-z]/i.test(l)) { out.push(l); i++; continue; }
    const para = []; while (i < lines.length && lines[i].trim() !== "" && !/^(#{1,4}\s|```|>|\s*\|)/.test(lines[i]) && !(isList(lines[i]) && para.length === 0)) { if (isList(lines[i])) break; para.push(lines[i++].trim()); }
    out.push(`<p>${inline(para.join(" "), link)}</p>`);
  }
  return { html: out.join("\n"), headings, title };
}

const front = (source) => {
  if (!source.startsWith("---\n")) return {};
  const end = source.indexOf("\n---", 4);
  return Object.fromEntries(source.slice(4, end).split("\n").filter(Boolean).map((l) => [l.slice(0, l.indexOf(":")).trim(), l.slice(l.indexOf(":") + 1).trim()]));
};

/**
 * One manual into `outDir`: `pages` is the menu, [{ section, items: [{ src, out, title? }] }], `out` relative to `outDir`. `chrome` gives
 * the language, the texts of the page frame and where the frame's links go. Returns the pages written.
 */
export function buildManual({ outDir, pages, chrome, extra = () => ({}), rewrite = (s) => s }) {
  const all = pages.flatMap((s) => s.items.map((p) => ({ ...p, section: s.section })));
  const bySource = new Map(all.map((p) => [resolve(p.src), p]));
  const read = all.map((p) => { const source = rewrite(readFileSync(p.src, "utf8")); return { ...p, source, meta: front(source) }; });
  const built = read.map((p) => {
    const here = posix.dirname(p.out);
    const link = (href) => {
      if (/^(https?:|mailto:|tel:)/.test(href)) return href;
      if (href.startsWith("#")) return href;
      const [path, hash] = href.split("#");
      const target = bySource.get(resolve(dirname(p.src), path));
      if (target) return posix.relative(here, target.out) + (hash ? `#${hash}` : "") || posix.basename(target.out);
      if (/\.(png|jpe?g|svg|gif|webp)$/i.test(path) && existsSync(resolve(dirname(p.src), path))) return chrome.asset?.(resolve(dirname(p.src), path), here) ?? null;
      return null; // a file outside the manual: the text alone
    };
    const r = markdown(p.source, link, extra(p));
    return { ...p, ...r, title: p.meta.title ?? r.title ?? p.out };
  });
  const index = [];
  built.forEach((p, n) => {
    const here = posix.dirname(p.out), to = (out) => posix.relative(here, out) || posix.basename(out), root = posix.relative(here, ".") || ".";
    const menu = pages.map((s) => `<li><span>${esc(s.section)}</span><ul>${s.items.map((it) => { const q = built.find((b) => b.out === it.out);
      return `<li><a href="${to(it.out)}"${it.out === p.out ? ' aria-current="page"' : ""}>${esc(q.title)}</a></li>`; }).join("")}</ul></li>`).join("");
    const toc = p.headings.filter((h) => h.level === 2);
    const prev = built[n - 1], next = built[n + 1];
    const html = `<!DOCTYPE html>
<html lang="${chrome.lang}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>${esc(p.title)} · ${esc(chrome.name)}</title><meta name="description" content="${esc(plain(p.html).slice(0, 160))}">
<link rel="icon" type="image/svg+xml" href="${root}/${chrome.assets}/mark.svg"><link rel="stylesheet" href="${root}/${chrome.assets}/docs.css"></head>
<body class="docs"><a class="skip" href="#doc">${esc(chrome.t.skip)}</a>
<header class="docs-top"><button type="button" class="menu-button" aria-controls="docs-menu" aria-expanded="false">${esc(chrome.t.menu)}</button>
<a class="brand" href="${/^(\/|https?:)/.test(chrome.home) ? chrome.home : `${root}/${chrome.home}`}"><img src="${root}/${chrome.assets}/mark.svg" width="28" height="28" alt="">${esc(chrome.name)}</a>
<form class="search" role="search" onsubmit="return false"><input type="search" id="docs-search" placeholder="${esc(chrome.t.search)}" aria-label="${esc(chrome.t.search)}" autocomplete="off"><ol id="docs-results" hidden></ol></form>
<nav class="docs-links">${(chrome.links ?? []).map(([label, href, lang]) => `<a href="${typeof href === "function" ? href(p, root) : /^(\/|https?:)/.test(href) ? href : `${root}/${href}`}"${lang ? ` lang="${lang}" hreflang="${lang}"` : ""}>${esc(label)}</a>`).join("")}</nav></header>
<div class="docs-body"><nav id="docs-menu" class="docs-menu" aria-label="${esc(chrome.t.contents)}"><ul>${menu}</ul></nav>
<main id="doc" class="doc">${p.html}
<nav class="pager">${prev ? `<a rel="prev" href="${to(prev.out)}"><small>${esc(chrome.t.prev)}</small>${esc(prev.title)}</a>` : "<span></span>"}${next ? `<a rel="next" href="${to(next.out)}"><small>${esc(chrome.t.next)}</small>${esc(next.title)}</a>` : ""}</nav></main>
${toc.length > 2 ? `<aside class="doc-toc" aria-label="${esc(chrome.t.onPage)}"><b>${esc(chrome.t.onPage)}</b><ul>${toc.map((h) => `<li><a href="#${h.id}">${esc(h.text)}</a></li>`).join("")}</ul></aside>` : ""}</div>
<footer class="docs-foot">${chrome.foot}</footer>
<script src="${root}/search-index.js"></script><script src="${root}/${chrome.assets}/docs.js"></script></body></html>
`;
    mkdirSync(join(outDir, here), { recursive: true });
    writeFileSync(join(outDir, p.out), html);
    const words = plain(p.html);
    index.push({ t: p.title, u: p.out, x: words.slice(0, 240) });
    for (const h of p.headings) index.push({ t: p.title, h: h.text, u: `${p.out}#${h.id}`, x: sectionText(p.html, h.id) });
  });
  writeFileSync(join(outDir, "search-index.js"), `window.DOCS_INDEX=${JSON.stringify({ empty: chrome.t.noResults, pages: index }).replace(/</g, "\\u003c")};\n`);
  return built;
}

/** The text under a heading, up to the next heading, for the search. */
const sectionText = (html, id) => { const at = html.indexOf(`id="${id}"`); if (at < 0) return ""; const rest = html.slice(html.indexOf(">", at) + 1); const end = rest.search(/<h[1-4] /); return plain(end < 0 ? rest : rest.slice(0, end)).slice(0, 400); };

export function copyAssets(here, to) {
  mkdirSync(to, { recursive: true });
  for (const f of ["docs.css", "docs.js"]) cpSync(join(here, "src", f), join(to, f));
  cpSync(join(here, "../web/public/gebeta-mark.svg"), join(to, "mark.svg"));
}

export const listMarkdown = (dir) => readdirSync(dir).filter((f) => f.endsWith(".md")).sort();
export { relative };
