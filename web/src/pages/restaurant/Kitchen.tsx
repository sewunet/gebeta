import { useEffect, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put } from "../../lib/api";
import type { KitchenTicketDto } from "../../lib/types";
import { MessageStrip } from "../../ui/fiori";
import { nextStatus, printKey, urgency } from "./kitchen";
import { minutesSince } from "./order";
import { OutletPicker, clock, useDishName, useOutlet } from "./outlet";
import { usePaper } from "./paper";

const STATION = "gebeta.station", SOUND = "gebeta.kitchen.sound", PRINT = "gebeta.kitchen.print", PRINTED = "gebeta.kitchen.printed";

let audio: AudioContext | undefined;
/** Two short tones. Browsers allow sound only after a tap on the page, which the switch or any ticket gives. */
function ring() {
  audio ??= new AudioContext();
  void audio.resume().then(() => [0, 0.25].forEach((at) => {
    const tone = audio!.createOscillator(), volume = audio!.createGain();
    tone.frequency.value = 880; volume.gain.value = 0.3;
    tone.connect(volume).connect(audio!.destination);
    tone.start(audio!.currentTime + at); tone.stop(audio!.currentTime + at + 0.18);
  }));
}

const readPrinted = (): string[] => { try { return JSON.parse(localStorage.getItem(PRINTED) ?? "[]") as string[]; } catch { return []; } };

/** A setting of this device (the tablet in the kitchen), kept in the browser. */
function useDeviceSwitch(key: string) {
  const [on, setOn] = useState(() => localStorage.getItem(key) === "on");
  return [on, (v: boolean) => { localStorage.setItem(key, v ? "on" : "off"); setOn(v); }] as const;
}

