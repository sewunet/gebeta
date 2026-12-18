import { useEffect, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { ApiError, api, post, put } from "../../lib/api";
import { can, type BillDto, type OfferedMenuDto, type OrderDto, type OrderLineDto, type OutletDto, type ServiceType, type WaiterDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";
import { GRID_COLUMNS } from "./model";
import { isReady } from "./kitchen";
import { addDish, linePays, minutesSince, validQuantity, type CartLine } from "./order";
import { OutletPicker, birr, useDishName, useOutlet } from "./outlet";
import { finishes, unbilled } from "./bill";
import { usePaper } from "./paper";
import { GuestRequests } from "./GuestRequests";
import { PayDialog } from "./PayDialog";
import { Receipt } from "./Receipt";

type View = { order: string } | { id: string; service: ServiceType; tableId?: string } | null;

/** Service, with the receipt of the last payment, which stays when its order has left the floor. */
export function Orders() {
  const { t } = useTranslation();
  const { print, sheet } = usePaper();
  const [paid, setPaid] = useState<{ outlet: OutletDto; order: OrderDto; bill: BillDto } | null>(null);
  const change = paid?.bill.payments.reduce((sum, p) => sum + (p.change ?? 0), 0) ?? 0;
  const receipt = paid && <Receipt {...paid} />;
  return <>
    <div className="no-print"><Service onPaid={setPaid} onPrintBill={(o, order, bill) => print(<Receipt outlet={o} order={order} bill={bill} />)} /></div>
    {paid && <Dialog open title={`${t("rest.paid")} · ${paid.bill.number}`} onClose={() => setPaid(null)}
      footer={<><button onClick={() => print(receipt)}>{t("rest.printReceipt")}</button><button className="secondary" onClick={() => setPaid(null)}>{t("rest.done")}</button></>}>
      {change > 0 && <p className="pay-total"><span>{t("rest.change")}</span><strong>{birr(change)}</strong></p>}
      <div className="receipt-view">{receipt}</div>
    </Dialog>}
    {sheet}
  </>;
}

type ServiceProps = { onPaid: (p: { outlet: OutletDto; order: OrderDto; bill: BillDto }) => void; onPrintBill: (outlet: OutletDto, order: OrderDto, bill: BillDto) => void };

/** Service: the floor with its tables, orders to take away and to deliver, and one order at a time. Made for a tablet. */
function Service({ onPaid, onPrintBill }: ServiceProps) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const { outlet, outlets, choose } = useOutlet();
  const [view, setView] = useState<View>(null);
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const timer = setInterval(() => setNow(Date.now()), 30_000); return () => clearInterval(timer); }, []);
  const orders = useQuery({
    queryKey: ["restaurant-orders", outlet?.id], queryFn: () => api<OrderDto[]>(`/api/restaurant/outlets/${outlet!.id}/orders`), enabled: !!outlet, refetchInterval: 8_000,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (!outlet) return <p>{outlets.isPending ? t("common.loading") : t("rest.noOutlets")}</p>;
  const take = can(me, "restaurant.orders.take");
  const open = orders.data ?? [];
  const show = (o: OrderDto) => {
    queryClient.setQueryData<OrderDto[]>(["restaurant-orders", outlet.id], (all = []) => o.status !== "Open" ? all.filter((x) => x.id !== o.id)
      : all.some((x) => x.id === o.id) ? all.map((x) => (x.id === o.id ? o : x)) : [...all, o]);
    void queryClient.invalidateQueries({ queryKey: ["restaurant-orders", outlet.id] });
    setView(o.status === "Open" ? { order: o.id } : null);
  };
  if (view) {
    const order = "order" in view ? open.find((o) => o.id === view.order) : undefined;
    if ("order" in view && !order) {
      return <div className="order-page"><MessageStrip tone="information">{t("rest.orderGone")}</MessageStrip>
        <div><button onClick={() => setView(null)}>{t("rest.toFloor")}</button></div></div>;
    }
    return <OrderScreen key={"order" in view ? view.order : view.id} outlet={outlet} open={open} order={order} start={"order" in view ? undefined : view}
      onShow={show} onBack={() => setView(null)} onPrintBill={(bill) => onPrintBill(outlet, order!, bill)}
      onPaid={(bill) => { onPaid({ outlet, order: order!, bill }); if (finishes(order!.lines, bill)) setView(null); void queryClient.invalidateQueries({ queryKey: ["restaurant-orders", outlet.id] }); }} />;
  }

  const away = open.filter((o) => o.service !== "DineIn");
  return (
    <div className="order-page">
      <div className="rest-bar order-head">
        <h2>{t("nav.restaurantOrders")}</h2>
        <OutletPicker outlets={outlets.data} outlet={outlet} onChoose={choose} />
        {take && outlet.services.filter((s) => s !== "DineIn").map((s) => <button key={s} onClick={() => setView({ id: crypto.randomUUID(), service: s })}>+ {t(`rest.service.${s}`)}</button>)}
      </div>
      {orders.isError && <MessageStrip tone="negative">{orders.error.message}</MessageStrip>}
      {take && <GuestRequests outlet={outlet} now={now} />}
      {away.length > 0 && <section><h3>{t("rest.away")}</h3>
        <div className="order-cards">{away.map((o) => (
          <button key={o.id} className={`order-card ${isReady(o.tickets) ? "ready" : ""}`} onClick={() => setView({ order: o.id })}>
            <strong>{o.number}</strong><span>{t(`rest.service.${o.service}`)}{o.guestName ? ` · ${o.guestName}` : ""}</span><span>{birr(o.total)} · {isReady(o.tickets) ? t("rest.ticket.Ready") : t("rest.minutes", { count: minutesSince(o.openedAt, now) })}</span>
          </button>))}</div></section>}
      {outlet.rooms.map((room) => (
        <section key={room.id}><h3>{room.name}</h3>
          <div className="rest-scroll"><div className="rest-floor service" style={{ gridTemplateColumns: `repeat(${Math.min(GRID_COLUMNS, Math.max(1, ...room.tables.map((x) => x.x + 1)))}, 84px)` }}>
            {room.tables.map((x) => {
              const order = open.find((o) => o.tables.some((y) => y.id === x.id));
              return <button key={x.id} type="button" className={`rest-table ${x.shape.toLowerCase()} ${order ? `taken ${order.mayChange ? "mine" : ""} ${isReady(order.tickets) ? "ready" : ""}` : ""}`}
                style={{ gridColumn: x.x + 1, gridRow: x.y + 1 }} disabled={!order && !take} onClick={() => setView(order ? { order: order.id } : { id: crypto.randomUUID(), service: "DineIn", tableId: x.id })}>
                <strong>{x.name}</strong>
                <span>{order ? order.waiterName?.split(" ")[0] ?? order.number : t("rest.free")}</span>
                <span>{order ? isReady(order.tickets) ? t("rest.ticket.Ready") : t("rest.minutes", { count: minutesSince(order.openedAt, now) }) : t("rest.seatsShort", { count: x.seats })}</span>
              </button>;
            })}
          </div></div></section>
      ))}
      {outlet.services.includes("DineIn") && outlet.rooms.length === 0 && <MessageStrip tone="information">{t("rest.noRooms")}</MessageStrip>}
    </div>
  );
}

type Start = { id: string; service: ServiceType; tableId?: string };
type Action = "guest" | "tables" | "merge" | "waiter" | "cancel" | OrderLineDto;

/** One order: the menu to tap on one side, what was sent and what waits to be sent on the other. */
function OrderScreen({ outlet, open, order, start, onShow, onBack, onPaid, onPrintBill }: {
  outlet: OutletDto; open: OrderDto[]; order?: OrderDto; start?: Start; onShow: (o: OrderDto) => void; onBack: () => void; onPaid: (b: BillDto) => void; onPrintBill: (b: BillDto) => void;
}) {
  const { t } = useTranslation();
  const { me } = useSession();
  const nameOf = useDishName();
  const service = order?.service ?? start!.service;
  const roomId = order ? order.roomId : outlet.rooms.find((r) => r.tables.some((x) => x.id === start!.tableId))?.id;
  const [cart, setCart] = useState<CartLine[]>([]);
  const [sendKey, setSendKey] = useState(() => start?.id ?? crypto.randomUUID());
  const [section, setSection] = useState("");
  const [search, setSearch] = useState("");
  const [editing, setEditing] = useState<string | null>(null);
  const [action, setAction] = useState<Action | null>(null);
  const [paying, setPaying] = useState(false);
  const menu = useQuery({
    queryKey: ["offered-menu", outlet.id, service, roomId],
    queryFn: () => api<OfferedMenuDto>(`/api/restaurant/outlets/${outlet.id}/menu?service=${service}${roomId ? `&roomId=${roomId}` : ""}`), refetchInterval: 60_000,
  });
  const take = can(me, "restaurant.orders.take");
  const waiters = useQuery({ queryKey: ["waiters", outlet.id], queryFn: () => api<WaiterDto[]>(`/api/restaurant/outlets/${outlet.id}/waiters`), enabled: take });
  const send = useMutation({
    mutationFn: ({ path, body }: { path: string; body: object }) => post<OrderDto>(path, body),
    onSuccess: (o) => { setCart([]); setSendKey(crypto.randomUUID()); onShow(o); },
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
  const unsure = send.isError && !(send.error instanceof ApiError && send.error.status < 500);
  const mayAdd = order ? order.mayChange : take;
  const frozen = !mayAdd || send.isPending || unsure;
  const setLine = (key: string, patch: Partial<CartLine>) => setCart(cart.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  const wanted = search.trim().toLowerCase();
  const dishes = menu.data?.dishes.filter((d) => wanted ? d.name.toLowerCase().includes(wanted) || !!d.amharicName?.includes(wanted) : !section || d.section === section) ?? [];
  const line = cart.find((l) => l.key === editing);
  const addOns = menu.data?.sections.find((s) => s.name === line?.dish.section)?.addOns ?? [];
  const tables = order ? order.tables.map((x) => x.name).join(", ") : outlet.rooms.flatMap((r) => r.tables).find((x) => x.id === start!.tableId)?.name;
  const onSend = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (send.isPending) return;
    if (unsure) { send.mutate(send.variables!); return; } // exactly what was sent before, waiter and guests included
    const dishes = cart.map((l) => ({ itemId: l.dish.itemId, quantity: l.quantity, addOns: l.addOns.map((a) => a.name), note: l.note || null }));
    if (order) { send.mutate({ path: `/api/restaurant/orders/${order.id}/dishes`, body: { key: sendKey, dishes } }); return; }
    const f = new FormData(e.currentTarget);
    send.mutate({
      path: "/api/restaurant/orders",
      body: { id: start!.id, outletId: outlet.id, service, tableIds: start!.tableId ? [start!.tableId] : null, waiterId: f.get("waiterId") || null, guest: guestOf(f), dishes },
    });
  };
  const cancel = can(me, "restaurant.orders.cancel");
  const manage = can(me, "restaurant.orders.manage");

  return (
    <div className="order-page">
      <div className="rest-bar order-head">
        <button className="secondary" onClick={onBack} disabled={send.isPending || (cart.length > 0 && !unsure)}>← {t("rest.toFloor")}</button>
        <h2>{tables ? `${t("rest.table")} ${tables}` : t(`rest.service.${service}`)}{order ? ` · ${order.number}` : ` · ${t("rest.newOrder")}`}</h2>
        {cart.length > 0 && !unsure && <button className="secondary" disabled={send.isPending} onClick={() => { send.reset(); setCart([]); }}>{t("rest.clearCart")}</button>}
      </div>
      {menu.data?.fast && <MessageStrip tone="information">{t("rest.fastToday", { fast: nameOf(menu.data.fast) })}</MessageStrip>}
      <div className="order-screen">
        {mayAdd && <div className="order-menu">
          <div className="order-tabs" role="group" aria-label={t("rest.sections")}>
            {[{ name: "", amharicName: undefined }, ...(menu.data?.sections ?? [])].map((s) => <button key={s.name} type="button" className={s.name === section && !wanted ? "" : "secondary"}
              aria-pressed={s.name === section && !wanted} onClick={() => { setSection(s.name); setSearch(""); }}>{s.name ? nameOf(s) : t("ui.all")}</button>)}
            <input type="search" value={search} placeholder={t("ui.search")} aria-label={t("ui.search")} onChange={(e) => setSearch(e.target.value)} />
          </div>
          {menu.isError && <MessageStrip tone="negative">{menu.error.message}</MessageStrip>}
          <div className="order-dishes">
            {dishes.map((d) => <button key={d.itemId} type="button" className={`order-dish ${d.isFasting ? "fasting" : ""}`} disabled={d.isSoldOut || frozen}
              onClick={() => { send.reset(); setCart(addDish(cart, d, crypto.randomUUID())); }}>
              <strong>{nameOf(d)}</strong><span>{d.isSoldOut ? t("rest.soldOut") : birr(d.guestPays)}</span>{d.isFasting && <small>{t("rest.fasting")}</small>}</button>)}
            {menu.data && dishes.length === 0 && <p className="muted">{t("rest.noDish")}</p>}
          </div>
        </div>}

        <form className="order-slip" onSubmit={onSend}>
          {order ? <>
            <p className="muted small">{[order.waiterName ?? order.openedBy, t("rest.guestCount", { count: order.guests }), order.guestName, order.phone, order.address, order.note].filter(Boolean).join(" · ")}</p>
            <div className="rest-bar">
              {order.mayChange && <button type="button" className="secondary" onClick={() => setAction("guest")}>{t("rest.guest")}</button>}
              {order.mayChange && service === "DineIn" && <button type="button" className="secondary" onClick={() => setAction("tables")}>{t("rest.moveTable")}</button>}
              {manage && <button type="button" className="secondary" onClick={() => setAction("merge")}>{t("rest.merge")}</button>}
              {manage && <button type="button" className="secondary" onClick={() => setAction("waiter")}>{t("rest.waiter")}</button>}
              {cancel && <button type="button" className="secondary" onClick={() => setAction("cancel")}>{t("rest.cancelOrder")}</button>}
            </div>
            {order.tickets.some((x) => x.status !== "Served" && x.status !== "Dismissed") && <ul className="order-lines">{order.tickets.filter((x) => x.status !== "Served" && x.status !== "Dismissed").map((x) => (
              <li key={x.id} className={x.status === "Ready" ? "ready" : ""}><span>{x.station} <small>{t("rest.round", { number: x.round })}</small></span><span>{t(`rest.ticket.${x.status}`)}</span>
                {order.mayChange && x.status === "Ready" && <button type="button" disabled={serve.isPending} onClick={() => serve.mutate(x.id)}>{t("rest.ticketDo.Served")}</button>}</li>))}</ul>}
            {serve.isError && <MessageStrip tone="negative">{serve.error.message}</MessageStrip>}
            <ul className="order-lines">{order.lines.map((l) => (
              <li key={l.id} className={l.cancelReason ? "cancelled" : ""}>
                <span><b>{l.quantity} ×</b> {nameOf(l)}<Extras addOns={l.addOns.map(nameOf)} note={l.note} />
                  {l.cancelReason && <small>{t("rest.cancelledBecause", { by: l.cancelledBy, reason: l.cancelReason })}</small>}</span>
                {l.billed > 0 && <small className="paid-mark">{l.billed < l.quantity ? t("rest.paidOf", { count: l.billed }) : t("rest.isPaid")}</small>}
                <span className="num">{birr(l.amount)}</span>
                {cancel && !l.cancelReason && l.billed < l.quantity && <button type="button" className="secondary" aria-label={`${t("rest.cancelDish")}: ${nameOf(l)}`} onClick={() => setAction(l)}>✕</button>}
              </li>))}</ul>
            <dl className="order-total">
              <div><dt>{t("rest.net")}</dt><dd>{birr(order.net - order.packaging)}</dd></div>
              {order.packaging > 0 && <div><dt>{t("rest.packaging")}</dt><dd>{birr(order.packaging)}</dd></div>}
              {order.serviceCharge > 0 && <div><dt>{t("rest.charge")}</dt><dd>{birr(order.serviceCharge)}</dd></div>}
              {order.tax > 0 && <div><dt>{t(`rest.taxName.${order.taxName}`, { percent: order.taxPercent })}</dt><dd>{birr(order.tax)}</dd></div>}
              <div className="sum"><dt>{t("common.total")}</dt><dd>{birr(order.total)}</dd></div>
            </dl>
            {showBill.isError && <MessageStrip tone="negative">{showBill.error.message}</MessageStrip>}
            {cart.length === 0 && order.lines.some((l) => !l.cancelReason) && <div className="rest-bar">
              <button type="button" className="secondary" disabled={showBill.isPending} onClick={() => showBill.mutate()}>{t("rest.printBill")}</button>
              {can(me, "restaurant.bills.take") && <button type="button" onClick={() => setPaying(true)}>{t("rest.pay")}</button>}</div>}
          </> : <fieldset className="rest-plain" disabled={send.isPending || unsure}>
            <label>{t("rest.waiter")}<select name="waiterId" defaultValue=""><option value="">{t("rest.waiterMe")}</option>
              {waiters.data?.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select></label>
            <GuestFields service={service} />
          </fieldset>}

          {cart.length > 0 && <><h4>{t("rest.toSend")}</h4>
            <ul className="order-lines cart">{cart.map((l) => (
              <li key={l.key}>
                <button type="button" className="secondary" disabled={frozen} aria-label={`${t("rest.less")}: ${nameOf(l.dish)}`}
                  onClick={() => (l.quantity > 1 ? setLine(l.key, { quantity: Math.round((l.quantity - 1) * 1000) / 1000 }) : setCart(cart.filter((x) => x.key !== l.key)))}>−</button>
                <button type="button" className="order-edit" disabled={frozen} onClick={() => setEditing(l.key)}><b>{l.quantity} ×</b> {nameOf(l.dish)}<Extras addOns={l.addOns.map(nameOf)} note={l.note} /></button>
                <span className="num">{birr(linePays(l))}</span>
                <button type="button" className="secondary" disabled={frozen} aria-label={`${t("rest.more")}: ${nameOf(l.dish)}`} onClick={() => setLine(l.key, { quantity: Math.round((l.quantity + 1) * 1000) / 1000 })}>+</button>
              </li>))}</ul></>}
          {send.isError && <MessageStrip tone="negative">{unsure ? t("rest.unsure") : send.error.message}</MessageStrip>}
          {mayAdd && <button type="submit" className="order-send" disabled={cart.length === 0 || send.isPending}>
            {unsure ? t("rest.sendAgain") : t("rest.send")}{cart.length > 0 && ` · ${birr(cart.reduce((sum, l) => sum + linePays(l), 0))}`}</button>}
        </form>
      </div>

      {line && <LineDialog line={line} addOns={addOns} title={nameOf(line.dish)} onClose={() => setEditing(null)} onSave={(patch) => { setLine(line.key, patch); setEditing(null); }} />}
      {order && paying && <PayDialog order={order} onClose={() => setPaying(false)} onPaid={(bill) => { setPaying(false); onPaid(bill); }} />}
      {order && action && <ActionDialog outlet={outlet} order={order} open={open} waiters={waiters.data ?? []} action={action} onClose={() => setAction(null)}
        onDone={(o) => { setAction(null); onShow(o); }} />}
    </div>
  );
}

const Extras = ({ addOns, note }: { addOns: string[]; note?: string | null }) => <>{[...addOns.map((a) => `+ ${a}`), note].filter(Boolean).map((x, i) => <small key={i}>{x}</small>)}</>;

const guestOf = (f: FormData) => ({ guests: Number(f.get("guests") ?? 1), name: f.get("guestName") || null, phone: f.get("phone") || null, address: f.get("address") || null, note: f.get("note") || null });

function GuestFields({ service, order }: { service: ServiceType; order?: OrderDto }) {
  const { t } = useTranslation();
  const delivery = service === "Delivery";
  return <>
    {service === "DineIn" && <label>{t("rest.guests")}<input name="guests" type="number" inputMode="numeric" min={1} max={1000} defaultValue={order?.guests ?? 2} required /></label>}
    {(service !== "DineIn" || order) && <>
      <label>{t("rest.guestName")}<input name="guestName" maxLength={140} defaultValue={order?.guestName ?? ""} /></label>
      <label>{t("branches.phone")}<input name="phone" type="tel" maxLength={30} required={delivery} placeholder="09…" defaultValue={order?.phone ?? ""} /></label></>}
    {delivery && <label>{t("branches.address")}<input name="address" maxLength={300} required placeholder={t("rest.addressExample")} defaultValue={order?.address ?? ""} /></label>}
    <label>{t("rest.note")}<input name="note" maxLength={300} defaultValue={order?.note ?? ""} /></label>
  </>;
}

function LineDialog({ line, addOns, title, onClose, onSave }: { line: CartLine; addOns: CartLine["addOns"]; title: string; onClose: () => void; onSave: (patch: Partial<CartLine>) => void }) {
  const { t } = useTranslation();
  const nameOf = useDishName();
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const quantity = Number(f.get("quantity"));
    if (validQuantity(quantity)) onSave({ quantity, note: String(f.get("note")).trim(), addOns: addOns.filter((a) => f.getAll("addOns").includes(a.name)) });
  };
  return (
    <Dialog open title={title} onClose={onClose} footer={<><button type="submit" form="order-line">{t("common.save")}</button><button className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      <form id="order-line" className="dialog-form" onSubmit={onSubmit}>
        <label>{t("rest.quantity")}<input name="quantity" type="number" inputMode="decimal" min="0.001" max="1000" step="0.001" defaultValue={line.quantity} required /></label>
        <p className="muted small">{t("rest.quantityHint")}</p>
        {addOns.length > 0 && <fieldset className="check-list"><legend>{t("rest.addOns")}</legend>
          {addOns.map((a) => <label key={a.name} className="check"><input type="checkbox" name="addOns" value={a.name} defaultChecked={line.addOns.some((x) => x.name === a.name)} /> {nameOf(a)}{a.price > 0 && ` (+${birr(a.price)})`}</label>)}</fieldset>}
        <label>{t("rest.note")}<input name="note" maxLength={200} defaultValue={line.note} placeholder={t("rest.noteExample")} /></label>
      </form>
    </Dialog>
  );
}

function ActionDialog({ outlet, order, open, waiters, action, onClose, onDone }: {
  outlet: OutletDto; order: OrderDto; open: OrderDto[]; waiters: WaiterDto[]; action: Action; onClose: () => void; onDone: (o: OrderDto) => void;
}) {
  const { t } = useTranslation();
  const nameOf = useDishName();
  const url = `/api/restaurant/orders/${order.id}`;
  const run = useMutation({
    mutationFn: (f: FormData) => {
      if (typeof action === "object") return post<OrderDto>(`${url}/dishes/${action.id}/cancel`, { quantity: Number(f.get("quantity")), reason: f.get("reason") });
      switch (action) {
        case "guest": return put<OrderDto>(`${url}/guest`, { ...guestOf(f), guests: Number(f.get("guests") ?? order.guests) });
        case "tables": return put<OrderDto>(`${url}/tables`, { tableIds: f.getAll("tables") });
        case "merge": return post<OrderDto>(`${url}/merge`, { otherId: f.get("other") });
        case "waiter": return put<OrderDto>(`${url}/waiter`, { waiterId: f.get("waiterId") });
        case "cancel": return post<OrderDto>(`${url}/cancel`, { reason: f.get("reason") });
      }
    },
    onSuccess: onDone,
  });
  const others = open.filter((o) => o.id !== order.id && o.service === order.service);
  const titles = { guest: "rest.guest", tables: "rest.moveTable", merge: "rest.merge", waiter: "rest.waiter", cancel: "rest.cancelOrder" } as const;
  const title = typeof action === "object" ? `${t("rest.cancelDish")}: ${nameOf(action)}` : t(titles[action]);
  return (
    <Dialog open title={title} onClose={onClose}
      footer={<><button type="submit" form="order-action" disabled={run.isPending || (action === "merge" && others.length === 0)}>{t("ui.confirm")}</button><button className="secondary" onClick={onClose}>{t("common.back")}</button></>}>
      <form id="order-action" className="dialog-form" onSubmit={(e) => { e.preventDefault(); run.mutate(new FormData(e.currentTarget)); }}>
        {action === "guest" && <GuestFields service={order.service} order={order} />}
        {action === "tables" && <><p className="muted small">{t("rest.moveHint")}</p>{outlet.rooms.map((r) => <fieldset key={r.id} className="check-list"><legend>{r.name}</legend>
          {r.tables.filter((x) => !open.some((o) => o.id !== order.id && o.tables.some((y) => y.id === x.id))).map((x) => <label key={x.id} className="check">
            <input type="checkbox" name="tables" value={x.id} defaultChecked={order.tables.some((y) => y.id === x.id)} /> {x.name} ({t("rest.seatsShort", { count: x.seats })})</label>)}</fieldset>)}</>}
        {action === "merge" && (others.length ? <><p className="muted small">{t("rest.mergeHint", { number: order.number })}</p>
          <label>{t("rest.order")}<select name="other" required>{others.map((o) => <option key={o.id} value={o.id}>{o.number} · {o.tables.map((x) => x.name).join(", ") || o.guestName} · {birr(o.total)}</option>)}</select></label></>
          : <p>{t("rest.noOther")}</p>)}
        {action === "waiter" && <label>{t("rest.waiter")}<select name="waiterId" required defaultValue={order.waiterId ?? ""}><option value="">—</option>{waiters.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select></label>}
        {typeof action === "object" && <label>{t("rest.quantity")}<input name="quantity" type="number" inputMode="decimal" min="0.001" max={unbilled(action)} step="0.001" defaultValue={unbilled(action)} required /></label>}
        {(typeof action === "object" || action === "cancel") && <label>{t("rest.reason")}<input name="reason" maxLength={200} required placeholder={t("rest.reasonExample")} /></label>}
        {run.isError && <MessageStrip tone="negative">{run.error.message}</MessageStrip>}
      </form>
    </Dialog>
  );
}
