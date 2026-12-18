import { useState, type CSSProperties } from "react";
import { useMutation } from "@tanstack/react-query";
import { BellRing, Bike, Pencil, Plus, ReceiptText, ShoppingBag, Users } from "lucide-react";
import { useTranslation } from "react-i18next";
import { post } from "../../lib/api";
import type { OrderDto, OutletDto } from "../../lib/types";
import { MessageStrip } from "../../ui/fiori";
import { stillToPay } from "../restaurant/bill";
import { GuestRequests } from "../restaurant/GuestRequests";
import { isReady } from "../restaurant/kitchen";
import { minutesSince } from "../restaurant/order";
import { birr } from "../restaurant/outlet";
import { closeUp, readDraft, tableState, type TableState } from "./pos";
import type { PosView } from "./view";

const ICONS = { draft: Pencil, bill: ReceiptText, ready: BellRing } as const;

type Filter = "all" | "mine" | Exclude<TableState, "draft" | "busy">;

/** The tables where they stand, coloured by what they need, with what is taken away or delivered beside them. */
export function Floor({ outlet, open, take, now, loading, onOpen, onChanged }: { outlet: OutletDto; open: OrderDto[]; take: boolean; now: number; loading: boolean; onOpen: (v: PosView) => void; onChanged: (o: OrderDto) => void }) {
  const { t } = useTranslation();
  const [room, setRoom] = useState("");
  const [filter, setFilter] = useState<Filter>("all");
  const rooms = outlet.rooms.some((r) => r.id === room) ? outlet.rooms.filter((r) => r.id === room) : outlet.rooms.filter((r) => r.tables.length > 0);
  const orderOf = (id: string) => open.find((o) => o.tables.some((y) => y.id === id));
  const stateOf = (id: string) => tableState(orderOf(id), !!readDraft(`table:${id}`));
  const fits = (id: string, f: Filter) => f === "all" || (f === "mine" ? !!orderOf(id)?.mayChange : stateOf(id) === f);
  const everywhere = outlet.rooms.flatMap((r) => r.tables);
  const away = open.filter((o) => o.service !== "DineIn");
  const services = outlet.services.filter((s): s is "Takeaway" | "Delivery" => s !== "DineIn");
  const serve = useMutation({ mutationFn: ({ order, ticket }: { order: string; ticket: string }) => post<OrderDto>(`/api/restaurant/orders/${order}/tickets/${ticket}/serve`), onSuccess: onChanged });
  const toServe = open.filter((o) => o.mayChange).flatMap((o) => o.tickets.filter((x) => x.status === "Ready").map((ticket) => ({ order: o, ticket })));
  const nameOf = (o: OrderDto) => (o.tables.length ? `${t("rest.table")} ${o.tables.map((x) => x.name).join(", ")}` : o.guestName ?? o.phone ?? `${t(`rest.service.${o.service}`)} ${o.number.split("-").pop()}`);
  const time = (o: OrderDto) => t("rest.minutes", { count: minutesSince(o.openedAt, now) });
  return (
    <main className={`pos-floor ${services.length || away.length || toServe.length || outlet.guestOrdering ? "" : "alone"}`}>
      <section className="pos-room">
        {outlet.rooms.length > 0 && <div className="pos-filters">
          {outlet.rooms.length > 1 && <div className="pos-segments" role="group" aria-label={t("rest.rooms")}><button type="button" aria-pressed={rooms.length !== 1} onClick={() => setRoom("")}>{t("ui.all")}</button>{outlet.rooms.map((r) => <button key={r.id} type="button" aria-pressed={r.id === room} onClick={() => setRoom(r.id)}>{r.name} <small>{r.tables.filter((x) => orderOf(x.id)).length}/{r.tables.length}</small>
            {!rooms.includes(r) && r.tables.some((x) => stateOf(x.id) === "ready") && <i title={t("rest.ticket.Ready")} />}</button>)}</div>}
          <div className="pos-chips" role="group" aria-label={t("pos.show")}>{(["all", "mine", "ready", "bill", "free"] as const).map((f) => <button key={f} type="button" className={`chip ${f}`} aria-pressed={filter === f} onClick={() => setFilter(f)}>
            {t(f === "all" ? "ui.all" : f === "ready" ? "rest.ticket.Ready" : f === "free" ? "rest.free" : `pos.${f}`)} <b>{everywhere.filter((x) => fits(x.id, f)).length}</b></button>)}</div>
        </div>}
        {rooms.length ? <div className="pos-scroll">{rooms.map((r) => { const tables = closeUp(r.tables); return <section key={r.id} aria-label={r.name}>
          {rooms.length > 1 && <h2>{r.name}</h2>}
          <div className="pos-tables" style={{ "--columns": Math.max(4, ...tables.map((x) => x.column)) } as CSSProperties}>
          {tables.map((x) => {
            const order = orderOf(x.id), state = stateOf(x.id), Icon = state in ICONS ? ICONS[state as keyof typeof ICONS] : undefined;
            return <button key={x.id} type="button" className={`pos-table ${x.shape.toLowerCase()} ${state} ${order?.mayChange ? "mine" : ""} ${fits(x.id, filter) ? "" : "dim"}`} style={{ "--x": x.column, "--y": x.row } as CSSProperties}
              disabled={loading || (!order && !take)} aria-label={`${t("rest.table")} ${x.name}, ${t(`pos.state.${state}`)}`} onClick={() => onOpen(order ? { order: order.id } : { table: x.id })}>
              <span className="head"><strong>{x.name}</strong>{order ? <small><Users size={14} aria-hidden="true" />{order.guests}</small> : Icon && <Icon size={18} aria-hidden="true" />}</span>
              {order ? <><b>{birr(stillToPay(order.lines))}</b><span className="foot"><span>{order.waiterName?.split(" ")[0] ?? order.number.split("-").pop()}</span><small>{time(order)}</small></span>
                {Icon && <em><Icon size={15} aria-hidden="true" />{t(`pos.state.${state}`)}</em>}</>
                : <small>{state === "draft" ? t("pos.state.draft") : t("rest.seatsShort", { count: x.seats })}</small>}
            </button>;
          })}
          </div></section>; })}</div> : outlet.services.includes("DineIn") && <MessageStrip tone="information">{t("rest.noRooms")}</MessageStrip>}
      </section>
      <aside className="pos-aside">
        {take && <GuestRequests outlet={outlet} now={now} />}
        {toServe.length > 0 && <section className="pos-serve"><h3><BellRing size={18} aria-hidden="true" />{t("pos.carryOut")}</h3>
          {serve.isError && <MessageStrip tone="negative">{serve.error.message}</MessageStrip>}
          <ul>{toServe.map(({ order, ticket }) => <li key={ticket.id}><button type="button" className="name" onClick={() => onOpen({ order: order.id })}><strong>{nameOf(order)}</strong><small>{ticket.station}</small></button>
            <button type="button" disabled={serve.isPending} aria-label={`${t("rest.ticketDo.Served")}: ${nameOf(order)}, ${ticket.station}`} onClick={() => serve.mutate({ order: order.id, ticket: ticket.id })}>{t("rest.ticketDo.Served")}</button></li>)}</ul></section>}
        {(services.length > 0 || away.length > 0) && <section>
          {take && <div className="pos-new">{services.map((s) => { const Icon = s === "Takeaway" ? ShoppingBag : Bike; return <button key={s} type="button" onClick={() => onOpen({ away: s })}><Icon size={20} aria-hidden="true" />{t(`rest.service.${s}`)}<Plus size={18} aria-hidden="true" /></button>; })}</div>}
          <ul className="pos-away">{away.map((o) => (
            <li key={o.id}><button type="button" className={isReady(o.tickets) ? "ready" : ""} onClick={() => onOpen({ order: o.id })}>
              <strong>{o.guestName ?? o.phone ?? o.number}</strong><b>{birr(stillToPay(o.lines))}</b><span>{t(`rest.service.${o.service}`)} · {o.number.split("-").pop()}</span><small>{isReady(o.tickets) ? t("rest.ticket.Ready") : time(o)}</small></button></li>))}</ul>
        </section>}
      </aside>
    </main>
  );
}
