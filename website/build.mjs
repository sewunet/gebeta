// Builds the product site: dist/index.html (English) and dist/am.html (Amharic). Run: node website/build.mjs
import { cpSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import * as c from "./src/content.mjs";
const here = dirname(fileURLToPath(import.meta.url)), dist = join(here, "dist"), site = JSON.parse(readFileSync(join(here, "site.json"), "utf8"));
const esc = (s) => String(s).replace(/[&<>"]/g, (x) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[x]);

// The tray, drawn once: basket rim, injera with its eyes, a dish for each module.
let seed = 7; const rnd = () => ((seed = (seed * 16807) % 2147483647) / 2147483647);
const blob = (x, y, r, wobble = 0.09) => { const n = 9, p = Array.from({ length: n }, (_, i) => { const a = (i / n) * 2 * Math.PI, q = r * (1 + (rnd() - 0.5) * 2 * wobble); return [x + q * Math.cos(a), y + q * Math.sin(a)]; });
  const mid = (a, b) => `${((a[0] + b[0]) / 2).toFixed(1)} ${((a[1] + b[1]) / 2).toFixed(1)}`; return `M${mid(p[n - 1], p[0])}` + p.map((q, i) => `Q${q[0].toFixed(1)} ${q[1].toFixed(1)} ${mid(q, p[(i + 1) % n])}`).join("") + "Z"; };
const scatter = (n, x, y, r, f) => Array.from({ length: n }, () => { const a = rnd() * 6.283, d = r * Math.sqrt(rnd()); return f(x + d * Math.cos(a), y + d * Math.sin(a)); }).join("");
const tray = (l) => { seed = 7; const weave = [[288, "#e9b949", 16], [273, "#a3271d", 14], [260, "#f3e3bf", 10]].map(([r, col, w], i) => `<circle cx="300" cy="300" r="${r}" fill="none" stroke="${col}" stroke-width="${w}"/><circle cx="300" cy="300" r="${r}" fill="none" stroke="${["#2f7a3c", "#f3e3bf", "#7b3f1d"][i]}" stroke-width="${w}" stroke-dasharray="${[22, 11, 5][i]} ${[34, 17, 9][i]}"/>`).join("");
  const eyes = scatter(260, 300, 300, 246, (x, y) => `<circle cx="${x.toFixed(0)}" cy="${y.toFixed(0)}" r="${(1 + rnd() * 2.4).toFixed(1)}"/>`);
  const dishes = c.modules.map(([id, col, name], i) => { const a = (i / 10) * 2 * Math.PI - Math.PI / 2, x = 300 + 183 * Math.cos(a), y = 300 + 183 * Math.sin(a);
    return `<a href="#${id}" aria-label="${esc(name[l])}"><path d="${blob(x + 3, y + 7, 57)}" fill="#5a3a14" opacity=".28"/><path d="${blob(x, y, 55)}" fill="${col}"/><g fill="#fff" opacity=".2">${scatter(11, x - 8, y - 10, 34, (p, q) => `<ellipse cx="${p.toFixed(0)}" cy="${q.toFixed(0)}" rx="${(2 + rnd() * 5).toFixed(1)}" ry="2.2"/>`)}</g><g fill="#000" opacity=".16">${scatter(9, x + 6, y + 14, 34, (p, q) => `<circle cx="${p.toFixed(0)}" cy="${q.toFixed(0)}" r="${(2 + rnd() * 4).toFixed(1)}"/>`)}</g><text x="${x.toFixed(0)}" y="${(y + 5).toFixed(0)}"${name[l].length > 11 ? ' class="long"' : ""}>${esc(name[l])}</text></a>`; }).join("");
  return `<svg class="tray" viewBox="0 0 600 600" role="group" aria-label="${esc(c.t.tray[l])}"><ellipse cx="306" cy="318" rx="292" ry="282" fill="#06357c" opacity=".45"/>${weave}<circle cx="300" cy="300" r="255" fill="#e6cfa0"/><path d="M300 45a255 255 0 0 1 0 510 300 300 0 0 0 0-510" fill="#cfae74" opacity=".45"/><g fill="#b58f55" opacity=".5">${eyes}</g>${dishes}
<path d="${blob(304, 308, 84, 0.06)}" fill="#5a3a14" opacity=".28"/><path d="${blob(300, 300, 82, 0.06)}" fill="#fffaf0"/><g fill="#e8dcc2">${scatter(26, 300, 300, 66, (x, y) => `<circle cx="${x.toFixed(0)}" cy="${y.toFixed(0)}" r="${(2 + rnd() * 4).toFixed(1)}"/>`)}</g><text class="mid" x="300" y="313">ገበታ</text></svg>`; };

const page = (l) => { const t = Object.fromEntries(Object.entries(c.t).map(([k, v]) => [k, esc(v[l])])), lang = ["en", "am"][l], other = ["am.html", "index.html"][l], base = site.url.replace(/\/$/, "");
  const shot = (name, alt) => `<img src="img/${name}-${lang}.jpg" width="1280" height="800" loading="lazy" alt="${alt}">`;
  const contact = [["phone", site.phone, `tel:${site.phone.replace(/[^+\d]/g, "")}`], ["email", site.email, `mailto:${site.email}`], ["telegram", site.telegram, `https://t.me/${site.telegram.replace(/^@/, "")}`], ["address", site.address[lang]]].filter((x) => x[1]);
  return `<!DOCTYPE html>
<html lang="${lang}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>${t.title}</title>
<meta name="claude:search" content="Product website of Gebeta, business software for Ethiopian companies. A landing page with a drawn injera tray of ten modules, a salary and income tax calculator, product screens, questions and contact. English and Amharic. Also: ERP marketing site, homepage.">
<meta name="description" content="${t.description}"><meta property="og:title" content="${t.title}"><meta property="og:description" content="${t.description}"><meta property="og:type" content="website">${base ? `
<link rel="canonical" href="${base}/${l ? "am.html" : ""}"><link rel="alternate" hreflang="en" href="${base}/"><link rel="alternate" hreflang="am" href="${base}/am.html"><meta property="og:image" content="${base}/img/till-${lang}.jpg">` : ""}
<link rel="icon" type="image/svg+xml" href="mark.svg">
<link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Figtree:wght@400;600;800&family=Noto+Sans+Ethiopic:wght@400;600;800&display=swap">
<link rel="stylesheet" href="site.css"></head><body>
<header class="band top"><a class="brand" href="#main"><img src="mark.svg" width="36" height="36" alt="">${t.brand}</a>
<nav aria-label="${t.menu}"><a href="#modules">${t.navModules}</a><a href="#rules">${t.navRules}</a><a href="#for-restaurants">${t.navRest}</a><a href="#questions">${t.navAsk}</a><a href="#contact">${t.navContact}</a></nav><a class="lang" href="${other}" lang="${["am", "en"][l]}" hreflang="${["am", "en"][l]}">${t.other}</a></header>
<main id="main">
<section class="band hero"><div><h1>${t.h1}</h1><p>${t.lead}</p><p class="go"><a class="button" href="#contact">${t.demo}</a><a href="#modules">${t.see}</a></p><p id="today" hidden>${t.today} <b></b></p></div>${tray(l)}</section>
<section class="band" id="modules"><h2>${t.modulesH}</h2><p class="lead">${t.modulesP}</p><ul class="modules">${c.modules.map(([id, col, n, d]) => `<li id="${id}"><i style="background:${col}"></i><h3>${esc(n[l])}</h3><p>${esc(d[l])}</p></li>`).join("")}</ul></section>
<section class="band rules" id="rules"><div><h2>${t.rulesH}</h2><p class="lead">${t.rulesP}</p><form id="calc"><label for="basic">${t.basic}</label><input id="basic" inputmode="decimal" autocomplete="off" value="15,000"><output for="basic"><div class="bar" aria-hidden="true"><i id="b-net"></i><i id="b-tax"></i><i id="b-pen"></i></div><dl><div><dt>${t.net}</dt><dd id="net">10,750.00</dd></div><div><dt>${t.tax}</dt><dd id="tax">3,200.00</dd></div><div><dt>${t.pension}</dt><dd id="pen">1,050.00</dd></div></dl><p>${t.employer} <b id="emp">1,650.00</b> ${t.birr}</p></output><small>${t.calcNote}</small></form></div>
<dl class="law">${c.rules.map(([h, p]) => `<div><dt>${esc(h[l])}</dt><dd>${esc(p[l])}</dd></div>`).join("")}</dl></section>
<section class="band pair"><figure>${shot("payroll", t.payH)}<figcaption><h2>${t.payH}</h2><p>${t.payP}</p></figcaption></figure><figure>${shot("books", t.bookH)}<figcaption><h2>${t.bookH}</h2><p>${t.bookP}</p></figcaption></figure></section>
<section class="band rest" id="for-restaurants"><div class="intro"><div><h2>${t.restH}</h2><p class="lead">${t.restP}</p></div><ul>${c.restaurant.map((x) => `<li>${esc(x[l])}</li>`).join("")}</ul></div>
<div class="shots"><figure>${shot("till", t.till)}<figcaption>${t.till}</figcaption></figure><figure>${shot("kitchen", t.kitchen)}<figcaption>${t.kitchen}</figcaption></figure></div></section>
<section class="band"><h2>${t.stepsH}</h2><ol class="steps">${c.steps.map(([h, p, on]) => `<li><span aria-hidden="true">${on.map((id) => `<i style="background:${c.modules.find((m) => m[0] === id)[1]}"></i>`).join("")}</span><h3>${esc(h[l])}</h3><p>${esc(p[l])}</p></li>`).join("")}</ol></section>
<section class="band ask" id="questions"><h2>${t.askH}</h2><div>${c.questions.map(([q, a], i) => `<details${i ? "" : " open"}><summary>${esc(q[l])}</summary><p>${esc(a[l])}</p></details>`).join("")}</div></section>
<section class="band contact" id="contact"><div><h2>${t.contactH}</h2><p class="lead">${t.contactP}</p></div>${contact.length ? `<dl>${contact.map(([k, v, href]) => `<div><dt>${t[k]}</dt><dd>${href ? `<a href="${esc(href)}">${esc(v)}</a>` : esc(v)}</dd></div>`).join("")}</dl>` : `<p class="soon">${t.soon}</p>`}</section>
</main><footer class="band"><p>${t.by} ${esc(site.company)}</p><p>${t.sample}</p></footer>
<script src="site.js"></script></body></html>
`; };
rmSync(dist, { recursive: true, force: true }); mkdirSync(dist, { recursive: true }); cpSync(join(here, "src/img"), join(dist, "img"), { recursive: true });
for (const f of ["site.css", "site.js"]) cpSync(join(here, "src", f), join(dist, f)); cpSync(join(here, "../web/public/gebeta-mark.svg"), join(dist, "mark.svg"));
writeFileSync(join(dist, "index.html"), page(0)); writeFileSync(join(dist, "am.html"), page(1));
const empty = ["url", "phone", "email"].filter((k) => !site[k]); console.log(`Built ${dist}` + (empty.length ? `\nBefore the site opens, fill in website/site.json: ${empty.join(", ")}` : ""));
