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
