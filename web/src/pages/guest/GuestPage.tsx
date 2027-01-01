import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { answered, call, change, choose, GuestError, pays, type Answer, type Chosen, type GuestMenu, type Kind, type Sent } from "./guest";
import type { PublicPage } from "../../lib/publicAddress";

const birr = (n: number) => n.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const stored = (key: string): Sent[] => { try { return JSON.parse(localStorage.getItem(key) ?? "[]") as Sent[]; } catch { return []; } };

/** What a guest sees who scans the code on the table: the menu, and buttons to order, call the waiter and ask for the bill. No account. */
export function GuestPage({ page }: { page: PublicPage }) {
  const { code } = page;
  const { t, i18n } = useTranslation();
  const amharic = i18n.language === "am";
  const nameOf = (d: { name: string; amharicName?: string }) => (amharic && d.amharicName ? d.amharicName : d.name);
  const key = `gebeta.guest.${code}`;
  const [menu, setMenu] = useState<GuestMenu>();
  const [gone, setGone] = useState<"gone" | "offline">();
  const [chosen, setChosen] = useState<Chosen[]>([]);
  const [sent, setSent] = useState<Sent[]>(() => answered(stored(key), [], Date.now()));
  const [section, setSection] = useState("");
  const [guests, setGuests] = useState(2);
  const [problem, setProblem] = useState<string>();
  const [unsure, setUnsure] = useState<{ body: { id: string; kind: Kind }; text: string }>(); // no answer came: the same request is sent again
  const [busy, setBusy] = useState(false);

  const load = useCallback(() => call<GuestMenu>(page, "").then((m) => { setMenu(m); setGone(undefined); document.title = m.outlet; })
    .catch((e: unknown) => setGone(e instanceof GuestError && e.status === 404 ? "gone" : "offline")), [page]);
  useEffect(() => { void load(); const timer = setInterval(() => void load(), 60_000); return () => clearInterval(timer); }, [load]);
  useEffect(() => { document.documentElement.lang = i18n.language; }, [i18n.language]);
  useEffect(() => localStorage.setItem(key, JSON.stringify(sent)), [key, sent]);

  const waiting = sent.filter((s) => s.status === "Waiting").map((s) => s.id).join(",");
  useEffect(() => {
    if (!waiting) return;
    const look = () => call<Answer[]>(page, `/requests?${waiting.split(",").map((id) => `ids=${id}`).join("&")}`).then((a) => setSent((all) => answered(all, a, Date.now()))).catch(() => undefined);
    const timer = setInterval(look, 6_000);
    return () => clearInterval(timer);
  }, [page, waiting]);

  const send = async (body: { id: string; kind: Kind }, text: string) => {
    setBusy(true); setProblem(undefined);
    try {
      const a = await call<Answer>(page, "/requests", body);
      setUnsure(undefined);
      if (a.status === "Closed" || a.status === "Changed" || a.status === "TooMany") {
        setProblem(t(`guest.${a.status}`));
        if (a.status !== "TooMany") void load();
        return;
      }
      setSent((all) => [{ id: a.id, kind: body.kind, at: Date.now(), text, status: a.status, reason: a.reason }, ...all.filter((s) => s.id !== a.id)]);
      if (body.kind === "Order") { setChosen([]); window.scrollTo({ top: 0 }); }
    } catch (e) {
      const refused = e instanceof GuestError && e.status < 500;
      setUnsure(refused ? undefined : { body, text });
      setProblem(t(refused ? "guest.Changed" : "guest.unsure"));
    } finally { setBusy(false); }
  };
  const order = () => {
    if (unsure) { void send(unsure.body, unsure.text); return; }
    const dishes = chosen.map((c) => ({ itemId: c.dish.itemId, quantity: c.quantity, addOns: c.addOns.map((a) => a.name), note: c.note.trim() || null }));
    void send({ id: crypto.randomUUID?.() ?? randomId(), kind: "Order", guests, dishes } as { id: string; kind: Kind }, chosen.map((c) => `${c.quantity} × ${nameOf(c.dish)}`).join(", "));
  };
  const ask = (kind: Kind) => void send({ id: crypto.randomUUID?.() ?? randomId(), kind, guests } as { id: string; kind: Kind }, "");

  const languages = <div className="guest-languages" role="group" aria-label="Language / ቋንቋ">{(["am", "en"] as const).map((l) =>
    <button key={l} type="button" className={i18n.language === l ? "" : "secondary"} aria-pressed={i18n.language === l} onClick={() => { localStorage.setItem("gebeta.guest.language", l); void i18n.changeLanguage(l); }}>{l === "am" ? "አማርኛ" : "English"}</button>)}</div>;
  if (!menu) return <main className="guest"><header>{languages}</header><p role="status">{gone ? t(`guest.${gone}`) : t("common.loading")}</p></main>;
  const frozen = busy || !!unsure;
  const shown = menu.dishes.filter((d) => !section || d.section === section);
  return (
    <main className="guest">
      <header><div><h1>{menu.outlet}</h1><p>{t("rest.table")} {menu.table}</p></div>{languages}</header>
      {gone && <p className="guest-note" role="status">{t(`guest.${gone}`)}</p>}
      {!menu.isOpen && <p className="guest-note">{t("guest.Closed")}</p>}
      {menu.fast && <p className="guest-note">{t("rest.fastToday", { fast: nameOf(menu.fast) })}</p>}
      {sent.length > 0 && <ul className="guest-sent" aria-live="polite">{sent.map((s) => (
        <li key={s.id} className={s.status.toLowerCase()}><span><strong>{t(`guest.kind.${s.kind}`)}</strong>{s.text && <small>{s.text}</small>}</span>
          <span>{t(s.kind !== "Order" && s.status === "Accepted" ? "guest.coming" : `guest.status.${s.status}`)}{s.status === "Refused" && s.reason && <small>{s.reason}</small>}</span></li>))}</ul>}
      {menu.isOpen && <div className="guest-ask">
        <button type="button" className="secondary" disabled={frozen} onClick={() => ask("Waiter")}>{t("guest.callWaiter")}</button>
        <button type="button" className="secondary" disabled={frozen} onClick={() => ask("Bill")}>{t("guest.askBill")}</button></div>}

      <nav className="order-tabs" aria-label={t("rest.sections")}>
        <button type="button" className={section ? "secondary" : ""} aria-pressed={!section} onClick={() => setSection("")}>{t("ui.all")}</button>
        {menu.sections.map((s) => <button key={s.name} type="button" className={s.name === section ? "" : "secondary"} aria-pressed={s.name === section} onClick={() => setSection(s.name)}>{nameOf(s)}</button>)}</nav>
      <ul className="guest-dishes">{shown.map((d) => (
        <li key={d.itemId} className={d.isFasting ? "fasting" : ""}>
          <span><strong>{nameOf(d)}</strong>{d.isFasting && <small>{t("rest.fasting")}</small>}</span><span className="num">{birr(d.pays)}</span>
          {menu.isOpen && <button type="button" disabled={d.isSoldOut || frozen} aria-label={`${t("rest.more")}: ${nameOf(d)}`} onClick={() => setChosen(choose(chosen, d, randomId()))}>{d.isSoldOut ? t("rest.soldOut") : "+"}</button>}
        </li>))}</ul>
      <p className="muted small">{t("guest.pricesInclude")}</p>

      {chosen.length > 0 && <a className="guest-jump" href="#order">{t("guest.yourOrder")} · {birr(pays(chosen))} ↓</a>}
      {(chosen.length > 0 || problem) && <section id="order" className="guest-cart" aria-label={t("guest.yourOrder")}>
        {chosen.length > 0 && <><h2>{t("guest.yourOrder")}</h2>
          <ul>{chosen.map((c) => {
            const addOns = menu.sections.find((s) => s.name === c.dish.section)?.addOns ?? [];
            const set = (patch: Partial<Chosen>) => setChosen(chosen.map((x) => (x.key === c.key ? { ...x, ...patch } : x)));
            return <li key={c.key}>
              <div className="guest-line"><button type="button" className="secondary" disabled={frozen} aria-label={`${t("rest.less")}: ${nameOf(c.dish)}`} onClick={() => setChosen(change(chosen, c.key, -1))}>−</button>
                <b>{c.quantity}</b><button type="button" className="secondary" disabled={frozen} aria-label={`${t("rest.more")}: ${nameOf(c.dish)}`} onClick={() => setChosen(change(chosen, c.key, 1))}>+</button>
                <span>{nameOf(c.dish)}</span><span className="num">{birr(pays([c]))}</span></div>
              <details><summary>{[...c.addOns.map(nameOf), c.note].filter(Boolean).join(", ") || t("guest.extras")}</summary>
                {addOns.map((a) => <label key={a.name} className="check"><input type="checkbox" disabled={frozen} checked={c.addOns.includes(a)}
                  onChange={(e) => set({ addOns: e.target.checked ? [...c.addOns, a] : c.addOns.filter((x) => x !== a) })} /> {nameOf(a)} (+{birr(a.pays)})</label>)}
                <label>{t("rest.note")}<input maxLength={140} disabled={frozen} value={c.note} placeholder={t("rest.noteExample")} onChange={(e) => set({ note: e.target.value })} /></label></details>
            </li>;
          })}</ul>
          {!sent.some((s) => s.kind === "Order" && s.status === "Accepted") && <label className="guest-count">{t("rest.guests")}<input type="number" inputMode="numeric" min={1} max={100} disabled={frozen} value={guests}
            onChange={(e) => setGuests(Math.min(100, Math.max(1, Number(e.target.value) || 1)))} /></label>}</>}
        {problem && <p className="guest-note" role="alert">{problem}</p>}
        {(chosen.length > 0 || unsure) && <button type="button" className="order-send" disabled={busy || !menu.isOpen} onClick={order}>{t(unsure ? "rest.sendAgain" : "guest.send")}{chosen.length > 0 && ` · ${birr(pays(chosen))}`}</button>}
        <p className="muted small">{t("guest.waiterAccepts")}</p>
      </section>}
    </main>
  );
}

/** For phones on a plain http address inside the restaurant, where the browser has no randomUUID. */
function randomId(): string {
  const b = crypto.getRandomValues(new Uint8Array(16));
  b[6] = (b[6]! & 0x0f) | 0x40; b[8] = (b[8]! & 0x3f) | 0x80;
  const h = [...b].map((x) => x.toString(16).padStart(2, "0")).join("");
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}
