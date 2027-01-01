// Builds the manuals into the product site (dist/docs) and the user manual into the app (web/public/manual), so the app's help
// opens it with no internet. The screens of each user manual page come from the app's own menu (web/src/app/apps.ts) and texts.
import { copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { basename, join, posix } from "node:path";
import { buildManual, copyAssets, listMarkdown } from "./docs.mjs";

const esc = (s) => String(s).replace(/[&<>"]/g, (x) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[x]);

/** The user manual's pages, in the order of the app's menu. Each page after the first two is one menu group of the app. */
export const USER_PAGES = [
  { section: ["Start", "መጀመሪያ"], items: ["index", "records", "me"] },
  { section: ["Operations", "ሥራዎች"], items: ["documents", "restaurant", "selling", "buying", "stock", "manufacturing", "fleet", "sugar"] },
  { section: ["Finance", "ፋይናንስ"], items: ["savings", "accounting", "cash", "reports"] },
  { section: ["People", "የሰው ኃይል"], items: ["hr", "payroll"] },
  { section: ["System", "ሥርዓት"], items: ["settings"] },
];

/** The developer manual: guides written for it, then the project's docs/ (docs/requirements is left out: bids and competitors). */
const DEV_PAGES = (root) => {
  const d = (f) => join(root, "docs", f), m = (f) => join(root, "website/manual/developer", f);
  return [
    { section: "Start", items: [[m("index.md"), "index.html"], [m("getting-started.md"), "getting-started.html"], [m("first-feature.md"), "first-feature.html"], [m("testing.md"), "testing.html"]] },
    { section: "Architecture", items: ["architecture", "tech-stack", "conventions", "platform", "plugin-architecture", "messaging", "frontend", "fiori-audit", "ethiopia"].map((f) => [d(`${f}.md`), `${f}.html`]) },
    { section: "Running Gebeta", items: ["deployment", "demo-data", "data-migration", "erpnext-integration", "scanner", "institutions"].map((f) => [d(`${f}.md`), `${f}.html`]) },
    { section: "Modules", items: listMarkdown(join(root, "docs/modules")).map((f) => [d(`modules/${f}`), `modules/${f.replace(/\.md$/, ".html")}`]) },
    { section: "Decisions (ADR)", items: listMarkdown(join(root, "docs/adr")).map((f) => [d(`adr/${f}`), `adr/${f.replace(/\.md$/, ".html")}`]) },
    { section: "Plans", items: ["roadmap", "open-work", "custom-features-inventory"].map((f) => [d(`${f}.md`), `${f}.html`]) },
  ].map((s) => ({ section: s.section, items: s.items.filter(([src]) => existsSync(src)).map(([src, out]) => ({ src, out })) }));
};

/** The screens of a menu group, from apps.ts and the app's texts, as a table in the page's language. */
function screensOf(root) {
  const apps = readFileSync(join(root, "web/src/app/apps.ts"), "utf8");
  const tiles = [...apps.matchAll(/\{ id: "([^"]+)", group: "([^"]+)", path: "([^"]+)", title: "([^"]+)", subtitle: "([^"]+)"/g)].map(([, id, group, path, title, subtitle]) => ({ id, group, path, title, subtitle }));
  const texts = { en: JSON.parse(readFileSync(join(root, "web/src/i18n/en.json"), "utf8")), am: JSON.parse(readFileSync(join(root, "web/src/i18n/am.json"), "utf8")) };
  const text = (lang, key) => key.split(".").reduce((o, k) => o?.[k], texts[lang]) ?? key;
  return {
    tiles,
    table: (group, lang) => {
      const rows = tiles.filter((x) => x.group === group);
      if (!rows.length) return "";
      const head = lang === "am" ? ["ገጽ", "ለምን ይጠቅማል"] : ["Screen", "What it is for"];
      return `<div class="table"><table class="screens"><thead><tr><th>${head[0]}</th><th>${head[1]}</th></tr></thead><tbody>${rows.map((x) => `<tr><td>${esc(text(lang, x.title))}</td><td>${esc(text(lang, x.subtitle))}</td></tr>`).join("")}</tbody></table></div>`;
    },
  };
}

const T = {
  en: { skip: "Skip to the text", menu: "Contents", search: "Search the manual", contents: "Contents", onPage: "On this page", prev: "Before", next: "Next", noResults: "Nothing found. Try other words." },
  am: { skip: "ወደ ጽሑፉ ይዝለሉ", menu: "ማውጫ", search: "በመመሪያው ውስጥ ይፈልጉ", contents: "ማውጫ", onPage: "በዚህ ገጽ", prev: "ቀዳሚ", next: "ቀጣይ", noResults: "ምንም አልተገኘም። ሌላ ቃል ይሞክሩ።" },
};

/**
 * The design notes in docs/ name the customer whose ERPNext app the sugar module was designed from. The repository keeps that, for whoever
 * works on the module; the published manual does not. The phrases are replaced here, and the build stops if the name is left anywhere.
 */
const CUSTOMER = /\bESIG\b|esig_|Sugar Industry Group/i;
const unnamed = (s) => s
  .replace(/ such as those of the Ethiopian Sugar Industry Group \(ESIG\)/g, "")
  .replace(/ESIG runs ERPNext with the app `esig_agriculture` \(([^,)]+)[^)]*\)/g, "A sugar company runs ERPNext with an agriculture app of its own ($1)")
  .replace(/`esig_agriculture` that ESIG uses/g, "the ERPNext agriculture app that the estate uses")
  .replace(/designed from the ESIG agriculture app/g, "designed from an ERPNext agriculture app in use")
  .replace(/ESIG's app/g, "The ERPNext app")
  .replace(/ESIG's /g, "the ERPNext app's ")
  .replace(/\(ESIG has /g, "(the estate studied has ")
  .replace(/with ESIG/g, "with the customer")
  .replace(/abbreviation \(e\.g\. `ESIG`\)/g, "abbreviation (e.g. `AFC`)")
  .replace(/`esig_agriculture`/g, "the ERPNext agriculture app");

/** Stops the build if a published file still names the customer. */
function checkUnnamed(dir) {
  const left = [];
  const walk = (d) => { for (const f of readdirSync(d, { withFileTypes: true })) { const p = join(d, f.name); if (f.isDirectory()) walk(p); else if (/\.(html|js|json)$/.test(f.name) && CUSTOMER.test(readFileSync(p, "utf8"))) left.push(p); } };
  if (existsSync(dir)) walk(dir);
  if (left.length) throw new Error(`The customer is named in the published manuals: ${left.join(", ")}. Add the phrase to unnamed() in website/src/manuals.mjs.`);
}

export function buildManuals({ here, dist, webPublic, company }) {
  const root = join(here, "..");
  const screens = screensOf(root);
  const userPages = (lang) => USER_PAGES.map((s) => ({ section: s.section[lang === "am" ? 1 : 0], items: s.items.map((slug) => ({ src: join(here, "manual/user", lang, `${slug}.md`), out: `${slug}.html`, slug })) }));
  const missing = USER_PAGES.flatMap((s) => s.items).flatMap((slug) => ["en", "am"].filter((l) => !existsSync(join(here, "manual/user", l, `${slug}.md`))).map((l) => `${l}/${slug}.md`));
  if (missing.length) throw new Error(`User manual pages missing: ${missing.join(", ")}`);
  const other = (lang) => (lang === "en" ? "am" : "en");
  const name = { en: "Gebeta user manual", am: "የገበታ የተጠቃሚ መመሪያ" };
  const foot = (lang) => esc(lang === "am" ? `ገበታ፣ በ${company}።` : `Gebeta, by ${company}.`);

  // 1. The user manual on the site, and 2. the same inside the app.
  const docs = join(dist, "docs");
  copyAssets(here, join(docs, "assets"));
  // The walkthroughs' screenshots (manual/user/img/<lang>) are copied next to the pages that show them.
  const pictures = (outDir) => (file, pageDir) => { const to = join(outDir, "img"); mkdirSync(to, { recursive: true }); copyFileSync(file, join(to, basename(file))); return posix.relative(pageDir, `img/${basename(file)}`); };
  for (const lang of ["en", "am"]) {
    const t = T[lang], extra = (p) => ({ screens: screens.table(p.slug, lang) });
    buildManual({ outDir: join(docs, "user", lang), pages: userPages(lang), extra,
      chrome: { lang, name: name[lang], t, assets: "../../assets", home: lang === "en" ? "../../index.html" : "../../am.html", foot: foot(lang), asset: pictures(join(docs, "user", lang)),
        links: [[lang === "en" ? "አማርኛ" : "English", (p, r) => `${r}/../${other(lang)}/${p.out}`, other(lang)], [lang === "en" ? "Developer manual" : "የገንቢ መመሪያ", "../../developer/index.html"], [lang === "en" ? "Gebeta website" : "የገበታ ድረ ገጽ", lang === "en" ? "../../../index.html" : "../../../am.html"]] } });
    if (webPublic) {
      buildManual({ outDir: join(webPublic, lang), pages: userPages(lang), extra,
        chrome: { lang, name: name[lang], t, assets: "../assets", home: "/", foot: foot(lang), asset: pictures(join(webPublic, lang)),
          links: [[lang === "en" ? "አማርኛ" : "English", (p, r) => `${r}/../${other(lang)}/${p.out}`, other(lang)], [lang === "en" ? "Back to Gebeta" : "ወደ ገበታ ይመለሱ", "/"]] } });
    }
  }
  if (webPublic) {
    copyAssets(here, join(webPublic, "assets"));
    // Which page of the manual a screen of the app has: its menu group (web/src/app/help.ts reads this).
    writeFileSync(join(webPublic, "pages.json"), JSON.stringify({ pages: USER_PAGES.flatMap((s) => s.items) }) + "\n");
  }

  // 3. The developer manual, from the guides and docs/. Local paths of a developer's machine are not published.
  const devOut = join(docs, "developer"), images = join(devOut, "images");
  buildManual({ outDir: devOut, pages: DEV_PAGES(root), rewrite: (s) => unnamed(s).replace(/\/home\/[^/\s`)]+\//g, "~/"),
    chrome: { lang: "en", name: "Gebeta developer manual", t: T.en, assets: "../assets", home: "../index.html", foot: foot("en"),
      asset: (file, pageDir) => { mkdirSync(images, { recursive: true }); copyFileSync(file, join(images, basename(file))); return posix.relative(pageDir, `images/${basename(file)}`); },
      links: [["User manual", "../user/en/index.html"], ["Gebeta website", "../../index.html"]] } });

  // 4. The manuals' front page, in each language.
  for (const lang of ["en", "am"]) {
    const am = lang === "am";
    const cards = am
      ? [["user/am/index.html", "የተጠቃሚ መመሪያ", "ገበታን በየቀኑ ለሚጠቀሙ ሠራተኞች፦ እያንዳንዱ ገጽ ምን እንደሚሠራና ሥራዎች እንዴት እንደሚከናወኑ።"], ["user/en/index.html", "User manual (English)", "የተጠቃሚ መመሪያው በእንግሊዝኛ።"], ["developer/index.html", "የገንቢ መመሪያ (በእንግሊዝኛ)", "ገበታን ለሚጭኑ፣ ለሚያስተዳድሩና ለሚያሳድጉ፦ አወቃቀሩ፣ ማስኬጃው፣ ሞጁሎቹ።"]]
      : [["user/en/index.html", "User manual", "For the people who use Gebeta every day: what each screen does and how to get the work done."], ["user/am/index.html", "የተጠቃሚ መመሪያ (አማርኛ)", "The user manual in Amharic."], ["developer/index.html", "Developer manual", "For those who install, run and extend Gebeta: the architecture, running it, the modules and the decisions."]];
    writeFileSync(join(docs, am ? "am.html" : "index.html"), `<!DOCTYPE html>
<html lang="${lang}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>${am ? "የገበታ መመሪያዎች" : "Gebeta manuals"}</title>
<link rel="icon" type="image/svg+xml" href="assets/mark.svg"><link rel="stylesheet" href="assets/docs.css"></head><body class="docs">
<header class="docs-top"><a class="brand" href="${am ? "../am.html" : "../index.html"}"><img src="assets/mark.svg" width="28" height="28" alt="">${am ? "ገበታ" : "Gebeta"}</a><nav class="docs-links" style="margin-left:auto;display:flex"><a href="${am ? "index.html" : "am.html"}" lang="${am ? "en" : "am"}">${am ? "English" : "አማርኛ"}</a></nav></header>
<main class="doc" style="margin:0 auto;padding:40px 24px"><h1>${am ? "የገበታ መመሪያዎች" : "Gebeta manuals"}</h1><p>${am ? "ለሚጠቀሙትም ለሚያለሙትም። ከገበታ ውስጥም ሆነ ከዚህ ድረ ገጽ መመሪያውን ማግኘት ይቻላል፦ በእያንዳንዱ ገጽ ላይ ያለው የእርዳታ (?) ቁልፍ የዚያን ገጽ መመሪያ ይከፍታል።" : "For those who use Gebeta and those who build on it. Inside Gebeta, the help (?) button at the top of every screen opens the user manual at the page for that screen."}</p>
<div class="cards">${cards.map(([href, h, p]) => `<a href="${href}"><b>${esc(h)}</b>${esc(p)}</a>`).join("")}</div></main>
<footer class="docs-foot">${foot(lang)}</footer></body></html>
`);
  }  checkUnnamed(docs);
  if (webPublic) checkUnnamed(webPublic);
}

export const cleanWebManual = (webPublic) => rmSync(webPublic, { recursive: true, force: true });