/** The screen of a station: tickets, the oldest first, moved on with one tap, with a sound and a printed ticket when wanted. */
export function Kitchen() {
  const { t } = useTranslation();
  const { company } = useSession();
  const queryClient = useQueryClient();
  const { outlet, outlets, choose } = useOutlet();
  const [chosen, setChosen] = useState(() => localStorage.getItem(STATION) ?? "");
  const [sound, setSound] = useDeviceSwitch(SOUND);
  const [autoPrint, setAutoPrint] = useDeviceSwitch(PRINT);
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const timer = setInterval(() => setNow(Date.now()), 15_000); return () => clearInterval(timer); }, []);
  const station = outlet?.stations.find((s) => s.id === chosen);
  const key = ["kitchen", outlet?.id, station?.id];
  const tickets = useQuery({
    queryKey: key, queryFn: () => api<KitchenTicketDto[]>(`/api/restaurant/outlets/${outlet!.id}/kitchen${station ? `?stationId=${station.id}` : ""}`),
    enabled: !!outlet, refetchInterval: 4_000, refetchIntervalInBackground: true,
  });
  const move = useMutation({
    mutationFn: ({ ticket, status }: { ticket: KitchenTicketDto; status: string }) => put<KitchenTicketDto>(`/api/restaurant/orders/${ticket.orderId}/tickets/${ticket.id}`, { status }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ["kitchen"] }),
  });
  const nameOf = useDishName();

  const { print: printSlips, sheet } = usePaper();
  const print = (list: KitchenTicketDto[]) => printSlips(list.map((x) => (
    <section key={x.id}>
      <h1>{x.station}</h1>
      <h2>{x.tables.length ? `${t("rest.table")} ${x.tables.join(", ")}` : t(`rest.service.${x.service}`)}</h2>
      <p>{x.orderNumber} / {x.round} · {clock(x.sentAt)}<br />{[x.waiter, x.guestName].filter(Boolean).join(" · ")}</p>
      <Lines ticket={x} nameOf={nameOf} />
    </section>)));
  const heard = useRef<{ view: string; keys: Set<string> } | null>(null);
  const data = tickets.data;
  const view = key.join();
  useEffect(() => {
    if (!data) return;
    const keys = data.map(printKey);
    const before = heard.current;
    heard.current = { view, keys: new Set(keys) };
    if (sound && before?.view === view && keys.some((k) => !before.keys.has(k))) ring(); // a new ticket, or something cancelled
    if (!autoPrint) return;
    const printed = new Set(readPrinted());
    const fresh = data.filter((x) => !printed.has(printKey(x)));
    if (fresh.length === 0) return;
    const timer = setTimeout(() => { // outside React's render; marked printed only when it really goes to the printer
      localStorage.setItem(PRINTED, JSON.stringify([...printed, ...fresh.map(printKey)].slice(-500)));
      print(fresh);
    }, 0);
    return () => clearTimeout(timer);
  }, [data, view, sound, autoPrint]);

  if (!company) return <p>{t("common.noCompany")}</p>;
  if (!outlet) return <p>{outlets.isPending ? t("common.loading") : t("rest.noOutlets")}</p>;
  const startPrinting = (on: boolean) => {
    if (on) localStorage.setItem(PRINTED, JSON.stringify((data ?? []).map(printKey))); // from now on; not what is on the screen already
    setAutoPrint(on);
  };
  return (
    <>
      <div className="order-page no-print">
        <div className="rest-bar order-head">
          <h2>{t("nav.kitchen")}</h2>
          <OutletPicker outlets={outlets.data} outlet={outlet} onChoose={choose} />
          <label>{t("rest.station")}<select value={station?.id ?? ""} onChange={(e) => { localStorage.setItem(STATION, e.target.value); setChosen(e.target.value); }}>
            <option value="">{t("ui.all")}</option>{outlet.stations.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label>
          <label className="check"><input type="checkbox" checked={sound} onChange={(e) => { setSound(e.target.checked); if (e.target.checked) ring(); }} /> {t("rest.sound")}</label>
          <label className="check"><input type="checkbox" checked={autoPrint} onChange={(e) => startPrinting(e.target.checked)} /> {t("rest.autoPrint")}</label>
        </div>
        {tickets.isError && <MessageStrip tone="negative">{t("rest.kitchenOffline")} {tickets.error.message}</MessageStrip>}
        {move.isError && <MessageStrip tone="negative">{move.error.message}</MessageStrip>}
        {data?.length === 0 && <div className="empty">{t("rest.noTickets")}</div>}
        <div className="kitchen">
          {data?.map((x) => {
            const minutes = minutesSince(x.sentAt, now);
            const back = x.allCancelled ? undefined : x.status === "Preparing" ? "New" : x.status === "Ready" ? "Preparing" : undefined;
            const busy = move.isPending && move.variables.ticket.id === x.id;
            return (
              <article key={x.id} className={`kitchen-ticket ${x.status.toLowerCase()} ${urgency(x, minutes)}`} aria-label={`${x.orderNumber}, ${t(`rest.ticket.${x.status}`)}`}>
                <header><strong>{x.tables.length ? `${t("rest.table")} ${x.tables.join(", ")}` : t(`rest.service.${x.service}`)}</strong><span className="kitchen-time">{t("rest.minutes", { count: minutes })}</span></header>
                <p className="muted small">{[x.orderNumber, x.waiter, x.guestName, station ? null : x.station].filter(Boolean).join(" · ")}</p>
                <Lines ticket={x} nameOf={nameOf} />
                <footer>
                  <button disabled={busy} onClick={() => move.mutate({ ticket: x, status: nextStatus(x) })}>{t(`rest.ticketDo.${nextStatus(x)}`)}</button>
                  {back && <button className="secondary" disabled={busy} onClick={() => move.mutate({ ticket: x, status: back })}>{t("rest.stepBack")}</button>}
                  <button className="secondary" onClick={() => print([x])}>{t("rest.print")}</button>
                </footer>
              </article>
            );
          })}
        </div>
      </div>
      {sheet}
    </>
  );
}

function Lines({ ticket, nameOf }: { ticket: KitchenTicketDto; nameOf: (d: { name: string; amharicName?: string | null }) => string }) {
  const { t } = useTranslation();
  return <>
    <ul>{ticket.lines.map((l) => (
      <li key={l.id} className={l.isCancelled ? "cancelled" : ""}><b>{l.quantity} ×</b> <span>{nameOf(l)}</span>{l.isCancelled && <em> {t("rest.cancelled")}</em>}
        {l.addOns.map((a) => <small key={a.name}>+ {nameOf(a)}</small>)}{l.note && <small>{l.note}</small>}</li>))}</ul>
    {ticket.note && <p className="kitchen-note">{ticket.note}</p>}
  </>;
}
