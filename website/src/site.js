{
  // Same table as the payroll module: [up to, rate, deduction]
  const table = [[2000, 0, 0], [4000, 0.15, 300], [7000, 0.2, 500], [10000, 0.25, 850], [14000, 0.3, 1350], [Infinity, 0.35, 2050]];
  const $ = (id) => document.getElementById(id), money = (n) => n.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const work = () => {
    const basic = Math.min(Number($("basic").value.replace(/[^\d.]/g, "")) || 0, 1e8), [, rate, less] = table.find((r) => basic <= r[0]);
    const tax = basic * rate - less, pension = basic * 0.07, net = basic - tax - pension;
    for (const [id, v] of [["net", net], ["tax", tax], ["pen", pension], ["emp", basic * 0.11]]) $(id).textContent = money(v);
    for (const [id, v] of [["b-net", net], ["b-tax", tax], ["b-pen", pension]]) $(id).style.width = `${basic ? (v / basic) * 100 : 0}%`;
  };
  $("basic").addEventListener("input", work); $("calc").addEventListener("submit", (e) => e.preventDefault()); work();
  try {
    const am = document.documentElement.lang === "am", now = new Date();
    const part = Object.fromEntries(new Intl.DateTimeFormat("en-u-ca-ethiopic", { day: "numeric", month: "numeric", year: "numeric", timeZone: "Africa/Addis_Ababa" }).formatToParts(now).map((p) => [p.type, p.value]));
    const months = am ? ["መስከረም", "ጥቅምት", "ኅዳር", "ታኅሣሥ", "ጥር", "የካቲት", "መጋቢት", "ሚያዝያ", "ግንቦት", "ሰኔ", "ሐምሌ", "ነሐሴ", "ጳጉሜን"] : ["Meskerem", "Tikimt", "Hidar", "Tahsas", "Tir", "Yekatit", "Megabit", "Miyazya", "Ginbot", "Sene", "Hamle", "Nehase", "Pagume"];
    const year = (part.year || part.relatedYear).replace(/\D/g, ""), month = months[part.month - 1];
    if (month && year) { $("today").querySelector("b").textContent = am ? `${month} ${part.day} ቀን ${year}` : `${month} ${part.day}, ${year}`; $("today").hidden = false; }
  } catch { /* an old browser without the Ethiopian calendar shows no date */ }
}
{
  const $ = (id) => document.getElementById(id), calm = matchMedia("(prefers-reduced-motion: reduce)").matches;
  // Figures count up once, when they come into sight; the page itself already holds the final number.
  if (!calm && "IntersectionObserver" in window) {
    const watch = new IntersectionObserver((seen) => seen.filter((e) => e.isIntersecting).forEach(({ target: el }) => {
      watch.unobserve(el); const end = Number(el.dataset.n), t0 = performance.now();
      const step = (now) => { const k = Math.min(1, (now - t0) / 1100); el.textContent = Math.round(end * (1 - (1 - k) ** 3)).toLocaleString("en-US"); if (k < 1) requestAnimationFrame(step); }; requestAnimationFrame(step);
    }), { threshold: 0.6 });
    document.querySelectorAll("[data-n]").forEach((el) => watch.observe(el));
  }
  // Tour: the buttons move the row of screens, and swiping the row moves the buttons.
  const reel = document.querySelector(".reel"), shots = [...reel.children], tabs = [...document.querySelectorAll(".tabs button")];
  const left = (i) => Math.min(shots[i].offsetLeft - shots[0].offsetLeft, reel.scrollWidth - reel.clientWidth);
  const now = () => (reel.scrollLeft >= reel.scrollWidth - reel.clientWidth - 2 && aim === shots.length - 1 ? aim : shots.reduce((best, _, i) => (Math.abs(left(i) - reel.scrollLeft) < Math.abs(left(best) - reel.scrollLeft) ? i : best), 0));
  let aim = 0; const show = (i) => { aim = Math.max(0, Math.min(shots.length - 1, i)); reel.scrollTo({ left: left(aim), behavior: calm ? "auto" : "smooth" }); };
  const mark = () => { const i = now(); tabs.forEach((b, j) => (j === i ? b.setAttribute("aria-current", "true") : b.removeAttribute("aria-current"))); };
  tabs.forEach((b, i) => b.addEventListener("click", () => show(i))); reel.addEventListener("scroll", () => requestAnimationFrame(mark), { passive: true });
  reel.addEventListener("keydown", (e) => { const d = { ArrowRight: 1, ArrowLeft: -1 }[e.key]; if (d) { e.preventDefault(); show(now() + d); } });
  const big = $("big"); shots.forEach((s) => s.querySelector(".open").addEventListener("click", () => { const from = s.querySelector("img"), to = big.querySelector("img"); to.src = from.src; to.alt = from.alt; big.showModal(); }));
  big.addEventListener("click", (e) => e.target === big && big.close());

  // An order from the waiter to the kitchen and into the books.
  const T = window.T, money = (n) => n.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 }), cents = (n) => Math.round(n * 100) / 100;
  let order = T.dishes.map(() => 0), stage = 0; // 0 ordering, 1 sent, 2 cooking, 3 ready, 4 paid
  const row = (a, b, tag = "li") => { const e = document.createElement(tag === "li" ? "li" : "div"), x = document.createElement(tag === "li" ? "span" : "dt"), y = document.createElement(tag === "li" ? "b" : "dd"); x.textContent = a; y.textContent = b; e.append(x, y); return e; };
  const act = (b, text, on) => { b.hidden = !text; b.textContent = text || ""; b.disabled = !on; b.classList.toggle("next", !!(text && on)); };
  const sums = () => { const s = { net: 0, service: 0, vat: 0 }; order.forEach((q, i) => { const net = T.dishes[i][1] * q, service = cents(net * 0.1); s.net += net; s.service += service; s.vat += cents((net + service) * 0.15); }); return { ...s, total: cents(s.net + s.service + s.vat) }; };
  const draw = (changed = "all") => {
    const s = sums(), any = s.net > 0, lines = order.map((q, i) => [q, i]).filter(([q]) => q), full = (i) => cents(T.dishes[i][1] * order[i] * 1.1 * 1.15);
    if (changed !== "kitchen") $("o-lines").replaceChildren(...lines.map(([q, i]) => row(`${q} × ${T.dishes[i][0]}`, money(full(i)))));
    document.querySelector(".sum").hidden = !any; $("o-total").textContent = money(s.total); document.querySelectorAll("[data-dish]").forEach((b) => (b.disabled = stage > 0));
    $("o-state").textContent = [any ? "" : T.emptyOrder, T.stCook, T.stCook, T.stReady, T.stPaid][stage]; act($("o-act"), [T.send, T.pay, T.pay, T.pay, T.again][stage], stage === 0 ? any : stage > 2);
    if (stage === 1 || !stage) $("k-lines").replaceChildren(...(stage ? lines.map(([q, i]) => row(T.dishes[i][0], `× ${q}`)) : [])); if (stage === 3) $("k-lines").replaceChildren();
    $("k-state").textContent = stage === 0 || stage > 2 ? T.emptyCook : ""; act($("k-act"), [null, T.start, T.ready][stage], true);
    $("b-lines").replaceChildren(...(stage === 4 ? [[`1110 ${T.aCash}`, money(s.total)], [`4100 ${T.aSales}`, `−${money(s.net)}`], [`4100 ${T.aService}`, `−${money(s.service)}`], [`2300 ${T.aVat}`, `−${money(s.vat)}`]].map(([a, b]) => row(a, b, "dl")) : [])); $("b-state").textContent = stage === 4 ? "" : T.emptyBooks;
  };
  document.querySelectorAll("[data-dish]").forEach((b) => b.addEventListener("click", () => { if (order[b.dataset.dish] < 9) order[b.dataset.dish]++; draw(); }));
  $("o-act").addEventListener("click", () => { if (stage === 4) { order = order.map(() => 0); stage = 0; } else stage = stage ? 4 : 1; draw(); });
  $("k-act").addEventListener("click", () => { stage++; draw("kitchen"); }); draw();
}
