// The manuals: the menu on a phone, the heading in view, and the search over every page and heading (search-index.js).
(() => {
  const button = document.querySelector(".menu-button"), menu = document.getElementById("docs-menu");
  button?.addEventListener("click", () => { const open = menu.classList.toggle("open"); button.setAttribute("aria-expanded", String(open)); });
  // Show the current page in a long menu by scrolling the menu alone, never the page.
  const here = menu?.querySelector("[aria-current]");
  if (menu && here && menu.scrollHeight > menu.clientHeight) menu.scrollTop = here.offsetTop - menu.clientHeight / 2;

  const toc = [...document.querySelectorAll(".doc-toc a")];
  if (toc.length && "IntersectionObserver" in window) {
    const seen = new Map();
    const watch = new IntersectionObserver((entries) => {
      for (const e of entries) seen.set(e.target.id, e.isIntersecting);
      const first = toc.find((a) => seen.get(a.hash.slice(1)));
      if (first) toc.forEach((a) => a.classList.toggle("on", a === first));
    }, { rootMargin: "-60px 0px -60% 0px" });
    toc.forEach((a) => { const h = document.getElementById(decodeURIComponent(a.hash.slice(1))); if (h) watch.observe(h); });
  }

  const input = document.getElementById("docs-search"), list = document.getElementById("docs-results");
  const data = window.DOCS_INDEX; if (!input || !data) return;
  const root = document.querySelector('script[src$="search-index.js"]').getAttribute("src").replace(/search-index\.js$/, "");
  const norm = (s) => s.toLocaleLowerCase();
  const esc = (s) => s.replace(/[&<>"]/g, (x) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[x]);
  const mark = (s, words) => words.reduce((h, w) => h.replace(new RegExp(`(${w.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")})`, "gi"), "<mark>$1</mark>"), esc(s));
  let active = -1;
  const show = () => {
    const words = norm(input.value).split(/\s+/).filter((w) => w.length > 1);
    if (!words.length) { list.hidden = true; return; }
    const hits = data.pages.map((p) => {
      const title = norm(p.t), head = norm(p.h ?? ""), text = norm(p.x);
      if (!words.every((w) => title.includes(w) || head.includes(w) || text.includes(w))) return null;
      return { p, score: words.reduce((n, w) => n + (head.includes(w) ? 4 : 0) + (title.includes(w) ? 2 : 0) + (text.includes(w) ? 1 : 0), 0) - (p.h ? 0 : 0.5) };
    }).filter(Boolean).sort((a, b) => b.score - a.score).slice(0, 12);
    active = -1;
    list.innerHTML = hits.length ? hits.map(({ p }) => {
      const at = p.x ? Math.max(0, norm(p.x).indexOf(words[0]) - 60) : 0;
      return `<li><a href="${root}${p.u}"><b>${mark(p.h ?? p.t, words)}</b>${p.h ? `<small>${esc(p.t)}</small>` : ""}<small>${mark((at ? "…" : "") + p.x.slice(at, at + 150), words)}</small></a></li>`;
    }).join("") : `<li class="none">${esc(data.empty)}</li>`;
    list.hidden = false;
  };
  input.addEventListener("input", show);
  input.addEventListener("keydown", (e) => {
    const links = [...list.querySelectorAll("a")];
    if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); active = (active + (e.key === "ArrowDown" ? 1 : -1) + links.length) % links.length; links.forEach((a, i) => a.classList.toggle("on", i === active)); links[active]?.scrollIntoView({ block: "nearest" }); }
    else if (e.key === "Enter" && links.length) location.href = (links[active] ?? links[0]).href;
    else if (e.key === "Escape") { input.value = ""; list.hidden = true; }
  });
  document.addEventListener("click", (e) => { if (!e.target.closest(".search")) list.hidden = true; });
  document.addEventListener("keydown", (e) => { if (e.key === "/" && document.activeElement !== input && !e.target.closest("input,textarea")) { e.preventDefault(); input.focus(); } });
})();
