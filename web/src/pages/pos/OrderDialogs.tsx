import { useMutation } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { post, put } from "../../lib/api";
import type { OrderDto, OrderLineDto, OutletDto, ServiceType, WaiterDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";
import { unbilled } from "../restaurant/bill";
import { birr, useDishName } from "../restaurant/outlet";

export type Action = "guest" | "tables" | "merge" | "waiter" | "cancel" | OrderLineDto;

export const guestOf = (f: FormData) => ({ guests: Number(f.get("guests") ?? 1), name: f.get("guestName") || null, phone: f.get("phone") || null, address: f.get("address") || null, note: f.get("note") || null });

export function GuestFields({ service, order }: { service: ServiceType; order?: OrderDto }) {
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

/** What is done to an order as a whole, or to one dish of it. */
export function ActionDialog({ outlet, order, open, waiters, action, onClose, onDone }: {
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
