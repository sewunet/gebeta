import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { ChefHat, LogOut, Printer, Undo2, Volume2, VolumeX } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put } from "../../lib/api";
import { can, type KitchenTicketDto } from "../../lib/types";
import { ScreenButtons, ring, useAwake, useDeviceSwitch, useNow } from "../restaurant/device";
import { nextStatus, printKey, urgency } from "../restaurant/kitchen";
import { minutesSince } from "../restaurant/order";
import { OutletPicker, clock, useDishName, useOutlet } from "../restaurant/outlet";
import { usePaper } from "../restaurant/paper";
import { elapsed, spread, toCook } from "../pos/pos";
import "../pos/screen.css";
import "./kds.css";

const STATION = "gebeta.station", SOUND = "gebeta.kitchen.sound", PRINT = "gebeta.kitchen.print", PRINTED = "gebeta.kitchen.printed", DONE = "gebeta.kitchen.done";
const readPrinted = (): string[] => { try { return JSON.parse(localStorage.getItem(PRINTED) ?? "[]") as string[]; } catch { return []; } };

const readDone = (): string[] => { try { return JSON.parse(localStorage.getItem(DONE) ?? "[]") as string[]; } catch { return []; } };

/** How high a ticket will be, near enough to deal the tickets out evenly. */
const height = (x: KitchenTicketDto) => 180 + x.lines.reduce((sum, l) => sum + 47 + 25 * (l.addOns.length + (l.note ? 1 : 0)), 0) + (x.note ? 30 : 0);

/** As many columns as fit, and the element they are in. */
function useColumns(width: number) {
  const [element, setElement] = useState<HTMLElement | null>(null);
  const [columns, setColumns] = useState(1);
  useLayoutEffect(() => {
    if (!element) return;
    const measure = () => setColumns(Math.max(1, Math.floor(element.clientWidth / width)));
    measure();
    const watch = new ResizeObserver(measure);
    watch.observe(element);
    return () => watch.disconnect();
  }, [element, width]);
  return [setElement, columns] as const;
}

