import { Fragment, useState, type CSSProperties } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { ArrowLeft, Ellipsis, Leaf, Pencil, Printer, Search, Trash2 } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { ApiError, api, post } from "../../lib/api";
import { can, type AddOnDto, type BillDto, type OfferedMenuDto, type OrderDto, type OutletDto, type ServiceType, type WaiterDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";
import { stillToPay, unbilled } from "../restaurant/bill";
import { addDish, linePays, minutesSince, validQuantity, type CartLine } from "../restaurant/order";
import { birr, clock, useDishName } from "../restaurant/outlet";
import { Stepper } from "./Keypad";
import { ActionDialog, type Action } from "./OrderDialogs";
import { PaySheet } from "./PaySheet";
import { keepDraft, newDraft, readDraft, toggleNote, type Draft } from "./pos";

/** What was chosen here before, also when a colleague seated the guests of this table in the meantime. */
function draftOf(key: string, order?: OrderDto): Draft {
  const kept = readDraft(key);
  if (kept || !order) return kept ?? newDraft();
  const mine = order.tables.map((x) => readDraft(`table:${x.id}`)).find((d) => d && d.id !== order.id && !d.sent && d.cart.length > 0);
  const draft = { ...newDraft(), cart: mine?.cart ?? [] };
  keepDraft(key, draft);
  return draft;
}

/** One order: the menu to tap on one side, what was ordered and what waits to be sent on the other. */
export function OrderPad({ outlet, open, order, service, tableId, now, onShow, onBack, onPaid, onPrintBill }: {
  outlet: OutletDto; open: OrderDto[]; order?: OrderDto; service: ServiceType; tableId?: string; now: number;
  onShow: (o: OrderDto) => void; onBack: () => void; onPaid: (b: BillDto) => void; onPrintBill: (b: BillDto) => void;
}) {
  const { t } = useTranslation();
  const { me } = useSession();
  const nameOf = useDishName();
  const key = order ? `order:${order.id}` : tableId ? `table:${tableId}` : `new:${service}`;
  const roomId = order ? order.roomId : outlet.rooms.find((r) => r.tables.some((x) => x.id === tableId))?.id;
  const [draft, setDraft] = useState(() => draftOf(key, order));
  const change = (patch: Partial<Draft>) => { const next = { ...draft, ...patch, at: Date.now() }; keepDraft(key, next); setDraft(next); };
  const { cart } = draft;
  const [section, setSection] = useState("");
  const [search, setSearch] = useState("");
  const [editing, setEditing] = useState<string | null>(null);
  const [action, setAction] = useState<Action | null>(null);
  const [more, setMore] = useState(false);
  const [paying, setPaying] = useState(false);
  const [slip, setSlip] = useState(!!order); // on a phone the menu and the slip take turns
  const menu = useQuery({
    queryKey: ["offered-menu", outlet.id, service, roomId],
    queryFn: () => api<OfferedMenuDto>(`/api/restaurant/outlets/${outlet.id}/menu?service=${service}${roomId ? `&roomId=${roomId}` : ""}`), refetchInterval: 60_000,
  });
  const take = can(me, "restaurant.orders.take"), cancel = can(me, "restaurant.orders.cancel"), manage = can(me, "restaurant.orders.manage");
  const waiters = useQuery({ queryKey: ["waiters", outlet.id], queryFn: () => api<WaiterDto[]>(`/api/restaurant/outlets/${outlet.id}/waiters`), enabled: take });
  const send = useMutation({
    mutationFn: ({ path, body }: { path: string; body: object }) => post<OrderDto>(path, body),
    onSuccess: (o) => { const fresh = newDraft(); keepDraft(key, fresh); setDraft(fresh); onShow(o); },
    onError: (e) => { if (e instanceof ApiError && e.status < 500) setDraft((d) => { const refused = { ...d, sent: undefined }; keepDraft(key, refused); return refused; }); },
  });
  const serve = useMutation({ mutationFn: (ticketId: string) => post<OrderDto>(`/api/restaurant/orders/${order!.id}/tickets/${ticketId}/serve`), onSuccess: onShow });
  const showBill = useMutation({
    mutationFn: async () => {
      const bill = await post<BillDto>("/api/restaurant/bills/preview", { orderId: order!.id });
      return { bill, order: order!.mayChange ? await post<OrderDto>(`/api/restaurant/orders/${order!.id}/bill-printed`) : order! };
    },
    onSuccess: (r) => { onShow(r.order); onPrintBill(r.bill); },
  });
  // Without an answer the dishes may have arrived: the same ones are sent again under the same key, never changed ones.
  const unsure = !!draft.sent && !send.isPending;
  const mayAdd = order ? order.mayChange : take;
  const frozen = !mayAdd || send.isPending || unsure;
  const setLine = (k: string, patch: Partial<CartLine>) => change({ cart: cart.map((l) => (l.key === k ? { ...l, ...patch } : l)) });
  const remove = (k: string) => change({ cart: cart.filter((l) => l.key !== k) });
  const wanted = search.trim().toLowerCase();
  const sections = menu.data?.sections ?? [];
  const tint = (name: string) => ({ "--tint": `var(--tint-${Math.max(0, sections.findIndex((s) => s.name === name)) % 8})` }) as CSSProperties;
  const dishes = menu.data?.dishes.filter((d) => wanted ? d.name.toLowerCase().includes(wanted) || !!d.amharicName?.includes(wanted) : !section || d.section === section) ?? [];
  const line = cart.find((l) => l.key === editing);
  const tables = order ? order.tables.map((x) => x.name).join(", ") : outlet.rooms.flatMap((r) => r.tables).find((x) => x.id === tableId)?.name;
  const title = tables ? `${t("rest.table")} ${tables}` : t(`rest.service.${service}`);
  const delivery = service === "Delivery";
  const missing = !order && delivery && (!draft.phone.trim() || !draft.address.trim());
  const toSend = cart.reduce((sum, l) => sum + linePays(l), 0);
  const onSend = () => {
    if (send.isPending) return;
    if (draft.sent) { send.mutate(draft.sent); return; } // exactly what was sent before, waiter and guests included
    const chosen = cart.map((l) => ({ itemId: l.dish.itemId, quantity: l.quantity, addOns: l.addOns.map((a) => a.name), note: l.note || null }));
    const sent = order ? { path: `/api/restaurant/orders/${order.id}/dishes`, body: { key: draft.sendKey, dishes: chosen } } : {
      path: "/api/restaurant/orders",
      body: { id: draft.id, outletId: outlet.id, service, tableIds: tableId ? [tableId] : null, waiterId: draft.waiterId || null, dishes: chosen,
        guest: { guests: service === "DineIn" ? draft.guests : 1, name: draft.name || null, phone: draft.phone || null, address: draft.address || null, note: draft.note || null } },
    };
    change({ sent });
    send.mutate(sent);
  };
  const waitingTickets = order?.tickets.filter((x) => x.status !== "Served" && x.status !== "Dismissed") ?? [];
  const partPaid = !!order?.lines.some((l) => l.billed > 0);
  const payable = !!order?.lines.some((l) => unbilled(l) > 0);

  return (
    <main className={`pos-order ${slip ? "show-slip" : ""} ${mayAdd ? "" : "no-menu"}`}>
      {mayAdd && <section className="pos-menu">
        <div className="pos-menu-head">
          <button type="button" className="pos-back" aria-label={t("rest.toFloor")} onClick={onBack}><ArrowLeft size={22} aria-hidden="true" /></button>
          <label className="pos-search"><Search size={18} aria-hidden="true" /><input type="search" value={search} placeholder={t("pos.findDish")} aria-label={t("pos.findDish")} onChange={(e) => setSearch(e.target.value)} /></label>
          {menu.data?.fast && <p className="pos-fast"><Leaf size={16} aria-hidden="true" /> {t("rest.fastToday", { fast: nameOf(menu.data.fast) })}</p>}
        </div>
        <div className="pos-sections" role="group" aria-label={t("rest.sections")}>{[{ name: "", amharicName: undefined }, ...sections].map((s) => <button key={s.name} type="button" style={s.name ? tint(s.name) : undefined}
          aria-pressed={s.name === section && !wanted} onClick={() => { setSection(s.name); setSearch(""); }}>{s.name ? nameOf(s) : t("ui.all")}</button>)}</div>
        <div className="pos-dishes">
          {menu.isError && <MessageStrip tone="negative">{menu.error.message}</MessageStrip>}
          {dishes.map((d) => {
            const count = cart.filter((l) => l.dish.itemId === d.itemId).reduce((sum, l) => sum + l.quantity, 0);
            return <button key={d.itemId} type="button" className={`pos-dish ${count ? "chosen" : ""}`} style={tint(d.section)} disabled={d.isSoldOut || frozen} onClick={() => { send.reset(); change({ cart: addDish(cart, d, crypto.randomUUID()) }); }}>
              <strong>{nameOf(d)}</strong><span>{d.isSoldOut ? t("rest.soldOut") : birr(d.guestPays)}</span>{d.isFasting && <i role="img" aria-label={t("rest.fasting")} title={t("rest.fasting")}><Leaf size={16} aria-hidden="true" /></i>}{count > 0 && <b>{count}</b>}</button>;
          })}
          {menu.data && dishes.length === 0 && <p className="screen-empty">{t("rest.noDish")}</p>}
        </div>
        <button type="button" className="pos-to-slip" onClick={() => setSlip(true)}>{title}{cart.length > 0 ? ` · ${birr(toSend)}` : order ? ` · ${birr(stillToPay(order.lines))}` : ""}</button>
      </section>}

      <section className="pos-slip" aria-label={title}>
        <header>
          <button type="button" className={`pos-back ${mayAdd ? "narrow-only" : ""}`} aria-label={mayAdd ? t("rest.menu") : t("rest.toFloor")} onClick={mayAdd ? () => setSlip(false) : onBack}><ArrowLeft size={22} aria-hidden="true" /></button>
          <div><h2>{title}</h2><p>{order ? [order.number.split("-").pop(), order.waiterName ?? order.openedBy, t("rest.guestCount", { count: order.guests }), t("rest.minutes", { count: minutesSince(order.openedAt, now) })].filter(Boolean).join(" · ") : t("rest.newOrder")}</p></div>
          {order && (order.mayChange || manage || cancel) && <div className="pos-more"><button type="button" aria-label={t("pos.more")} aria-expanded={more} onClick={() => setMore(!more)} onBlur={(e) => { if (!e.currentTarget.parentElement!.contains(e.relatedTarget)) setMore(false); }}><Ellipsis size={22} aria-hidden="true" /></button>
            {more && <ul onClick={() => setMore(false)}>{([["guest", "rest.guest", order.mayChange], ["tables", "rest.moveTable", order.mayChange && service === "DineIn"], ["merge", "rest.merge", manage], ["waiter", "rest.waiter", manage], ["cancel", "rest.cancelOrder", cancel]] as const)
              .filter((x) => x[2]).map(([a, label]) => <li key={a}><button type="button" className={a === "cancel" ? "danger" : ""} onClick={() => setAction(a)}>{t(label)}</button></li>)}</ul>}</div>}
        </header>

        <div className="pos-slip-body">
          {order ? <>
            {(order.guestName || order.phone || order.address || order.note) && <p className="pos-guest">{[order.guestName, order.phone, order.address, order.note].filter(Boolean).join(" · ")}</p>}
            {waitingTickets.length > 0 && <ul className="pos-tickets">{waitingTickets.map((x) => (
              <li key={x.id} className={x.status.toLowerCase()}><span>{x.station}{order.rounds.length > 1 && <small> {t("rest.round", { number: x.round })}</small>}</span><em>{t(`rest.ticket.${x.status}`)}</em>
                {order.mayChange && x.status === "Ready" && <button type="button" disabled={serve.isPending} onClick={() => serve.mutate(x.id)}>{t("rest.ticketDo.Served")}</button>}</li>))}</ul>}
            {serve.isError && <MessageStrip tone="negative">{serve.error.message}</MessageStrip>}
          </> : <fieldset className="pos-who" disabled={frozen}>
            {service === "DineIn" && <div><span>{t("rest.guests")}</span><Stepper value={draft.guests} label={t("rest.guests")} onChange={(guests) => change({ guests })} disabled={frozen} /></div>}
            {service !== "DineIn" && <><label><span>{t("rest.guestName")}</span><input maxLength={140} value={draft.name} onChange={(e) => change({ name: e.target.value })} /></label>
              <label><span>{t("branches.phone")}{delivery && " *"}</span><input type="tel" maxLength={30} placeholder="09…" value={draft.phone} onChange={(e) => change({ phone: e.target.value })} /></label></>}
            {delivery && <label><span>{t("branches.address")} *</span><input maxLength={300} placeholder={t("rest.addressExample")} value={draft.address} onChange={(e) => change({ address: e.target.value })} /></label>}
            <details open={!!draft.note || !!draft.waiterId || undefined}><summary>{t("pos.waiterAndNote")}</summary>
              <label><span>{t("rest.waiter")}</span><select value={draft.waiterId} onChange={(e) => change({ waiterId: e.target.value })}><option value="">{t("rest.waiterMe")}</option>{waiters.data?.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select></label>
              <label><span>{t("rest.note")}</span><input maxLength={300} value={draft.note} onChange={(e) => change({ note: e.target.value })} /></label></details>
          </fieldset>}

          {cart.length > 0 && <section className="pos-cart"><h3>{t("rest.toSend")}{!frozen && <button type="button" onClick={() => { send.reset(); change({ cart: [] }); }}>{t("rest.clearCart")}</button>}</h3>
            <ul>{cart.map((l) => (
              <li key={l.key}>
                <button type="button" className="pos-line" disabled={frozen} onClick={() => setEditing(l.key)}><span>{nameOf(l.dish)} <Pencil size={14} aria-hidden="true" /></span><Extras addOns={l.addOns} note={l.note} /></button>
                <span className="num">{birr(linePays(l))}</span>
                {l.quantity > 1 ? <Stepper value={l.quantity} min={0.001} label={nameOf(l.dish)} disabled={frozen} onChange={(quantity) => setLine(l.key, { quantity })} />
                  : <span className="stepper"><button type="button" disabled={frozen} aria-label={`${t("ui.remove")}: ${nameOf(l.dish)}`} onClick={() => remove(l.key)}><Trash2 size={18} aria-hidden="true" /></button><b>{l.quantity}</b>
                    <button type="button" disabled={frozen} aria-label={`${t("rest.more")}: ${nameOf(l.dish)}`} onClick={() => setLine(l.key, { quantity: Math.round((l.quantity + 1) * 1000) / 1000 })}>+</button></span>}
              </li>))}</ul></section>}

          {order && <ul className="pos-lines">{order.lines.map((l, i) => (<Fragment key={l.id}>
            {order.rounds.length > 1 && l.round !== order.lines[i - 1]?.round && <li className="round">{t("rest.round", { number: l.round })} · {clock(order.rounds.find((r) => r.number === l.round)?.at ?? order.openedAt)}</li>}
            <li className={l.cancelReason ? "cancelled" : ""}>
              <b>{l.quantity}</b><span><span>{nameOf(l)}</span><Extras addOns={l.addOns} note={l.note} />{l.cancelReason && <small>{t("rest.cancelledBecause", { by: l.cancelledBy, reason: l.cancelReason })}</small>}
                {l.billed > 0 && <small className="paid">{l.billed < l.quantity ? t("rest.paidOf", { count: l.billed }) : t("rest.isPaid")}</small>}</span>
              <span className="num">{birr(l.amount)}</span>
              {cancel && <button type="button" disabled={!!l.cancelReason || l.billed >= l.quantity} aria-label={`${t("rest.cancelDish")}: ${nameOf(l)}`} title={t("rest.cancelDish")} onClick={() => setAction(l)}><Trash2 size={18} aria-hidden="true" /></button>}
            </li></Fragment>))}</ul>}
          {!order && cart.length === 0 && <p className="screen-empty">{t("pos.tapDishes")}</p>}
        </div>

        <footer>
          {order && <details><summary><span>{t(partPaid ? "rest.toPay" : "common.total")}</span><strong>{birr(stillToPay(order.lines))}</strong></summary><dl>
            <div><dt>{t("rest.net")}</dt><dd>{birr(order.net - order.packaging)}</dd></div>
            {order.packaging > 0 && <div><dt>{t("rest.packaging")}</dt><dd>{birr(order.packaging)}</dd></div>}
            {order.serviceCharge > 0 && <div><dt>{t("rest.charge")}</dt><dd>{birr(order.serviceCharge)}</dd></div>}
            {order.tax > 0 && <div><dt>{t(`rest.taxName.${order.taxName}`, { percent: order.taxPercent })}</dt><dd>{birr(order.tax)}</dd></div>}
            {partPaid && <><div><dt>{t("common.total")}</dt><dd>{birr(order.total)}</dd></div><div><dt>{t("rest.isPaid")}</dt><dd>−{birr(order.total - stillToPay(order.lines))}</dd></div></>}</dl></details>}
          {showBill.isError && <MessageStrip tone="negative">{showBill.error.message}</MessageStrip>}
          {unsure ? <MessageStrip tone="negative">{t("rest.unsure")}</MessageStrip> : send.isError && <MessageStrip tone="negative">{send.error.message}</MessageStrip>}
          {mayAdd && (cart.length > 0 || unsure || !order) ? <button type="button" className="pos-send" disabled={send.isPending || (!unsure && (cart.length === 0 || missing))} onClick={onSend}>
            {unsure ? t("rest.sendAgain") : missing && cart.length ? t("pos.needAddress") : <>{t("pos.toKitchen")}{cart.length > 0 && <b>{birr(toSend)}</b>}</>}</button>
            : payable && <div className="pos-actions"><button type="button" className="secondary" disabled={showBill.isPending} onClick={() => showBill.mutate()}><Printer size={20} aria-hidden="true" />{t("rest.guestBill")}</button>
              {can(me, "restaurant.bills.take") && <button type="button" className="pos-pay-now" onClick={() => setPaying(true)}>{t("rest.pay")}</button>}</div>}
        </footer>
      </section>

      {line && <LineDialog line={line} addOns={sections.find((s) => s.name === line.dish.section)?.addOns ?? []} title={nameOf(line.dish)} onClose={() => setEditing(null)} onSave={(patch) => { setLine(line.key, patch); setEditing(null); }} />}
      {order && paying && <PaySheet order={order} title={title} onClose={() => setPaying(false)} onPaid={(bill) => { setPaying(false); onPaid(bill); }} />}
      {order && action && <ActionDialog outlet={outlet} order={order} open={open} waiters={waiters.data ?? []} action={action} onClose={() => setAction(null)} onDone={(o) => { setAction(null); onShow(o); }} />}
    </main>
  );
}

function Extras({ addOns, note }: { addOns: AddOnDto[]; note?: string | null }) {
  const nameOf = useDishName();
  return <>{[...addOns.map((a) => `+ ${nameOf(a)}`), note].filter(Boolean).map((x, i) => <small key={i}>{x}</small>)}</>;
}

/** How the guest wants this dish: how much, with what, and the usual wishes ready to tap. */
function LineDialog({ line, addOns, title, onClose, onSave }: { line: CartLine; addOns: AddOnDto[]; title: string; onClose: () => void; onSave: (patch: Partial<CartLine>) => void }) {
  const { t } = useTranslation();
  const nameOf = useDishName();
  const [quantity, setQuantity] = useState(String(line.quantity));
  const [chosen, setChosen] = useState(line.addOns.map((a) => a.name));
  const [note, setNote] = useState(line.note);
  const quick = t("pos.quickNotes", { returnObjects: true }) as string[];
  const valid = validQuantity(Number(quantity));
  return (
    <Dialog open title={title} onClose={onClose} footer={<><button type="button" className="secondary" onClick={onClose}>{t("common.cancel")}</button><button type="submit" form="pos-line" disabled={!valid}>{t("common.save")}</button></>}>
      <form id="pos-line" className="pos-wishes" onSubmit={(e) => { e.preventDefault(); if (valid) onSave({ quantity: Number(quantity), note: note.trim(), addOns: addOns.filter((a) => chosen.includes(a.name)) }); }}>
        <label>{t("rest.quantity")}<input type="number" inputMode="decimal" min="0.001" max="1000" step="0.001" value={quantity} onChange={(e) => setQuantity(e.target.value)} /><small>{t("rest.quantityHint")}</small></label>
        {addOns.length > 0 && <fieldset><legend>{t("rest.addOns")}</legend><div className="pos-chips">{addOns.map((a) => <button key={a.name} type="button" className="chip" aria-pressed={chosen.includes(a.name)}
          onClick={() => setChosen(chosen.includes(a.name) ? chosen.filter((x) => x !== a.name) : [...chosen, a.name])}>{nameOf(a)}{a.price > 0 && ` +${birr(a.price)}`}</button>)}</div></fieldset>}
        <fieldset><legend>{t("rest.note")}</legend><div className="pos-chips">{quick.map((q) => <button key={q} type="button" className="chip" aria-pressed={note.split(",").some((x) => x.trim() === q)} onClick={() => setNote(toggleNote(note, q).slice(0, 200))}>{q}</button>)}</div>
          <input maxLength={200} value={note} aria-label={t("rest.note")} placeholder={t("rest.noteExample")} onChange={(e) => setNote(e.target.value)} /></fieldset>
      </form>
    </Dialog>
  );
}
