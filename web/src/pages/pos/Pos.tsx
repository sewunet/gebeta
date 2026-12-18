import { useEffect, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { LayoutGrid, LogOut, ReceiptText, Volume2, VolumeX, Wallet } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { can, type BillDto, type OrderDto, type OutletDto, type ShiftDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";
import { Bills } from "../restaurant/Bills";
import { finishes } from "../restaurant/bill";
import { ScreenButtons, ring, useAwake, useDeviceSwitch, useNow } from "../restaurant/device";
import { useGuestRequests } from "../restaurant/GuestRequests";
import { OutletPicker, birr, clock, useOutlet } from "../restaurant/outlet";
import { usePaper } from "../restaurant/paper";
import { Receipt } from "../restaurant/Receipt";
import { Floor } from "./Floor";
import { OrderPad } from "./OrderPad";
import { ShiftPanel } from "./ShiftPanel";
import { dropArrived } from "./pos";
import type { PosView } from "./view";
import "./screen.css";
import "./pos.css";

type Paid = { outlet: OutletDto; order: OrderDto; bill: BillDto };

/** The till: a page of its own for waiters and cashiers, on a tablet, a phone or the computer at the counter. Everyone sees what they may do. */
export function Pos() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const view = useSearch({ from: "/pos" });
  const navigate = useNavigate();
  const go = (to: PosView, replace = false) => void navigate({ to: "/pos", search: to, replace });
  const { outlet, outlets, choose } = useOutlet();
  const { print, sheet } = usePaper();
  const [paid, setPaid] = useState<Paid | null>(null);
  const [sound, setSound] = useDeviceSwitch("gebeta.pos.sound", true);
  const now = useNow(15_000);
  useAwake();
  const take = can(me, "restaurant.orders.take"), bills = can(me, "restaurant.bills.take"), drawer = can(me, "restaurant.shifts.operate");
  const key = ["restaurant-orders", outlet?.id];
  const orders = useQuery({ queryKey: key, queryFn: () => api<OrderDto[]>(`/api/restaurant/outlets/${outlet!.id}/orders`), enabled: !!outlet, refetchInterval: 6_000 });
  const shifts = useQuery({ queryKey: ["shifts", outlet?.id], queryFn: () => api<ShiftDto[]>(`/api/restaurant/outlets/${outlet!.id}/shifts`), enabled: !!outlet && drawer });
  const requests = useGuestRequests(outlet, take);
  const shift = shifts.data?.find((s) => s.isOpen && s.cashier === me.username);

  // A sound when the kitchen has something ready for this waiter, or a guest asks from the table.
  const calls = orders.data && [...orders.data.filter((o) => o.mayChange).flatMap((o) => o.tickets.filter((x) => x.status === "Ready").map((x) => x.id)), ...(requests.data ?? []).map((r) => r.id)];
  const heard = useRef<{ outlet?: string; calls: Set<string> } | null>(null);
  useEffect(() => {
    if (!calls) return;
    const before = heard.current;
    heard.current = { outlet: outlet?.id, calls: new Set(calls) };
    if (sound && before?.outlet === outlet?.id && calls.some((c) => !before?.calls.has(c))) { ring(); navigator.vibrate?.(200); }
  }, [calls?.join(), outlet?.id, sound]);
  useEffect(() => { if (orders.data) dropArrived(orders.data); }, [orders.data]);
  useEffect(() => { const before = document.title; document.title = `${t("pos.title")}${outlet ? ` · ${outlet.name}` : ""}`; return () => { document.title = before; }; }, [t, outlet]);

  if (!company || !outlet || !can(me, "restaurant.orders.read")) return <div className="screen pos"><p className="screen-empty">{!company ? t("common.noCompany") : outlets.isPending ? t("common.loading")
    : !outlet ? t("rest.noOutlets") : t("pos.noAccess")}{!(company && outlets.isPending) && <><br /><Link to="/">{t("pos.exit")}</Link></>}</p></div>;

  const open = orders.data ?? [];
  const keep = (o: OrderDto) => {
    queryClient.setQueryData<OrderDto[]>(key, (all = []) => o.status !== "Open" ? all.filter((x) => x.id !== o.id) : all.some((x) => x.id === o.id) ? all.map((x) => (x.id === o.id ? o : x)) : [...all, o]);
    void queryClient.invalidateQueries({ queryKey: key });
  };
  const show = (o: OrderDto) => {
    keep(o);
    go(o.status === "Open" ? { order: o.id } : {}, true);
  };
  const order = view.order ? open.find((o) => o.id === view.order) : view.table ? open.find((o) => o.tables.some((x) => x.id === view.table)) : undefined;
  const service = view.table ? "DineIn" as const : view.away;
  const pad = order ? "order" : service && take ? "new" : view.order ? "gone" : null;
  const tab = pad ? "floor" : view.tab === "bills" && bills ? "bills" : view.tab === "shift" && drawer ? "shift" : "floor";
  const tabs = [{ id: "floor", icon: LayoutGrid, label: t("rest.tables"), to: {} }, ...(bills ? [{ id: "bills", icon: ReceiptText, label: t("nav.restaurantBills"), to: { tab: "bills" as const } }] : []),
    ...(drawer ? [{ id: "shift", icon: Wallet, label: t("pos.drawer"), to: { tab: "shift" as const } }] : [])];
  const change = paid?.bill.payments.reduce((sum, p) => sum + (p.change ?? 0), 0) ?? 0;
  const receipt = paid && <Receipt {...paid} />;
  const SoundIcon = sound ? Volume2 : VolumeX;
  return <>
    <div className="screen pos no-print">
      <header className="screen-bar">
        <h1><OutletPicker outlets={outlets.data} outlet={outlet} onChoose={(id) => { choose(id); go({}, true); }} /></h1>
        {tabs.length > 1 && <nav className="pos-tabs" aria-label={t("pos.title")}>{tabs.map(({ id, icon: Icon, label, to }) => (
          <button key={id} type="button" aria-current={tab === id ? "page" : undefined} onClick={() => go(to)}><Icon size={20} aria-hidden="true" /><span>{label}</span></button>))}</nav>}
        <span className="bar-space" />
        {drawer && shifts.data && !shift && <button type="button" className="bar-button pos-noshift" onClick={() => go({ tab: "shift" })}>{t("pos.noShift")}</button>}
        <span className="pos-me wide-only">{me.fullName ?? me.username}</span>
        <time className="wide-only">{clock(new Date(now).toISOString())}</time>
        <button type="button" className="bar-button" aria-pressed={sound} aria-label={t("rest.sound")} title={t("rest.sound")} onClick={() => { setSound(!sound); if (!sound) ring(); }}><SoundIcon size={20} aria-hidden="true" /></button>
        <ScreenButtons />
        <Link to="/" className="bar-button" aria-label={t("pos.exit")} title={t("pos.exit")}><LogOut size={20} aria-hidden="true" /></Link>
      </header>
      {orders.isError && <p className="screen-alert" role="alert">{t("pos.offline")}</p>}
      {pad === "gone" ? <div className="screen-empty">{orders.isPending ? t("common.loading") : <><p>{t("rest.orderGone")}</p><button type="button" onClick={() => go({}, true)}>{t("rest.toFloor")}</button></>}</div>
        : pad && orders.data ? <OrderPad key={order?.id ?? view.table ?? view.away} outlet={outlet} open={open} order={order} service={order?.service ?? service!} tableId={order ? undefined : view.table} now={now}
          onShow={show} onBack={() => go({})} onPrintBill={(bill) => print(<Receipt outlet={outlet} order={order} bill={bill} />)}
          onPaid={(bill) => { setPaid({ outlet, order: order!, bill }); if (finishes(order!.lines, bill)) go({}, true); void queryClient.invalidateQueries({ queryKey: key }); void queryClient.invalidateQueries({ queryKey: ["shifts"] }); }} />
        : tab === "bills" ? <div className="pos-page"><Bills key={outlet.id} embedded /></div>
        : tab === "shift" ? <div className="pos-page"><ShiftPanel outlet={outlet} shifts={shifts} shift={shift} /></div>
        : <Floor outlet={outlet} open={open} take={take} now={now} loading={orders.isPending} onOpen={go} onChanged={keep} />}
    </div>
    {paid && <Dialog open title={`${t("rest.paid")} · ${paid.bill.number}`} onClose={() => setPaid(null)}
      footer={<><button type="button" className="secondary" onClick={() => print(receipt)}>{t("rest.printReceipt")}</button><button type="button" autoFocus onClick={() => setPaid(null)}>{t("rest.done")}</button></>}>
      <div className="pos-paid">{change > 0 ? <p><span>{t("rest.change")}</span><strong>{birr(change)}</strong></p> : <p><span>{t("rest.paid")}</span><strong>{birr(paid.bill.total)}</strong></p>}
        <div className="receipt-view">{receipt}</div>
        {!paid.bill.fiscalReceiptNumber && <MessageStrip tone="information">{t("rest.fiscalHint")}</MessageStrip>}</div>
    </Dialog>}
    {sheet}
  </>;
}