/** The kitchen display: a board of its own for the screen on the wall. Tickets, the oldest first, moved on with one tap or the keys 1 to 9. */
export function Kds() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const { outlet, outlets, choose } = useOutlet();
  const [chosen, setChosen] = useState(() => localStorage.getItem(STATION) ?? "");
  const [sound, setSound] = useDeviceSwitch(SOUND);
  const [autoPrint, setAutoPrint] = useDeviceSwitch(PRINT);
  const [done, setDone] = useState<ReadonlySet<string>>(() => new Set(readDone()));
  const [boardRef, columns] = useColumns(310);
  const now = useNow(1_000);
  useAwake();
  const station = outlet?.stations.find((s) => s.id === chosen);
  const key = ["kitchen", outlet?.id];
  const tickets = useQuery({
    queryKey: key, queryFn: () => api<KitchenTicketDto[]>(`/api/restaurant/outlets/${outlet!.id}/kitchen`), enabled: !!outlet, refetchInterval: 4_000, refetchIntervalInBackground: true,
  });
  const move = useMutation({
    mutationFn: ({ ticket, status }: { ticket: KitchenTicketDto; status: string }) => put<KitchenTicketDto>(`/api/restaurant/orders/${ticket.orderId}/tickets/${ticket.id}`, { status }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ["kitchen"] }),
  });
  const nameOf = useDishName();
  const all = tickets.data;
  const shown = all?.filter((x) => !station || x.stationId === station.id);
  const board = shown?.filter((x) => x.status !== "Ready" || x.allCancelled) ?? [];
  const ready = shown?.filter((x) => x.status === "Ready" && !x.allCancelled) ?? [];
  const busy = (x: KitchenTicketDto) => move.isPending && move.variables.ticket.id === x.id;
  const forward = (x: KitchenTicketDto) => { if (!busy(x)) move.mutate({ ticket: x, status: nextStatus(x) }); };

  // Dishes tapped as done on this screen: a help for the cook, nobody else sees it.
  const tap = (id: string) => {
    const next = new Set(done);
    if (!next.delete(id)) next.add(id);
    localStorage.setItem(DONE, JSON.stringify([...next].slice(-500)));
    setDone(next);
  };

  const { print: printSlips, sheet } = usePaper();
  const print = (list: KitchenTicketDto[]) => printSlips(list.map((x) => (
    <section key={x.id}>
      <h1>{x.station}</h1>
      <h2>{place(x)}</h2>
      <p>{x.orderNumber} / {x.round} · {clock(x.sentAt)}<br />{[x.waiter, x.guestName].filter(Boolean).join(" · ")}</p>
      <Lines ticket={x} nameOf={nameOf} />
    </section>)));
  const place = (x: KitchenTicketDto) => (x.tables.length ? `${t("rest.table")} ${x.tables.join(", ")}` : [t(`rest.service.${x.service}`), x.guestName].filter(Boolean).join(" · "));

  const heard = useRef<{ view: string; keys: Set<string> } | null>(null);
  const view = `${outlet?.id}:${station?.id}`;
  useEffect(() => {
    if (!all) return;
    const mine = all.filter((x) => !station || x.stationId === station.id);
    const keys = mine.map(printKey);
    const before = heard.current;
    heard.current = { view, keys: new Set(keys) };
    if (sound && before?.view === view && keys.some((k) => !before.keys.has(k))) ring(); // a new ticket, or something cancelled
    if (!autoPrint) return;
    const printed = new Set(readPrinted());
    const fresh = mine.filter((x) => !printed.has(printKey(x)));
    if (fresh.length === 0) return;
    const timer = setTimeout(() => { // outside React's render; marked printed only when it really goes to the printer
      localStorage.setItem(PRINTED, JSON.stringify([...printed, ...fresh.map(printKey)].slice(-500)));
      print(fresh);
    }, 0);
    return () => clearTimeout(timer);
  }, [all, view, sound, autoPrint]);

  // A keyboard or bump bar with number keys: 1 moves the first ticket on.
  const act = useRef<(n: number) => void>(() => undefined);
  act.current = (n) => { const x = board[n]; if (x) forward(x); };
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.repeat || e.ctrlKey || e.metaKey || e.altKey || (e.target as HTMLElement).closest("input, select, dialog") || !/^[1-9]$/.test(e.key)) return;
      act.current(Number(e.key) - 1);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);
  useEffect(() => { const before = document.title; document.title = t("pos.kdsTitle"); return () => { document.title = before; }; }, [t]);

  if (!company || !outlet || !can(me, "restaurant.kitchen.work")) return <div className="screen kds"><p className="screen-empty">{!company ? t("common.noCompany") : outlets.isPending ? t("common.loading")
    : !outlet ? t("rest.noOutlets") : t("pos.noAccess")}{!(company && outlets.isPending) && <><br /><Link to="/">{t("pos.exit")}</Link></>}</p></div>;
  const startPrinting = (on: boolean) => {
    if (on) localStorage.setItem(PRINTED, JSON.stringify((shown ?? []).map(printKey))); // from now on; not what is on the screen already
    setAutoPrint(on);
  };
  const pick = (id: string) => { localStorage.setItem(STATION, id); setChosen(id); };
  const waiting = (id: string) => all?.filter((x) => x.status !== "Ready" && (!id || x.stationId === id)).length ?? 0;
  const cook = toCook(board, done);
  const SoundIcon = sound ? Volume2 : VolumeX;
  return (
    <>
      <div className="screen kds no-print">
        <header className="screen-bar">
          <h1><ChefHat size={24} aria-hidden="true" /><OutletPicker outlets={outlets.data} outlet={outlet} onChoose={choose} /></h1>
          <div className="kds-stations" role="group" aria-label={t("rest.station")}>{[{ id: "", name: t("ui.all") }, ...(outlet.stations.length > 1 ? outlet.stations : [])].map((s) => (
            <button key={s.id} type="button" aria-pressed={(station?.id ?? "") === s.id} onClick={() => pick(s.id)}>{s.name} <b>{waiting(s.id)}</b></button>))}</div>
          <span className="bar-space" />
          <time>{clock(new Date(now).toISOString())}</time>
          <button type="button" className="bar-button" aria-pressed={sound} aria-label={t("rest.sound")} title={t("rest.sound")} onClick={() => { setSound(!sound); if (!sound) ring(); }}><SoundIcon size={20} aria-hidden="true" /></button>
          <button type="button" className="bar-button" aria-pressed={autoPrint} aria-label={t("rest.autoPrint")} title={t("rest.autoPrint")} onClick={() => startPrinting(!autoPrint)}><Printer size={20} aria-hidden="true" /></button>
          <ScreenButtons />
          <Link to="/" className="bar-button" aria-label={t("pos.exit")} title={t("pos.exit")}><LogOut size={20} aria-hidden="true" /></Link>
        </header>
        {tickets.isError && <p className="screen-alert" role="alert">{t("rest.kitchenOffline")}</p>}
        {move.isError && <p className="screen-alert" role="alert">{move.error.message}</p>}
        <main className="kds-main">
          <section className="kds-board" ref={boardRef} aria-label={t("pos.toPrepare")}>
            {board.length > 0 && spread(board, columns, height).map((column, c) => <div key={c}>{column.map((x) => { const i = board.indexOf(x); return (
              <article key={x.id} className={`kds-ticket ${x.status.toLowerCase()} ${urgency(x, minutesSince(x.sentAt, now))} ${now - Date.parse(x.sentAt) < 20_000 ? "fresh" : ""}`} aria-label={`${place(x)}, ${t(`rest.ticket.${x.allCancelled ? "Dismissed" : x.status}`)}`}>
                <header><strong>{place(x)}</strong><time>{elapsed(x.sentAt, now)}</time></header>
                <p>{[x.waiter?.split(" ")[0], x.tables.length ? x.guestName : null, `${x.orderNumber.split("-").pop()}/${x.round}`, station ? null : x.station].filter(Boolean).join(" · ")}</p>
                <Lines ticket={x} nameOf={nameOf} done={done} onTap={x.allCancelled ? undefined : tap} />
                <footer>
                  <button type="button" className="kds-next" disabled={busy(x)} onClick={() => forward(x)}>{i < 9 && <kbd>{i + 1}</kbd>}{t(`rest.ticketDo.${nextStatus(x)}`)}</button>
                  {x.status === "Preparing" && !x.allCancelled && <button type="button" aria-label={t("rest.stepBack")} title={t("rest.stepBack")} disabled={busy(x)} onClick={() => move.mutate({ ticket: x, status: "New" })}><Undo2 size={20} aria-hidden="true" /></button>}
                  <button type="button" aria-label={t("rest.print")} title={t("rest.print")} onClick={() => print([x])}><Printer size={20} aria-hidden="true" /></button>
                </footer>
              </article>); })}</div>)}
            {all && board.length === 0 && <p className="screen-empty">{t("rest.noTickets")}</p>}
          </section>
          <aside className="kds-side">
            <section><h2>{t("pos.toCook")}</h2>
              {cook.length ? <ul className="kds-cook">{cook.map((d) => <li key={d.name}><b>{d.quantity}</b> {nameOf(d)}</li>)}</ul> : <p>—</p>}</section>
            <section><h2>{t("pos.readyToServe")} <b>{ready.length}</b></h2>
              <ul className="kds-ready">{ready.map((x) => (
                <li key={x.id}><span><strong>{place(x)}</strong><small>{[x.waiter?.split(" ")[0], station ? null : x.station].filter(Boolean).join(" · ")} · {elapsed(x.readyAt ?? x.sentAt, now)}</small></span>
                  <button type="button" aria-label={t("rest.stepBack")} title={t("rest.stepBack")} disabled={busy(x)} onClick={() => move.mutate({ ticket: x, status: "Preparing" })}><Undo2 size={18} aria-hidden="true" /></button>
                  <button type="button" className="kds-next" disabled={busy(x)} onClick={() => forward(x)}>{t("rest.ticketDo.Served")}</button></li>))}</ul></section>
          </aside>
        </main>
      </div>
      {sheet}
    </>
  );
}

function Lines({ ticket, nameOf, done, onTap }: { ticket: KitchenTicketDto; nameOf: (d: { name: string; amharicName?: string | null }) => string; done?: ReadonlySet<string>; onTap?: (id: string) => void }) {
  const { t } = useTranslation();
  return <>
    <ul>{ticket.lines.map((l) => {
      const dish = <><b>{l.quantity} ×</b> <span>{nameOf(l)}</span>{l.isCancelled && <em> {t("rest.cancelled")}</em>}
        {l.addOns.map((a) => <small key={a.name}>+ {nameOf(a)}</small>)}{l.note && <small>{l.note}</small>}</>;
      return <li key={l.id} className={l.isCancelled ? "cancelled" : ""}>{onTap && !l.isCancelled ? <button type="button" aria-pressed={done?.has(l.id)} onClick={() => onTap(l.id)}>{dish}</button> : dish}</li>;
    })}</ul>
    {ticket.note && <p className="kds-note">{ticket.note}</p>}
  </>;
}
